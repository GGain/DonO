// SPDX-License-Identifier: GPL-3.0-or-later

using System.Text.Json.Serialization;
using DonO.Native;

namespace DonO.Core.Disks;

public enum DiskKind
{
    Unknown,
    HardDisk,
    Ssd,
    Nvme,
    Virtual,
}

/// <summary>A drive letter on a physical disk.</summary>
public sealed record VolumeReading(string Letter, string Label, string FileSystem, long TotalBytes, long FreeBytes);

/// <summary>One physical disk as read now, with its SMART or NVMe data already parsed.</summary>
/// <param name="Counters">Counters read now, or null when the disk reported none.</param>
public sealed record DiskReading(
    int Number,
    string Model,
    string Serial,
    string Firmware,
    StorageBus Bus,
    DiskKind Kind,
    bool IsRemovable,
    long SizeBytes,
    IReadOnlyList<VolumeReading> Volumes,
    SmartTable? Smart,
    SmartSource SmartSource,
    SmartMissingReason SmartMissing,
    bool? PredictsFailure,
    NvmeHealth? Nvme,
    DiskCounters? Counters)
{
    /// <summary>Disks people plug and unplug on purpose, or that are files: arrivals and removals are normal there.</summary>
    public bool IsDetachable => IsRemovable || IsDetachableBus(Bus) || Kind == DiskKind.Virtual;

    /// <summary>What this disk's SMART attributes mean, from the dataset by vendor and family (docs/disks/SMART-ATTRIBUTES.md).</summary>
    [JsonIgnore]
    public SmartProfile SmartProfile => SmartCatalog.Default.Resolve(Model, Kind);

    /// <summary>
    /// The power-loss counter of this disk counts power loss. False when the disk has none (HGST/WD Ultrastar and
    /// Toshiba DT01 keep head unloads in C0), and when the live reading shows the attribute counts something else: the
    /// values in its history then are not power losses either.
    /// </summary>
    [JsonIgnore]
    public bool CountsPowerLoss => Kind == DiskKind.Nvme
        || (Smart is { } smart ? SmartProfile.PowerLoss(smart).Counter is not null : SmartProfile.Has(SmartRole.PowerLoss));

    public static bool IsDetachableBus(StorageBus bus) => bus is StorageBus.Usb or StorageBus.Sd or StorageBus.Mmc or StorageBus.Ieee1394
        or StorageBus.Virtual or StorageBus.FileBackedVirtual or StorageBus.Spaces or StorageBus.Iscsi;
}

/// <summary>Reads every physical disk and the drive letters on it. Device queries only: no file or sector is read.</summary>
public static class DiskInventory
{
    /// <param name="elevated">The process runs as administrator, so SMART can be read through ATA pass-through.</param>
    /// <param name="selection">
    /// The disks whose SMART and logs are read; null or empty for all. Every disk is still listed with its identity,
    /// so that the errors in the Windows logs can be told apart by disk.
    /// </param>
    /// <param name="devices">Device answers already read, by an elevated helper; null to read them now.</param>
    /// <param name="pools">The Storage Spaces pools: the disks of a chosen virtual disk are read too.</param>
    public static IReadOnlyList<DiskReading> Read(
        bool elevated, DiskSelection? selection = null, IReadOnlyList<PhysicalDiskData>? devices = null, IReadOnlyList<StoragePool>? pools = null)
    {
        var volumes = ReadVolumes();
        return [.. (devices ?? PhysicalDiskReader.ReadAll(elevated, HealthFilter(selection, pools, volumes)))
            .Select(disk => FromNative(disk, volumes.GetValueOrDefault(disk.Number) ?? []))];
    }

    /// <summary>
    /// Reads the device answers only, as the elevated helper does: no logs, no history, no file.
    /// The drive letters of <paramref name="selection"/>, and the pools under them, are looked up here, in the helper's own session.
    /// </summary>
    public static IReadOnlyList<PhysicalDiskData> ReadDevices(bool elevated, DiskSelection? selection = null) =>
        PhysicalDiskReader.ReadAll(elevated, HealthFilter(selection, selection is null || selection.IsEmpty ? null : StoragePool.Read(), ReadVolumes()));

    private static Func<int, bool>? HealthFilter(DiskSelection? selection, IReadOnlyList<StoragePool>? pools, Dictionary<int, List<VolumeReading>> volumes)
    {
        if (selection is null || selection.IsEmpty)
        {
            return null;
        }

        IEnumerable<string> LettersOf(int n) => (volumes.GetValueOrDefault(n) ?? []).Select(v => v.Letter);
        var chosen = StoragePool.WithMembers(selection, pools, LettersOf);
        return n => chosen.Includes(n, LettersOf(n));
    }

    /// <summary>Turns raw device answers into a reading. Public so that tests can feed captured device data.</summary>
    public static DiskReading FromNative(PhysicalDiskData disk, IReadOnlyList<VolumeReading> volumes)
    {
        var smart = disk.SmartData is null ? null : SmartTable.Parse(disk.SmartData, disk.SmartThresholds ?? []);
        var nvme = disk.NvmeHealthLog is null ? null : NvmeHealth.Parse(disk.NvmeHealthLog);
        var statistics = disk.AtaGeneralStatistics is null ? null : AtaGeneralStatistics.Parse(disk.AtaGeneralStatistics);
        var kind = disk.Bus switch
        {
            StorageBus.Nvme => DiskKind.Nvme,
            StorageBus.Virtual or StorageBus.FileBackedVirtual or StorageBus.Spaces => DiskKind.Virtual,
            _ when disk.HasSeekPenalty == true => DiskKind.HardDisk,
            _ when disk.HasSeekPenalty == false => DiskKind.Ssd,
            _ => DiskKind.Unknown,
        };
        var counters = smart?.ToCounters(SmartCatalog.Default.Resolve(disk.Model, kind)) ?? nvme?.ToCounters();
        if (statistics is not null)
        {
            counters = counters is null ? statistics : counters with
            {
                PowerCycles = counters.PowerCycles ?? statistics.PowerCycles,
                PowerOnHours = counters.PowerOnHours ?? statistics.PowerOnHours,
            };
        }

        return new DiskReading(disk.Number, disk.Model, disk.Serial, disk.Firmware, disk.Bus, kind, disk.IsRemovableMedia,
            disk.SizeBytes, volumes, smart, disk.SmartSource, disk.SmartMissing, disk.PredictsFailure, nvme, counters);
    }

    private static Dictionary<int, List<VolumeReading>> ReadVolumes()
    {
        var byDisk = new Dictionary<int, List<VolumeReading>>();
        foreach (var drive in DriveInfo.GetDrives())
        {
            if (drive.DriveType is not (DriveType.Fixed or DriveType.Removable))
            {
                continue;
            }

            try
            {
                if (!drive.IsReady)
                {
                    continue;
                }

                var traits = VolumeProbe.Probe(drive.RootDirectory.FullName);
                if (traits.DiskNumber < 0)
                {
                    continue;
                }

                if (!byDisk.TryGetValue(traits.DiskNumber, out var list))
                {
                    byDisk[traits.DiskNumber] = list = [];
                }

                list.Add(new VolumeReading(drive.Name.TrimEnd('\\'), drive.VolumeLabel, drive.DriveFormat, drive.TotalSize, drive.AvailableFreeSpace));
            }
            catch (IOException)
            {
                // The drive went away while being read: it simply has no letter in this reading.
            }
            catch (UnauthorizedAccessException)
            {
            }
        }

        return byDisk;
    }
}

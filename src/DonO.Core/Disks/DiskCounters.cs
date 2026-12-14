// SPDX-License-Identifier: GPL-3.0-or-later

namespace DonO.Core.Disks;

/// <summary>
/// The health counters DonO keeps over time, whatever their source (SMART, NVMe health log, CrystalDiskInfo history).
/// Null means "not reported".
/// </summary>
public sealed record DiskCounters
{
    /// <summary>How many times the disk was powered on. Rises with every cold boot and every wake from sleep, not with a restart.</summary>
    public long? PowerCycles { get; init; }

    public long? PowerOnHours { get; init; }

    /// <summary>Bad sectors already replaced by spare ones.</summary>
    public long? Reallocated { get; init; }

    /// <summary>Sectors that could not be read and wait to be replaced.</summary>
    public long? Pending { get; init; }

    public long? OfflineUncorrectable { get; init; }

    public long? ReportedUncorrectable { get; init; }

    public long? CrcErrors { get; init; }

    /// <summary>
    /// Power lost without warning: emergency head retracts (hard disks) or unsafe shutdowns (SSD, NVMe), read from the
    /// attribute the disk's family uses (C0, AE or EB). Null on disks that have no such counter.
    /// </summary>
    public long? PowerOffRetracts { get; init; }

    public int? TemperatureC { get; init; }

    /// <summary>NVMe: data integrity errors the controller could not recover.</summary>
    public long? MediaErrors { get; init; }

    /// <summary>NVMe: share of the rated write endurance already used, 0–255 %.</summary>
    public int? PercentageUsed { get; init; }

    /// <summary>The value of a sector counter, by kind.</summary>
    public long? SectorCount(SectorKind kind) => kind switch
    {
        SectorKind.Reallocated => Reallocated,
        SectorKind.Pending => Pending,
        SectorKind.OfflineUncorrectable => OfflineUncorrectable,
        _ => ReportedUncorrectable,
    };

    /// <summary>The same reading, ignoring temperature, which changes all the time.</summary>
    public bool SameCountsAs(DiskCounters other) => this with { TemperatureC = null } == other with { TemperatureC = null };
}

/// <summary>Counters of damaged sectors. Any rise means the surface is getting worse.</summary>
public enum SectorKind
{
    Reallocated,
    Pending,
    OfflineUncorrectable,
    ReportedUncorrectable,
}

/// <summary>Counters at one moment, from one source.</summary>
/// <param name="Source">"dono" for DonO's own readings, "crystaldiskinfo" for imported history.</param>
public sealed record DiskSnapshot(DateTimeOffset Time, string Serial, string Source, DiskCounters Counters)
{
    public const string DonOSource = "dono";
    public const string CrystalDiskInfoSource = "crystaldiskinfo";
}

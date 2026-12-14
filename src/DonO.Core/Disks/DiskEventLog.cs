// SPDX-License-Identifier: GPL-3.0-or-later

using System.Diagnostics.Eventing.Reader;
using System.Globalization;
using System.Text.RegularExpressions;
using DonO.Native;

namespace DonO.Core.Disks;

public enum PowerEventKind
{
    /// <summary>Windows started after the machine was switched off, or after a start DonO cannot tell apart.</summary>
    Boot,
    Shutdown,
    Sleep,

    /// <summary>The machine woke up from sleep or hibernation.</summary>
    Resume,

    /// <summary>The previous session ended without a shutdown: power cut, hang, reset button.</summary>
    UnexpectedShutdown,

    /// <summary>
    /// Windows started again after a restart it was asked for. The machine stayed on, so disks usually keep their power
    /// and their power-cycle counter does not rise; on some machines it does.
    /// </summary>
    Restart,
}

public readonly record struct PowerEvent(DateTimeOffset Time, PowerEventKind Kind);

/// <summary>
/// Windows logs one event each time a disk appears (Microsoft-Windows-Partition/Diagnostic 1006), with its serial.
/// When a disk drops out, one is logged with no partition at all, then another when it comes back.
/// </summary>
public readonly record struct DiskArrival(DateTimeOffset Time, int DiskNumber, string Serial, string Model, StorageBus Bus, int PartitionCount);

public enum StorageEventKind
{
    BadBlock,
    ControllerError,
    NotReady,
    PagingError,
    Retried,
    HardwareFailure,
    SurpriseRemoval,

    /// <summary>Windows could not write cached data to the disk; that data is lost.</summary>
    DelayedWriteFailed,

    /// <summary>NTFS found or repaired damage, or could not flush its log.</summary>
    FileSystemDamaged,

    /// <summary>The disk controller had to reset its link to a device.</summary>
    ControllerReset,
}

/// <summary>A storage error from the System log, with whatever identifies its disk.</summary>
/// <param name="DiskNumber">From "\Device\HarddiskN\…": the disk number at that moment.</param>
/// <param name="Volume">A drive letter ("J:") or a volume device ("\Device\HarddiskVolume23").</param>
/// <param name="Device">For controller resets: the adapter ("\Device\RaidPort2").</param>
public readonly record struct StorageEvent(
    DateTimeOffset Time,
    StorageEventKind Kind,
    string Provider,
    int? DiskNumber,
    string? Serial,
    string? Volume,
    string? Device);

/// <summary>NTFS mounted a volume: ties a volume device name to its drive letter at that moment.</summary>
public readonly record struct VolumeMount(DateTimeOffset Time, string Device, string Letter);

/// <summary>What the Windows logs say about disks over a period.</summary>
/// <param name="SystemLogStart">Oldest event still in the System log; nothing is known before it.</param>
public sealed record DiskLog(
    DateTimeOffset? SystemLogStart,
    IReadOnlyList<PowerEvent> Power,
    IReadOnlyList<DiskArrival> Arrivals,
    IReadOnlyList<StorageEvent> Storage,
    IReadOnlyList<VolumeMount> Mounts)
{
    public static DiskLog Empty { get; } = new(null, [], [], [], []);
}

/// <summary>
/// Reads the System log and the Partition diagnostic log. Both are readable without elevation.
/// Only event IDs and structured fields are used, never the message text, so any Windows language works.
/// </summary>
public static partial class DiskEventLog
{
    private const string SystemLog = "System";
    private const string PartitionLog = "Microsoft-Windows-Partition/Diagnostic";

    /// <summary>How far before the period the disk arrivals are read, to know which disk had which number.</summary>
    private static readonly TimeSpan ArrivalLookBack = TimeSpan.FromDays(60);

    private static readonly Dictionary<(string Provider, int Id), StorageEventKind> StorageKinds = new()
    {
        [("disk", 7)] = StorageEventKind.BadBlock,
        [("disk", 11)] = StorageEventKind.ControllerError,
        [("disk", 15)] = StorageEventKind.NotReady,
        [("disk", 51)] = StorageEventKind.PagingError,
        [("disk", 153)] = StorageEventKind.Retried,
        [("disk", 154)] = StorageEventKind.HardwareFailure,
        [("disk", 157)] = StorageEventKind.SurpriseRemoval,
        [("Ntfs", 50)] = StorageEventKind.DelayedWriteFailed,
        [("Ntfs", 141)] = StorageEventKind.DelayedWriteFailed,
        [("Ntfs", 55)] = StorageEventKind.FileSystemDamaged,
        [("Ntfs", 130)] = StorageEventKind.FileSystemDamaged,
        [("Ntfs", 131)] = StorageEventKind.FileSystemDamaged,
        [("Ntfs", 137)] = StorageEventKind.FileSystemDamaged,
        [("Microsoft-Windows-Ntfs", 55)] = StorageEventKind.FileSystemDamaged,
        [("Microsoft-Windows-Ntfs", 140)] = StorageEventKind.FileSystemDamaged,
    };

    private static readonly Dictionary<(string Provider, int Id), PowerEventKind> PowerKinds = new()
    {
        [("Microsoft-Windows-Kernel-General", 12)] = PowerEventKind.Boot,
        [("Microsoft-Windows-Kernel-General", 13)] = PowerEventKind.Shutdown,
        [("Microsoft-Windows-Kernel-Power", 42)] = PowerEventKind.Sleep,
        [("Microsoft-Windows-Kernel-Power", 41)] = PowerEventKind.UnexpectedShutdown,

        // Logged at the moment of waking, unlike Kernel-Power 107 which carries the time the machine went to sleep.
        [("Microsoft-Windows-Power-Troubleshooter", 1)] = PowerEventKind.Resume,
    };

    private const int NtfsMounted = 98;
    private const int ControllerResetId = 129;

    /// <summary>Kernel-Power 109: the kernel power manager starts a shutdown transition. Its first field is the power action.</summary>
    private const int ShutdownTransitionId = 109;

    /// <summary>POWER_ACTION.PowerActionShutdownReset: Windows will restart without switching the machine off.</summary>
    internal const int RebootAction = 5;

    public static DiskLog Read(DateTimeOffset since)
    {
        var power = new List<PowerEvent>();
        var transitions = new List<ShutdownTransition>();
        var storage = new List<StorageEvent>();
        var mounts = new List<VolumeMount>();
        ReadSystemLog(since, power, transitions, storage, mounts);
        return new DiskLog(OldestEvent(SystemLog), MarkRestarts(power, transitions), ReadArrivals(since - ArrivalLookBack), storage, mounts);
    }

    /// <summary>A shutdown transition and the power action it was started for (sleep, hibernate, shut down, restart, power off).</summary>
    internal readonly record struct ShutdownTransition(DateTimeOffset Time, int Action);

    /// <summary>
    /// Turns into <see cref="PowerEventKind.Restart"/> each boot whose session ended in a restart: the last shutdown transition
    /// since the previous start was a reboot, and Windows did not report afterwards that the session ended without a shutdown
    /// (Kernel-Power 41 is logged a little after the next boot). Any doubt keeps <see cref="PowerEventKind.Boot"/>, which
    /// counts as a power-up of the disks.
    /// </summary>
    internal static List<PowerEvent> MarkRestarts(IReadOnlyList<PowerEvent> power, IReadOnlyList<ShutdownTransition> transitions)
    {
        var events = power.OrderBy(p => p.Time).ToList();
        var starts = events.Select((p, i) => (p, i)).Where(x => x.p.Kind is PowerEventKind.Boot or PowerEventKind.Resume).Select(x => x.i).ToList();
        for (var n = 0; n < starts.Count; n++)
        {
            var boot = events[starts[n]];
            if (boot.Kind != PowerEventKind.Boot)
            {
                continue;
            }

            var previous = n > 0 ? events[starts[n - 1]].Time : DateTimeOffset.MinValue;
            var next = n + 1 < starts.Count ? events[starts[n + 1]].Time : DateTimeOffset.MaxValue;
            var last = transitions.Where(t => t.Time > previous && t.Time <= boot.Time).OrderBy(t => t.Time).LastOrDefault();
            var endedBadly = events.Any(p => p.Kind == PowerEventKind.UnexpectedShutdown && p.Time >= boot.Time && p.Time < next);
            if (last.Action == RebootAction && !endedBadly)
            {
                events[starts[n]] = boot with { Kind = PowerEventKind.Restart };
            }
        }

        return events;
    }

    private static void ReadSystemLog(
        DateTimeOffset since, List<PowerEvent> power, List<ShutdownTransition> transitions, List<StorageEvent> storage, List<VolumeMount> mounts)
    {
        var ids = StorageKinds.Keys.Select(k => k.Id).Concat(PowerKinds.Keys.Select(k => k.Id))
            .Append(NtfsMounted).Append(ControllerResetId).Append(ShutdownTransitionId).Distinct();
        var query = $"*[System[TimeCreated[@SystemTime>='{Utc(since)}'] and ({string.Join(" or ", ids.Select(id => $"EventID={id}"))})]]";
        foreach (var record in Records(SystemLog, query))
        {
            using (record)
            {
                if (record.TimeCreated is not { } created || record.ProviderName is not { } provider)
                {
                    continue;
                }

                var time = new DateTimeOffset(created);
                var key = (provider, record.Id);
                if (PowerKinds.TryGetValue(key, out var powerKind))
                {
                    power.Add(new PowerEvent(time, powerKind));
                    continue;
                }

                if (provider == "Microsoft-Windows-Kernel-Power" && record.Id == ShutdownTransitionId)
                {
                    // ShutdownActionType, ShutdownEventCode, ShutdownReason: numbers, the same in every Windows language.
                    if (record.Properties is [var action, ..] && action.Value is { } value)
                    {
                        transitions.Add(new ShutdownTransition(time, ToInt(value)));
                    }

                    continue;
                }

                var values = Strings(record);
                if (provider == "Microsoft-Windows-Ntfs" && record.Id == NtfsMounted)
                {
                    // DriveName, DeviceName, CorruptionActionState.
                    if (values is [var letter, var device, ..] && DriveLetter(letter) is { } drive)
                    {
                        mounts.Add(new VolumeMount(time, device, drive));
                        if (values is [_, _, var state, ..] && state != "0")
                        {
                            storage.Add(new StorageEvent(time, StorageEventKind.FileSystemDamaged, provider, null, null, drive, null));
                        }
                    }

                    continue;
                }

                if (record.Id == ControllerResetId)
                {
                    // Storage miniport drivers name the adapter; other providers reuse ID 129 for unrelated things.
                    if (values.FirstOrDefault(v => v.StartsWith(@"\Device\RaidPort", StringComparison.OrdinalIgnoreCase)
                        || v.StartsWith(@"\Device\Scsi", StringComparison.OrdinalIgnoreCase)) is { } adapter)
                    {
                        storage.Add(new StorageEvent(time, StorageEventKind.ControllerReset, provider, null, null, null, adapter));
                    }

                    continue;
                }

                if (StorageKinds.TryGetValue(key, out var kind))
                {
                    storage.Add(new StorageEvent(time, kind, provider, DiskNumberIn(values), SerialIn(provider, record.Id, values), VolumeIn(values), null));
                }
            }
        }
    }

    private static List<DiskArrival> ReadArrivals(DateTimeOffset since)
    {
        var arrivals = new List<DiskArrival>();
        var query = $"*[System[EventID=1006 and TimeCreated[@SystemTime>='{Utc(since)}']]]";
        using var selector = new EventLogPropertySelector(
            [.. new[] { "DiskNumber", "SerialNumber", "Model", "BusType", "PartitionCount" }.Select(name => $"Event/EventData/Data[@Name='{name}']")]);
        foreach (var record in Records(PartitionLog, query))
        {
            using (record)
            {
                if (record.TimeCreated is not { } created || record is not EventLogRecord logRecord)
                {
                    continue;
                }

                var values = logRecord.GetPropertyValues(selector);
                if (values.Count < 5)
                {
                    continue;
                }

                var serial = Convert.ToString(values[1], CultureInfo.InvariantCulture)?.Trim() ?? string.Empty;
                arrivals.Add(new DiskArrival(
                    new DateTimeOffset(created),
                    ToInt(values[0]),
                    serial.Equals("NULL", StringComparison.OrdinalIgnoreCase) ? string.Empty : serial,
                    Convert.ToString(values[2], CultureInfo.InvariantCulture)?.Trim() ?? string.Empty,
                    (StorageBus)ToInt(values[3]),
                    ToInt(values[4])));
            }
        }

        return arrivals;
    }

    private static IEnumerable<EventRecord> Records(string log, string query)
    {
        EventLogReader reader;
        try
        {
            reader = new EventLogReader(new EventLogQuery(log, PathType.LogName, query));
        }
        catch (EventLogException)
        {
            yield break; // The log does not exist or cannot be read: report without it.
        }

        using (reader)
        {
            while (true)
            {
                EventRecord? record;
                try
                {
                    record = reader.ReadEvent();
                }
                catch (EventLogException)
                {
                    yield break;
                }

                if (record is null)
                {
                    yield break;
                }

                yield return record;
            }
        }
    }

    private static DateTimeOffset? OldestEvent(string log)
    {
        try
        {
            using var reader = new EventLogReader(new EventLogQuery(log, PathType.LogName, "*"));
            using var oldest = reader.ReadEvent();
            return oldest?.TimeCreated is { } created ? new DateTimeOffset(created) : null;
        }
        catch (EventLogException)
        {
            return null;
        }
    }

    private static List<string> Strings(EventRecord record) =>
        [.. record.Properties.Select(p => p.Value as string ?? Convert.ToString(p.Value, CultureInfo.InvariantCulture) ?? string.Empty)];

    private static string Utc(DateTimeOffset time) => time.UtcDateTime.ToString("yyyy-MM-ddTHH:mm:ss.fffZ", CultureInfo.InvariantCulture);

    private static int ToInt(object? value) => value is null ? -1 : Convert.ToInt32(value, CultureInfo.InvariantCulture);

    internal static int? DiskNumberIn(IEnumerable<string> values)
    {
        foreach (var value in values)
        {
            if (HarddiskPattern().Match(value) is { Success: true } match)
            {
                return int.Parse(match.Groups[1].ValueSpan, CultureInfo.InvariantCulture);
            }
        }

        return null;
    }

    internal static string? VolumeIn(IEnumerable<string> values)
    {
        foreach (var value in values)
        {
            if (DriveLetter(value) is { } letter)
            {
                return letter;
            }

            if (VolumeDevicePattern().Match(value) is { Success: true } match)
            {
                return match.Value;
            }
        }

        return null;
    }

    /// <summary>NTFS 140 carries the identity of the disk itself: vendor, product, serial (field 13), bus.</summary>
    private static string? SerialIn(string provider, int id, List<string> values) =>
        provider == "Microsoft-Windows-Ntfs" && id == 140 && values.Count > 13 && values[13].Trim() is { Length: > 0 } serial ? serial : null;

    internal static string? DriveLetter(string value) =>
        value.Length >= 2 && char.IsAsciiLetter(value[0]) && value[1] == ':' && (value.Length == 2 || value[2] == '\\')
            ? char.ToUpperInvariant(value[0]) + ":"
            : null;

    [GeneratedRegex(@"^\\Device\\Harddisk(\d+)\\", RegexOptions.IgnoreCase)]
    private static partial Regex HarddiskPattern();

    [GeneratedRegex(@"^\\Device\\HarddiskVolume\d+", RegexOptions.IgnoreCase)]
    private static partial Regex VolumeDevicePattern();
}

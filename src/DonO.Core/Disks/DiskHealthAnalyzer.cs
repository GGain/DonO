// SPDX-License-Identifier: GPL-3.0-or-later

namespace DonO.Core.Disks;

public enum Severity
{
    Info,
    Warning,
    Critical,
}

public enum HealthLevel
{
    Good,
    Warning,
    Critical,
}

/// <summary>What a finding is about. Texts shown to people live in the UI layer, keyed by this code.</summary>
public enum FindingCode
{
    /// <summary>The disk vanished and came back while Windows was running. Count, Times.</summary>
    Disconnected,

    /// <summary>The power-cycle counter rose more than the machine started. Count = extra cycles, After = rise, Expected = starts.</summary>
    PowerCycledAlone,

    /// <summary>
    /// The power-cycle counter rose more than the machine powered up, but no more than it started counting its restarts:
    /// only a power loss at a restart explains the rest. Count = those rises, Expected = restarts, Times = ends of their intervals.
    /// Count = Expected (at least two) means every restart cut the disk's power: how this machine restarts, not a fault.
    /// </summary>
    PowerCycledAtRestart,

    /// <summary>The disk's own failure prediction is on.</summary>
    PredictsFailure,

    /// <summary>SMART attributes at or below the vendor threshold. Detail = attribute IDs.</summary>
    AttributeFailing,

    /// <summary>A sector counter rose. Detail = <see cref="SectorKind"/>, Before, After, Since.</summary>
    SectorsGrowing,

    /// <summary>A sector counter is above zero but did not rise. Detail = <see cref="SectorKind"/>, After.</summary>
    SectorsPresent,

    /// <summary>Transfer (CRC) errors rose: cable or connector. Before, After.</summary>
    CrcErrorsGrowing,

    /// <summary>Power-loss counters (head retracts, unsafe shutdowns) rose more than the unexpected shutdowns of the machine.</summary>
    PowerLossGrowing,

    /// <summary>Storage errors in the System log. Detail = <see cref="StorageEventKind"/>, Count, Since, Until.</summary>
    IoErrors,

    /// <summary>Windows could not write cached data to the disk. Count, Until.</summary>
    DataLost,

    /// <summary>NTFS damage or repairs. Detail = drive letters, Count, Until.</summary>
    FileSystemDamaged,

    /// <summary>After = °C.</summary>
    HighTemperature,

    /// <summary>NVMe critical warning bits. Count = bit field.</summary>
    NvmeCriticalWarning,

    /// <summary>NVMe endurance used. After = %.</summary>
    NvmeWearing,

    /// <summary>NVMe unrecovered data integrity errors. Before, After.</summary>
    NvmeMediaErrors,

    /// <summary>SMART could not be read without elevation.</summary>
    SmartNeedsElevation,

    /// <summary>Counters come from CrystalDiskInfo's history. Until = its latest reading.</summary>
    UsingCrystalDiskInfo,

    /// <summary>Machine: a disk controller reset its link. Detail = driver and adapter, Count, Since, Until.</summary>
    ControllerResets,

    /// <summary>Machine: sessions that ended without a shutdown. Count, Until.</summary>
    UnexpectedShutdowns,

    /// <summary>Machine: errors on a disk number no current disk had. Detail = disk number, Count, Until.</summary>
    UnknownDiskErrors,

    /// <summary>Machine: the System log does not reach back to the start of the period. Since = oldest event.</summary>
    ShortLog,

    /// <summary>Machine: no earlier reading kept, so counters cannot be compared yet.</summary>
    NoHistory,

    /// <summary>Pool: Windows reports the pool itself unhealthy (Critical) or failing I/O on some disk (Warning). Detail = pool name.</summary>
    PoolUnhealthy,

    /// <summary>Pool: Windows has lost disks of the pool. Count, Detail = their names and serials.</summary>
    PoolMemberMissing,

    /// <summary>Pool: a disk of the pool is Critical or Warning, by DonO's check or by Windows. Disk; Detail = what Windows reports, if anything.</summary>
    PoolMemberFailing,

    /// <summary>Pool: a disk of the pool is retired, waiting to be replaced. Disk.</summary>
    PoolMemberRetired,

    /// <summary>Pool: thin virtual disks, and the pool used up to its alert threshold. After = % used, Expected = threshold.</summary>
    PoolFilling,

    /// <summary>Pool: the other disks have no room for what the fullest disk holds, to repair after it fails. Disk, Before = bytes, After = room.</summary>
    PoolNoRepairRoom,

    /// <summary>Pool: once a disk fails, fewer disks are left than a stripe of a virtual disk needs. Count = left, Expected = needed, Detail = virtual disk.</summary>
    PoolTooFewDisks,

    /// <summary>Virtual disk: detached, or no longer has data integrity. Detail = its name.</summary>
    SpaceFailed,

    /// <summary>Virtual disk: detached by an administrator or a setting, not by a failure. Detail = its name.</summary>
    SpaceOffline,

    /// <summary>Virtual disk: has lost redundancy (a copy is missing). Detail = its name.</summary>
    SpaceDegraded,

    /// <summary>Virtual disk: Windows is repairing it. Detail = its name.</summary>
    SpaceRepairing,

    /// <summary>Virtual disk of Storage Spaces whose pool Windows did not report: its state is not known.</summary>
    PoolUnread,
}

public sealed record DiskFinding(FindingCode Code, Severity Severity)
{
    public string? Detail { get; init; }

    /// <summary>Another disk the finding is about: a disk of the pool, for a finding of its virtual disk.</summary>
    public int? Disk { get; init; }
    public long? Count { get; init; }
    public long? Before { get; init; }
    public long? After { get; init; }
    public long? Expected { get; init; }
    public DateTimeOffset? Since { get; init; }
    public DateTimeOffset? Until { get; init; }
    public IReadOnlyList<DateTimeOffset> Times { get; init; } = [];
}

/// <param name="Latest">Latest counters known: read now, or from history when the disk could not be read now.</param>
public sealed record DiskHealth(DiskReading Disk, HealthLevel Level, IReadOnlyList<DiskFinding> Findings, DiskSnapshot? Latest)
{
    /// <summary>Every reading kept for this disk, oldest first: DonO's own, CrystalDiskInfo's, and the one taken now.</summary>
    public IReadOnlyList<DiskSnapshot> History { get; init; } = [];

    /// <summary>The power-cycle counter between consecutive readings, for the intervals that reach into the period.</summary>
    public IReadOnlyList<PowerCycleStep> PowerCycleSteps { get; init; } = [];

    /// <summary>Errors and disconnections in the period, per day and kind.</summary>
    public IReadOnlyList<DailyEventCount> DailyEvents { get; init; } = [];
}

public sealed record DiskHealthReport(
    DateTimeOffset Now,
    DateTimeOffset Since,
    DateTimeOffset? SystemLogStart,
    bool Elevated,
    IReadOnlyList<DiskHealth> Disks,
    IReadOnlyList<DiskFinding> MachineFindings)
{
    /// <summary>Boots, wakes, sleeps, shutdowns and power cuts of the machine in the period, oldest first.</summary>
    public IReadOnlyList<PowerEvent> PowerEvents { get; init; } = [];

    /// <summary>Disk controller resets in the period, per day.</summary>
    public IReadOnlyList<DailyEventCount> MachineDailyEvents { get; init; } = [];

    /// <summary>The Storage Spaces pools, with the findings about them. Their virtual disks carry the same findings.</summary>
    public IReadOnlyList<PoolHealthReport> Pools { get; init; } = [];

    /// <summary>The disks the user chose; <see cref="DiskSelection.None"/> when the report covers every disk.</summary>
    /// <remarks>The machine findings and events still cover the whole machine.</remarks>
    public DiskSelection Selection { get; init; } = DiskSelection.None;

    /// <summary>What of <see cref="Selection"/> is on no disk: a drive letter not in use, a disk number that is not there.</summary>
    public DiskSelection NotFound { get; init; } = DiskSelection.None;

    /// <summary>DonO's own history file of this run, or null when the report did not come from <see cref="DiskHealthCheck"/>.</summary>
    public string? HistoryPath { get; init; }

    /// <summary>
    /// Why <see cref="HistoryPath"/> could not be read, or null. The check ran on without it: counters were compared
    /// with CrystalDiskInfo's history only, so a rise since DonO's last reading may be missed.
    /// </summary>
    public FileProblem? HistoryReadProblem { get; init; }

    /// <summary>
    /// Why this reading was not added to <see cref="HistoryPath"/>, or null. Equal to <see cref="HistoryReadProblem"/>
    /// when the file could not be read: DonO does not add to a file it cannot read, nor writes the reading anywhere else.
    /// </summary>
    public FileProblem? HistoryWriteProblem { get; init; }
}

/// <summary>One interval between two readings of a disk's power-cycle counter, with the machine's power-ups inside it.</summary>
/// <param name="MachineStarts">Every start of Windows (boots and restarts) and wake from sleep after <paramref name="From"/>, up to <paramref name="To"/>.</param>
/// <param name="Judged">
/// The interval starts inside the period and inside the System log, and the counter did not go back: every power-up in it is known.
/// </param>
public sealed record PowerCycleStep(DateTimeOffset From, DateTimeOffset To, long Before, long After, int MachineStarts, bool Judged)
{
    /// <summary>Of <see cref="MachineStarts"/>, the restarts: the machine stayed on, so the disk usually kept its power.</summary>
    public int Restarts { get; init; }

    /// <summary>Power cycles not even every start explains, restarts included: the disk lost power on its own.</summary>
    public long Unexplained => Judged ? Math.Max(0, After - Before - MachineStarts) : 0;

    /// <summary>
    /// Power cycles beyond the boots after a shutdown and the wakes, up to the restarts: they mean the disk lost its power at a
    /// restart, which some machines do, or on its own. In an interval where the disk surely lost power on its own
    /// (<see cref="Unexplained"/> above 0), the restarts tell nothing more: 0.
    /// </summary>
    public long AtRestart => Judged && Unexplained == 0 ? Math.Clamp(After - Before - (MachineStarts - Restarts), 0, Restarts) : 0;

    /// <summary>The interval shows whether its restarts cut the disk's power: judged, and not already a power loss of the disk alone.</summary>
    public bool TellsRestarts => Judged && Unexplained == 0;

    /// <summary>
    /// Only when the disk lost power in the interval (<see cref="Unexplained"/> or <see cref="AtRestart"/> above 0): what the
    /// System log says about the disk inside it, oldest first. The counter tells how many times, never when; a burst of
    /// "not ready" while the disk spins up again often shows the moment. At most <see cref="DiskHealthAnalyzer.MaxBursts"/>.
    /// </summary>
    public IReadOnlyList<EventBurst> Events { get; init; } = [];

    /// <summary>Bursts left out of <see cref="Events"/> past the limit.</summary>
    public int EventsLeftOut { get; init; }
}

/// <summary>Events of one kind on one disk, each at most <see cref="DiskHealthAnalyzer.BurstGap"/> after the one before.</summary>
public sealed record EventBurst(DateTimeOffset Time, DateTimeOffset Until, StorageEventKind Kind, int Count);

/// <summary>How many events of one kind a disk, or the machine, had on one day.</summary>
/// <param name="Day">The day in the time zone the event was logged in.</param>
/// <param name="Kind">For a disk, <see cref="StorageEventKind.SurpriseRemoval"/> counts its disconnections.</param>
public sealed record DailyEventCount(DateOnly Day, StorageEventKind Kind, int Count);

/// <summary>
/// Turns readings, history and Windows logs into findings. Pure: every input is passed in, so each rule is testable.
/// Rules and thresholds are explained in docs/disks/DISK-HEALTH.md.
/// </summary>
public static class DiskHealthAnalyzer
{
    /// <summary>Power cycles beyond the machine's starts before a warning; small mismatches come from timing.</summary>
    public const int PowerCycleWarning = 2;
    public const int PowerCycleCritical = 4;

    /// <summary>An event logged a little before the arrival of its disk number still belongs to that disk.</summary>
    private static readonly TimeSpan ArrivalSlack = TimeSpan.FromSeconds(10);

    /// <summary>Events of one kind closer than this to each other make one burst.</summary>
    public static readonly TimeSpan BurstGap = TimeSpan.FromMinutes(2);

    /// <summary>Bursts kept for one interval of the power-cycle counter; the rest are only counted.</summary>
    public const int MaxBursts = 12;

    /// <param name="pools">The Storage Spaces pools; empty when there is none, null when Windows could not be asked.</param>
    public static DiskHealthReport Analyze(
        DateTimeOffset now,
        DateTimeOffset since,
        IReadOnlyList<DiskReading> disks,
        DiskLog log,
        IReadOnlyList<DiskSnapshot> history,
        bool elevated,
        IReadOnlyList<StoragePool>? pools = null)
    {
        var resolver = new DiskResolver(disks, log);
        var recent = log.Storage.Where(e => e.Time >= since && e.Kind != StorageEventKind.ControllerReset).ToList();
        var eventsBySerial = recent.Select(e => (Event: e, Serial: resolver.SerialOf(e)))
            .Where(x => x.Serial is not null).GroupBy(x => x.Serial!).ToDictionary(g => g.Key, g => g.Select(x => x.Event).ToList());

        var results = new List<DiskHealth>();
        foreach (var disk in disks)
        {
            var findings = new List<DiskFinding>();
            var past = disk.Serial.Length == 0 ? [] : history.Where(s => s.Serial == disk.Serial).OrderBy(s => s.Time).ToList();
            var live = disk.Counters is { } counters && disk.Serial.Length > 0 ? new DiskSnapshot(now, disk.Serial, DiskSnapshot.DonOSource, counters) : null;
            var series = live is null ? past : [.. past, live];
            if (!disk.CountsPowerLoss)
            {
                // Older DonO versions kept C0 as power loss on every disk; on these it counts something else.
                series = [.. series.Select(s => s.Counters.PowerOffRetracts is null ? s : s with { Counters = s.Counters with { PowerOffRetracts = null } })];
            }

            var events = eventsBySerial.GetValueOrDefault(disk.Serial) ?? [];
            var steps = PowerCycleSteps(series, log, since);

            findings.AddRange(Disconnections(disk, log, events, since));
            findings.AddRange(ErrorEvents(disk, events));
            findings.AddRange(PowerCycles(steps));
            findings.AddRange(Sectors(series, since));
            findings.AddRange(Growth(series, since, c => c.CrcErrors, FindingCode.CrcErrorsGrowing, Severity.Warning));
            findings.AddRange(PowerLoss(series, log, since));
            findings.AddRange(SmartFlags(disk));
            findings.AddRange(Nvme(disk, series, since));
            findings.AddRange(Temperature(disk));
            findings.AddRange(Sources(disk, past));

            var level = LevelOf(findings);
            var disconnections = findings.FirstOrDefault(f => f.Code == FindingCode.Disconnected)?.Times ?? [];
            var timeline = events.Where(e => e.Kind != StorageEventKind.SurpriseRemoval).Select(e => (e.Time, e.Kind))
                .Concat(disconnections.Select(t => (t, StorageEventKind.SurpriseRemoval))).ToList();
            results.Add(new DiskHealth(disk, level, [.. findings.OrderByDescending(f => f.Severity)], series.LastOrDefault())
            {
                History = series,
                PowerCycleSteps = [.. steps.Select(s => WithEvents(s, timeline))],
                DailyEvents = Daily(timeline),
            });
        }

        var poolReports = Pools(results, pools);
        return new DiskHealthReport(now, since, log.SystemLogStart, elevated, results,
            [.. MachineFindings(log, since, recent, resolver, history)])
        {
            Pools = poolReports,
            PowerEvents = [.. log.Power.Where(p => p.Time >= since).OrderBy(p => p.Time)],
            MachineDailyEvents = Daily(log.Storage.Where(e => e.Time >= since && e.Kind == StorageEventKind.ControllerReset).Select(e => (e.Time, e.Kind))),
        };
    }

    private static HealthLevel LevelOf(IEnumerable<DiskFinding> findings)
    {
        var list = findings as IReadOnlyCollection<DiskFinding> ?? [.. findings];
        return list.Any(f => f.Severity == Severity.Critical) ? HealthLevel.Critical
            : list.Any(f => f.Severity == Severity.Warning) ? HealthLevel.Warning
            : HealthLevel.Good;
    }

    /// <summary>
    /// Judges each pool from Windows' report and from its disks' results, then gives each virtual disk the findings of its
    /// pool and its own, so that its level, and the drive letters on it, say how safe its data is (docs/disks/DISK-HEALTH.md §10).
    /// </summary>
    private static List<PoolHealthReport> Pools(List<DiskHealth> results, IReadOnlyList<StoragePool>? pools)
    {
        var reports = new List<PoolHealthReport>();
        var judged = new HashSet<int>();
        foreach (var pool in pools ?? [])
        {
            var (common, spaces) = StoragePoolAnalyzer.Analyze(pool, results);
            List<DiskFinding> all = [.. common, .. spaces.Values.SelectMany(f => f)];
            reports.Add(new PoolHealthReport(pool, LevelOf(all), [.. all.OrderByDescending(f => f.Severity)]));
            foreach (var (space, own) in spaces)
            {
                foreach (var number in space.DiskNumbers)
                {
                    var index = results.FindIndex(h => h.Disk.Number == number);
                    if (index >= 0)
                    {
                        List<DiskFinding> findings = [.. results[index].Findings, .. common, .. own];
                        results[index] = results[index] with { Level = LevelOf(findings), Findings = [.. findings.OrderByDescending(f => f.Severity)] };
                        judged.Add(number);
                    }
                }
            }
        }

        for (var i = 0; i < results.Count; i++)
        {
            if (results[i].Disk.Bus == Native.StorageBus.Spaces && !judged.Contains(results[i].Disk.Number))
            {
                results[i] = results[i] with { Findings = [.. results[i].Findings, new DiskFinding(FindingCode.PoolUnread, Severity.Info)] };
            }
        }

        return reports;
    }

    /// <summary>Temperatures from which a disk of this kind gets a warning, then a critical finding.</summary>
    public static (int Warning, int Critical) TemperatureLimits(DiskKind kind) => kind == DiskKind.HardDisk ? (55, 60) : (70, 80);

    private static List<DailyEventCount> Daily(IEnumerable<(DateTimeOffset Time, StorageEventKind Kind)> events) =>
        [.. events.GroupBy(e => (Day: DateOnly.FromDateTime(e.Time.DateTime), e.Kind))
            .OrderBy(g => g.Key.Day).ThenBy(g => g.Key.Kind)
            .Select(g => new DailyEventCount(g.Key.Day, g.Key.Kind, g.Count()))];

    private static IEnumerable<DiskFinding> Disconnections(DiskReading disk, DiskLog log, List<StorageEvent> events, DateTimeOffset since)
    {
        if (disk.IsDetachable || disk.Serial.Length == 0)
        {
            yield break;
        }

        var arrivals = log.Arrivals.Where(a => a.Serial == disk.Serial).ToList();
        if (disk.Volumes.Count == 0 && !arrivals.Any(a => a.PartitionCount > 0))
        {
            yield break; // A blank disk always arrives without partitions.
        }

        // "Arrived with no partition" is how Windows logs a disk that dropped out; the next arrival brings it back.
        var drops = arrivals.Where(a => a.Time >= since && a.PartitionCount == 0).Select(a => a.Time).Order().ToList();
        if (drops.Count == 0)
        {
            drops = [.. events.Where(e => e.Kind == StorageEventKind.SurpriseRemoval).Select(e => e.Time).Order()];
        }

        if (drops.Count > 0)
        {
            yield return new DiskFinding(FindingCode.Disconnected, Severity.Critical)
            {
                Count = drops.Count,
                Since = drops[0],
                Until = drops[^1],
                Times = drops,
            };
        }
    }

    private static IEnumerable<DiskFinding> ErrorEvents(DiskReading disk, List<StorageEvent> events)
    {
        foreach (var group in events.Where(e => e.Kind != StorageEventKind.SurpriseRemoval).GroupBy(e => e.Kind).OrderBy(g => g.Key))
        {
            var times = group.Select(e => e.Time).Order().ToList();
            var finding = group.Key switch
            {
                StorageEventKind.DelayedWriteFailed => new DiskFinding(FindingCode.DataLost, Severity.Critical),
                StorageEventKind.FileSystemDamaged => new DiskFinding(FindingCode.FileSystemDamaged, Severity.Warning)
                {
                    // Letters the disk has now; a letter it had back then would only confuse.
                    Detail = string.Join(", ", group.Select(e => e.Volume).OfType<string>()
                        .Where(v => disk.Volumes.Any(d => d.Letter == v)).Distinct().Order()),
                },
                StorageEventKind.BadBlock or StorageEventKind.HardwareFailure =>
                    new DiskFinding(FindingCode.IoErrors, Severity.Critical) { Detail = group.Key.ToString() },
                _ => new DiskFinding(FindingCode.IoErrors, Severity.Warning) { Detail = group.Key.ToString() },
            };
            yield return finding with { Count = times.Count, Since = times[0], Until = times[^1] };
        }
    }

    /// <summary>
    /// A disk's power-cycle counter rises when the machine powers up: a boot after a shutdown or a wake from sleep. A restart
    /// usually keeps the disks powered, but not on every machine, so every start counted is an upper bound: rises beyond it mean
    /// the disk lost power on its own. Rises beyond the power-ups alone, but within the restarts, are reported apart (§5.3).
    /// Only intervals that start inside the period are judged: power events are read from its start, and none exist before the log's.
    /// Intervals that end before the period are left out.
    /// </summary>
    private static List<PowerCycleStep> PowerCycleSteps(List<DiskSnapshot> series, DiskLog log, DateTimeOffset since)
    {
        var starts = log.Power.Where(p => p.Kind is PowerEventKind.Boot or PowerEventKind.Restart or PowerEventKind.Resume).Select(p => p.Time).Order().ToList();
        var restarts = log.Power.Where(p => p.Kind == PowerEventKind.Restart).Select(p => p.Time).ToList();
        var points = Points(series, c => c.PowerCycles);
        var steps = new List<PowerCycleStep>();
        for (var i = 1; i < points.Count; i++)
        {
            var (from, before) = points[i - 1];
            var (to, after) = points[i];
            if (to <= since)
            {
                continue;
            }

            var judged = log.SystemLogStart is { } logStart && from >= since && from >= logStart && after >= before;
            steps.Add(new PowerCycleStep(from, to, before, after, starts.Count(t => t > from && t <= to), judged)
            {
                Restarts = restarts.Count(t => t > from && t <= to),
            });
        }

        return steps;
    }

    /// <summary>For an interval where the disk lost power: its events inside it, as bursts, to show when that most likely happened.</summary>
    private static PowerCycleStep WithEvents(PowerCycleStep step, List<(DateTimeOffset Time, StorageEventKind Kind)> timeline)
    {
        if (step.Unexplained == 0 && step.AtRestart == 0)
        {
            return step;
        }

        var bursts = new List<EventBurst>();
        foreach (var kind in timeline.Where(e => e.Time > step.From && e.Time <= step.To).GroupBy(e => e.Kind))
        {
            EventBurst? open = null;
            foreach (var time in kind.Select(e => e.Time).Order())
            {
                if (open is not null && time - open.Until <= BurstGap)
                {
                    open = open with { Until = time, Count = open.Count + 1 };
                    continue;
                }

                if (open is not null)
                {
                    bursts.Add(open);
                }

                open = new EventBurst(time, time, kind.Key, 1);
            }

            bursts.Add(open!);
        }

        var ordered = bursts.OrderBy(b => b.Time).ThenBy(b => b.Kind).ToList();
        return step with { Events = [.. ordered.Take(MaxBursts)], EventsLeftOut = Math.Max(0, ordered.Count - MaxBursts) };
    }

    private static IEnumerable<DiskFinding> PowerCycles(List<PowerCycleStep> steps)
    {
        var judged = steps.Where(s => s.Judged).ToList();
        var extra = judged.Sum(s => s.Unexplained);
        if (extra >= PowerCycleWarning)
        {
            yield return new DiskFinding(FindingCode.PowerCycledAlone, extra >= PowerCycleCritical ? Severity.Critical : Severity.Warning)
            {
                Count = extra,
                After = judged.Sum(s => s.After - s.Before),
                Expected = judged.Sum(s => s.MachineStarts),
                Since = judged[0].From,
                Until = judged[^1].To,
                Times = [.. judged.Where(s => s.Unexplained > 0).Select(s => s.To)],
            };
        }

        // Rises only a restart explains. If every restart raised the counter, this machine cuts the disk's power when it
        // restarts: worth knowing, not a fault. If some restarts did not, the others most likely did not either.
        // Restarts in intervals where the disk lost power on its own anyway are left out: they show neither.
        var atRestart = judged.Sum(s => s.AtRestart);
        if (atRestart > 0)
        {
            var finding = new DiskFinding(FindingCode.PowerCycledAtRestart, Severity.Info)
            {
                Count = atRestart,
                Expected = judged.Where(s => s.TellsRestarts).Sum(s => s.Restarts),
                Since = judged[0].From,
                Until = judged[^1].To,
                Times = [.. judged.Where(s => s.AtRestart > 0).Select(s => s.To)],
            };
            yield return !EveryRestartCutsPower(finding) && atRestart >= PowerCycleWarning ? finding with { Severity = Severity.Warning } : finding;
        }
    }

    /// <summary>
    /// For <see cref="FindingCode.PowerCycledAtRestart"/>: every restart, at least two, raised the counter. The machine cuts the
    /// disk's power when it restarts, which is how it works, not a fault.
    /// </summary>
    public static bool EveryRestartCutsPower(DiskFinding finding) =>
        finding.Code == FindingCode.PowerCycledAtRestart && finding.Count == finding.Expected && finding.Expected >= PowerCycleWarning;

    private static IEnumerable<DiskFinding> Sectors(List<DiskSnapshot> series, DateTimeOffset since)
    {
        foreach (var kind in Enum.GetValues<SectorKind>())
        {
            var points = Points(series, c => c.SectorCount(kind));
            if (points.Count == 0)
            {
                continue;
            }

            var latest = points[^1].Value;
            var grown = Growth(points, since, FindingCode.SectorsGrowing, Severity.Critical);
            if (grown is not null)
            {
                yield return grown with { Detail = kind.ToString() };
            }
            else if (latest > points[0].Value)
            {
                // Rose before the period and stayed there since.
                yield return new DiskFinding(FindingCode.SectorsGrowing, Severity.Warning)
                {
                    Detail = kind.ToString(),
                    Before = points[0].Value,
                    After = latest,
                    Since = points[0].Time,
                    Until = FirstReached(points, points[0].Time, latest),
                };
            }
            else if (latest > 0)
            {
                yield return new DiskFinding(FindingCode.SectorsPresent, Severity.Warning) { Detail = kind.ToString(), After = latest };
            }
        }
    }

    private static IEnumerable<DiskFinding> Growth(List<DiskSnapshot> series, DateTimeOffset since, Func<DiskCounters, long?> counter, FindingCode code, Severity severity)
    {
        if (Growth(Points(series, counter), since, code, severity) is { } finding)
        {
            yield return finding;
        }
    }

    /// <summary>
    /// The counter is higher now than at the start of the period (the last reading before it, or the first one in it).
    /// Since = that reading, Until = the first reading that showed the current value.
    /// </summary>
    private static DiskFinding? Growth(List<(DateTimeOffset Time, long Value)> points, DateTimeOffset since, FindingCode code, Severity severity)
    {
        if (points.Count < 2)
        {
            return null;
        }

        var baseline = points.LastOrDefault(p => p.Time < since) is { Time.Ticks: > 0 } before ? before : points[0];
        var latest = points[^1].Value;
        return latest > baseline.Value
            ? new DiskFinding(code, severity)
            {
                Before = baseline.Value,
                After = latest,
                Since = baseline.Time,
                Until = FirstReached(points, baseline.Time, latest),
            }
            : null;
    }

    private static DateTimeOffset FirstReached(List<(DateTimeOffset Time, long Value)> points, DateTimeOffset after, long value) =>
        points.First(p => p.Time > after && p.Value == value).Time;

    /// <summary>Head retracts and unsafe shutdowns rise when power goes without warning; a power cut of the whole machine explains some.</summary>
    private static IEnumerable<DiskFinding> PowerLoss(List<DiskSnapshot> series, DiskLog log, DateTimeOffset since)
    {
        if (log.SystemLogStart is not { } logStart)
        {
            yield break;
        }

        var cuts = log.Power.Where(p => p.Kind == PowerEventKind.UnexpectedShutdown).Select(p => p.Time).ToList();
        var points = Points(series, c => c.PowerOffRetracts);
        long extra = 0;
        DateTimeOffset? first = null, last = null;
        for (var i = 1; i < points.Count; i++)
        {
            var (from, before) = points[i - 1];
            var (to, after) = points[i];
            if (from < since || from < logStart || after < before)
            {
                continue;
            }

            first ??= from;
            last = to;
            extra += Math.Max(0, after - before - cuts.Count(t => t > from && t <= to));
        }

        if (extra >= PowerCycleWarning)
        {
            yield return new DiskFinding(FindingCode.PowerLossGrowing, Severity.Warning) { Count = extra, Since = first, Until = last };
        }
    }

    private static IEnumerable<DiskFinding> SmartFlags(DiskReading disk)
    {
        if (disk.PredictsFailure == true)
        {
            yield return new DiskFinding(FindingCode.PredictsFailure, Severity.Critical);
        }

        if (disk.Smart?.Attributes.Where(a => a.IsFailing).Select(a => a.Id.ToString("X2", System.Globalization.CultureInfo.InvariantCulture)).ToList() is { Count: > 0 } failing)
        {
            yield return new DiskFinding(FindingCode.AttributeFailing, Severity.Critical) { Detail = string.Join(", ", failing) };
        }
    }

    private static IEnumerable<DiskFinding> Nvme(DiskReading disk, List<DiskSnapshot> series, DateTimeOffset since)
    {
        if (disk.Nvme is not { } health)
        {
            yield break;
        }

        if (health.CriticalWarning != 0)
        {
            yield return new DiskFinding(FindingCode.NvmeCriticalWarning, Severity.Critical) { Count = health.CriticalWarning };
        }

        if (health.PercentageUsed >= 90)
        {
            yield return new DiskFinding(FindingCode.NvmeWearing, health.PercentageUsed >= 100 ? Severity.Critical : Severity.Warning)
            {
                After = health.PercentageUsed,
            };
        }

        if (health.MediaErrors > 0)
        {
            var grown = Growth(Points(series, c => c.MediaErrors), since, FindingCode.NvmeMediaErrors, Severity.Critical);
            yield return grown ?? new DiskFinding(FindingCode.NvmeMediaErrors, Severity.Warning) { After = health.MediaErrors };
        }
    }

    private static IEnumerable<DiskFinding> Temperature(DiskReading disk)
    {
        if (disk.Counters?.TemperatureC is not { } celsius)
        {
            yield break;
        }

        var (warning, critical) = TemperatureLimits(disk.Kind);
        if (celsius >= warning)
        {
            yield return new DiskFinding(FindingCode.HighTemperature, celsius >= critical ? Severity.Critical : Severity.Warning) { After = celsius };
        }
    }

    private static IEnumerable<DiskFinding> Sources(DiskReading disk, List<DiskSnapshot> past)
    {
        if (disk.SmartMissing != Native.SmartMissingReason.NeedsElevation)
        {
            yield break;
        }

        yield return new DiskFinding(FindingCode.SmartNeedsElevation, Severity.Info);
        if (past.LastOrDefault(s => s.Source == DiskSnapshot.CrystalDiskInfoSource) is { } imported)
        {
            yield return new DiskFinding(FindingCode.UsingCrystalDiskInfo, Severity.Info) { Until = imported.Time };
        }
    }

    private static IEnumerable<DiskFinding> MachineFindings(
        DiskLog log, DateTimeOffset since, List<StorageEvent> recent, DiskResolver resolver, IReadOnlyList<DiskSnapshot> history)
    {
        foreach (var adapter in log.Storage.Where(e => e.Time >= since && e.Kind == StorageEventKind.ControllerReset)
            .GroupBy(e => $"{e.Provider} {e.Device}").OrderBy(g => g.Key))
        {
            var times = adapter.Select(e => e.Time).Order().ToList();
            yield return new DiskFinding(FindingCode.ControllerResets, Severity.Warning)
            {
                Detail = adapter.Key,
                Count = times.Count,
                Since = times[0],
                Until = times[^1],
            };
        }

        var cuts = log.Power.Where(p => p.Time >= since && p.Kind == PowerEventKind.UnexpectedShutdown).Select(p => p.Time).Order().ToList();
        if (cuts.Count > 0)
        {
            yield return new DiskFinding(FindingCode.UnexpectedShutdowns, cuts.Count > 1 ? Severity.Warning : Severity.Info)
            {
                Count = cuts.Count,
                Until = cuts[^1],
                Times = cuts,
            };
        }

        foreach (var unknown in recent.Where(e => e.DiskNumber is not null && resolver.SerialOf(e) is null).GroupBy(e => e.DiskNumber!.Value))
        {
            yield return new DiskFinding(FindingCode.UnknownDiskErrors, Severity.Warning)
            {
                Detail = unknown.Key.ToString(System.Globalization.CultureInfo.InvariantCulture),
                Count = unknown.Count(),
                Until = unknown.Max(e => e.Time),
            };
        }

        if (log.SystemLogStart is { } start && start > since)
        {
            yield return new DiskFinding(FindingCode.ShortLog, Severity.Info) { Since = start };
        }

        if (history.Count == 0)
        {
            yield return new DiskFinding(FindingCode.NoHistory, Severity.Info);
        }
    }

    /// <summary>One value per moment, oldest first; readings without that counter are skipped.</summary>
    private static List<(DateTimeOffset Time, long Value)> Points(List<DiskSnapshot> series, Func<DiskCounters, long?> counter)
    {
        var points = new List<(DateTimeOffset Time, long Value)>();
        foreach (var snapshot in series.OrderBy(s => s.Time))
        {
            if (counter(snapshot.Counters) is not { } value)
            {
                continue;
            }

            if (points.Count > 0 && points[^1].Time == snapshot.Time)
            {
                points[^1] = (snapshot.Time, value);
            }
            else
            {
                points.Add((snapshot.Time, value));
            }
        }

        return points;
    }

    /// <summary>Finds which disk (by serial) a log event is about.</summary>
    private sealed class DiskResolver(IReadOnlyList<DiskReading> disks, DiskLog log)
    {
        private readonly List<DiskArrival> _arrivals = [.. log.Arrivals.OrderBy(a => a.Time)];
        private readonly DateTimeOffset? _lastBoot = log.Power.Where(p => p.Kind is PowerEventKind.Boot or PowerEventKind.Restart)
            .Select(p => (DateTimeOffset?)p.Time).Max();
        private readonly Dictionary<string, DateTimeOffset> _firstArrival = log.Arrivals.Where(a => a.Serial.Length > 0)
            .GroupBy(a => a.Serial).ToDictionary(g => g.Key, g => g.Min(a => a.Time));

        public string? SerialOf(StorageEvent e)
        {
            if (e.Serial is { Length: > 0 } serial)
            {
                return disks.Any(d => d.Serial == serial) ? serial : null;
            }

            if (e.DiskNumber is { } number)
            {
                // Disk numbers are handed out again at each arrival; the last arrival under that number names the disk.
                var arrival = _arrivals.LastOrDefault(a => a.DiskNumber == number && a.Time <= e.Time + ArrivalSlack);
                if (arrival.Serial is { Length: > 0 } arrived)
                {
                    return arrived;
                }

                return _lastBoot is { } boot && e.Time >= boot ? disks.FirstOrDefault(d => d.Number == number)?.Serial : null;
            }

            if (e.Volume is { } volume)
            {
                var letter = volume.Length == 2 ? volume
                    : log.Mounts.Where(m => m.Device.Equals(volume, StringComparison.OrdinalIgnoreCase) && m.Time <= e.Time)
                        .Select(m => m.Letter).LastOrDefault();
                var owner = letter is null ? null : disks.FirstOrDefault(d => d.Volumes.Any(v => v.Letter == letter));
                if (owner is null)
                {
                    return null;
                }

                // Letters are today's. Before this disk was first seen, the letter belonged to another disk.
                return _firstArrival.TryGetValue(owner.Serial, out var first) && e.Time < first - ArrivalSlack ? null : owner.Serial;
            }

            return null;
        }
    }
}

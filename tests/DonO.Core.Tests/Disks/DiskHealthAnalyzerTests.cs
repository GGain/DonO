// SPDX-License-Identifier: GPL-3.0-or-later

using System.Globalization;
using DonO.Core.Disks;
using DonO.Native;

namespace DonO.Core.Tests.Disks;

/// <summary>
/// The rules of docs/disks/DISK-HEALTH.md §5. Times, serials and counters come from the machine where the
/// rules were designed (December 2026): J: and F: dropping out, the Toshiba losing sectors, the SAS card resets.
/// </summary>
public class DiskHealthAnalyzerTests
{
    private static readonly DateTimeOffset Now = T("2026-12-11 17:00:00");
    private static readonly DateTimeOffset Since = Now.AddDays(-30);
    private static readonly DateTimeOffset LogStart = T("2026-11-07 09:53:27");

    private const string J = "W9ALVXSC";
    private const string F = "W9A7SVNW";
    private const string Toshiba = "77RE35PFS";
    private const string Seagate2Tb = "WK20CDDW";

    /// <summary>Wakes, boots and restarts of 8–11 December. The restarts (02:32, 02:33, 19:10) did not power-cycle the Toshiba.</summary>
    private static readonly PowerEvent[] PowerUps =
    [
        Resume("2026-12-08 04:02:37"), Resume("2026-12-08 13:59:38"), Resume("2026-12-08 20:25:32"), Resume("2026-12-09 10:40:30"),
        Resume("2026-12-10 02:29:32"), Restart("2026-12-10 02:32:01"), Restart("2026-12-10 02:33:26"), Boot("2026-12-10 19:05:14"),
        Restart("2026-12-10 19:10:10"), Boot("2026-12-11 08:52:17"),
    ];

    [Fact]
    public void DiskThatDropsOut_IsCritical_WithEachMoment()
    {
        var log = Log(arrivals:
        [
            Arrival("2026-12-10 19:10:12", 0, J, 2),
            Arrival("2026-12-10 19:10:42", 0, J, 0),
            Arrival("2026-12-10 19:10:44", 0, J, 2),
            Arrival("2026-12-10 20:26:50", 0, J, 0),
            Arrival("2026-12-10 20:26:55", 0, J, 2),
            Arrival("2026-12-11 08:52:19", 0, J, 2),
        ]);

        var finding = Single(Analyze([Disk(0, J, "J:")], log), FindingCode.Disconnected);

        Assert.Equal(Severity.Critical, finding.Severity);
        Assert.Equal(2, finding.Count);
        Assert.Equal([T("2026-12-10 19:10:42"), T("2026-12-10 20:26:50")], finding.Times);
    }

    [Fact]
    public void BootArrivals_PluggableDisks_AndBlankDisks_AreNotDropouts()
    {
        var log = Log(arrivals:
        [
            Arrival("2026-12-10 19:05:15", 4, Seagate2Tb, 2), Arrival("2026-12-11 08:52:19", 4, Seagate2Tb, 2),
            Arrival("2026-12-10 20:00:00", 8, "USBSTICK", 0), Arrival("2026-12-10 20:05:00", 8, "USBSTICK", 1),
            Arrival("2026-12-10 21:00:00", 9, "BLANK", 0), Arrival("2026-12-11 08:52:19", 9, "BLANK", 0),
        ]);

        var report = Analyze([Disk(4, Seagate2Tb, "D:"), Disk(8, "USBSTICK", "U:", StorageBus.Usb), Disk(9, "BLANK")], log);

        Assert.All(report.Disks, d => Assert.DoesNotContain(d.Findings, f => f.Code == FindingCode.Disconnected));
    }

    [Fact]
    public void Dropouts_OlderThanThePeriod_AreNotCounted()
    {
        var log = Log(arrivals: [Arrival("2026-11-01 10:00:00", 0, J, 0), Arrival("2026-11-01 10:00:05", 0, J, 2)]);

        Assert.DoesNotContain(Analyze([Disk(0, J, "J:")], log).Disks[0].Findings, f => f.Code == FindingCode.Disconnected);
    }

    [Fact]
    public void WithoutArrivalEvents_SurpriseRemovals_CountAsDropouts()
    {
        var log = Log(
            power: [Boot("2026-12-10 19:10:10")],
            storage: [Storage("2026-12-10 20:26:55", StorageEventKind.SurpriseRemoval, disk: 1)]);

        var finding = Single(Analyze([Disk(0, J, "J:"), Disk(1, F, "F:")], log), FindingCode.Disconnected, F);

        Assert.Equal(1, finding.Count);
    }

    [Fact]
    public void DiskNumbers_AreThoseOfTheLastArrival()
    {
        // On the motherboard ports J: was disk 3 and the Toshiba disk 0; on the SAS card J: became disk 0.
        var log = Log(
            arrivals:
            [
                Arrival("2026-12-10 02:33:28", 0, Toshiba, 3), Arrival("2026-12-10 02:33:29", 3, J, 2),
                Arrival("2026-12-10 19:10:12", 0, J, 2), Arrival("2026-12-10 19:10:12", 2, Toshiba, 3),
            ],
            storage:
            [
                Storage("2026-12-10 02:40:00", StorageEventKind.Retried, disk: 3),
                Storage("2026-12-10 02:41:00", StorageEventKind.Retried, disk: 0),
                Storage("2026-12-10 22:02:43", StorageEventKind.Retried, disk: 0),
            ]);

        var report = Analyze([Disk(0, J, "J:"), Disk(2, Toshiba, "H: I:")], log);

        Assert.Equal(2, Single(report, FindingCode.IoErrors, J).Count);
        Assert.Equal(1, Single(report, FindingCode.IoErrors, Toshiba).Count);
    }

    [Fact]
    public void DriveLetters_DoNotReachBackBeforeTheDiskWasPluggedIn()
    {
        // The 2 TB disk took the letter D: on 10 December; the write failure of 16 November was another disk's.
        var log = Log(
            arrivals: [Arrival("2026-12-10 19:05:15", 4, Seagate2Tb, 2)],
            storage:
            [
                Storage("2026-11-16 15:29:00", StorageEventKind.DelayedWriteFailed, volume: "D:"),
                Storage("2026-12-10 21:00:00", StorageEventKind.DelayedWriteFailed, volume: "D:"),
            ]);

        var finding = Single(Analyze([Disk(4, Seagate2Tb, "D:")], log), FindingCode.DataLost);

        Assert.Equal(Severity.Critical, finding.Severity);
        Assert.Equal(1, finding.Count);
    }

    [Fact]
    public void VolumeDevices_AreResolvedThroughTheMountEvents()
    {
        var log = Log(
            arrivals: [Arrival("2026-12-10 19:10:12", 0, J, 2)],
            mounts: [new VolumeMount(T("2026-12-10 19:10:30"), @"\Device\HarddiskVolume23", "J:")],
            storage: [Storage("2026-12-10 20:26:50", StorageEventKind.DelayedWriteFailed, volume: @"\Device\HarddiskVolume23")]);

        Assert.Equal(1, Single(Analyze([Disk(0, J, "J:")], log), FindingCode.DataLost).Count);
    }

    [Fact]
    public void FileSystemDamage_NamesOnlyTheLettersTheDiskHasNow()
    {
        var log = Log(storage:
        [
            Storage("2026-12-05 00:36:00", StorageEventKind.FileSystemDamaged, serial: F, volume: "D:"),
            Storage("2026-12-10 20:26:55", StorageEventKind.FileSystemDamaged, serial: F, volume: "F:"),
        ]);

        var finding = Single(Analyze([Disk(1, F, "F:")], log), FindingCode.FileSystemDamaged);

        Assert.Equal("F:", finding.Detail);
        Assert.Equal(2, finding.Count);
    }

    [Fact]
    public void PowerCycles_BeyondBootsAndWakes_MeanTheDiskLostPower()
    {
        // CrystalDiskInfo's record of J:: +17 between 8 and 10 December while the machine powered up 6 times at most.
        var history = Series(J, v => new DiskCounters { PowerCycles = v },
            ("2026-12-08 04:02:40", 702), ("2026-12-08 13:59:41", 703), ("2026-12-08 20:25:35", 704),
            ("2026-12-10 20:39:19", 721), ("2026-12-10 23:37:48", 723), ("2026-12-11 14:34:18", 724));

        var finding = Single(Analyze([Disk(0, J, "J:")], Log(power: PowerUps), history), FindingCode.PowerCycledAlone);

        Assert.Equal(Severity.Critical, finding.Severity);
        Assert.Equal(13, finding.Count);
        Assert.Equal(22, finding.After);
        Assert.Equal(9, finding.Expected);
        Assert.Equal(T("2026-12-08 04:02:40"), finding.Since);
        Assert.Equal(T("2026-12-11 14:34:18"), finding.Until);
    }

    [Fact]
    public void PowerCycles_ThatFollowTheMachine_AreFine()
    {
        // The Toshiba over the same days: +3 for 6 power-ups (three of them restarts).
        var history = Series(Toshiba, v => new DiskCounters { PowerCycles = v },
            ("2026-12-08 04:02:40", 6033), ("2026-12-08 13:59:41", 6034), ("2026-12-08 20:25:35", 6035),
            ("2026-12-10 20:39:19", 6038), ("2026-12-11 14:34:18", 6039));

        Assert.DoesNotContain(Analyze([Disk(2, Toshiba, "H:")], Log(power: PowerUps), history).Disks[0].Findings,
            f => f.Code is FindingCode.PowerCycledAlone or FindingCode.PowerCycledAtRestart);
    }

    [Fact]
    public void PowerCycles_ARestartKeepingPower_RaisesNothing()
    {
        // D: on 12 December: restart at 00:23, shut down at 00:25, switched on at 09:17. Two starts of Windows, one power cycle.
        var history = Series(Seagate2Tb, v => new DiskCounters { PowerCycles = v }, ("2026-12-12 00:13:00", 50), ("2026-12-12 13:11:00", 51));
        var power = new[] { Restart("2026-12-12 00:24:19"), Boot("2026-12-12 09:17:16") };

        var report = AnalyzeAt(T("2026-12-12 14:00:00"), [Disk(4, Seagate2Tb, "D:")], Log(power: power), history);
        var step = Assert.Single(report.Disks[0].PowerCycleSteps);

        Assert.Equal((2, 1, 0L, 0L), (step.MachineStarts, step.Restarts, step.Unexplained, step.AtRestart));
        Assert.DoesNotContain(report.Disks[0].Findings, f => f.Code is FindingCode.PowerCycledAlone or FindingCode.PowerCycledAtRestart);
    }

    [Fact]
    public void PowerCycles_OnlyARestartExplains_AreReportedApart()
    {
        // The same morning, had the counter risen by two: one boot explains one, the restart is the only explanation left.
        var history = Series(Seagate2Tb, v => new DiskCounters { PowerCycles = v }, ("2026-12-12 00:13:00", 50), ("2026-12-12 13:11:00", 52));
        var power = new[] { Restart("2026-12-12 00:24:19"), Boot("2026-12-12 09:17:16") };

        var report = AnalyzeAt(T("2026-12-12 14:00:00"), [Disk(4, Seagate2Tb, "D:")], Log(power: power), history);
        var finding = Single(report, FindingCode.PowerCycledAtRestart);

        Assert.Equal((Severity.Info, 1L, 1L), (finding.Severity, finding.Count, finding.Expected));
        Assert.Equal([T("2026-12-12 13:11:00")], finding.Times);
        Assert.False(DiskHealthAnalyzer.EveryRestartCutsPower(finding));
        Assert.DoesNotContain(report.Disks[0].Findings, f => f.Code == FindingCode.PowerCycledAlone);
    }

    [Fact]
    public void PowerCycles_ALossAlone_CarriesTheDisksEventsInItsInterval()
    {
        // J: from 11 to 12 December: +3 for a restart and a boot. At 00:23:42, while Windows shut down for the restart, J: answered
        // "not ready" 14 times in one second (spinning up again) and NTFS could not flush its log: the loss the counter shows.
        var history = Series(J, v => new DiskCounters { PowerCycles = v },
            ("2026-12-11 18:38:34", 724), ("2026-12-11 19:11:59", 724), ("2026-12-12 19:59:05", 727));
        var power = new[] { Restart("2026-12-12 00:24:19"), Boot("2026-12-12 09:17:16") };
        var storage = new List<StorageEvent> { Storage("2026-12-11 22:44:29", StorageEventKind.Retried, disk: 0) };
        storage.AddRange(Enumerable.Repeat(Storage("2026-12-12 00:23:42", StorageEventKind.NotReady, disk: 0), 14));
        storage.Add(Storage("2026-12-12 00:23:42", StorageEventKind.FileSystemDamaged, volume: "J:", provider: "Microsoft-Windows-Ntfs"));
        storage.Add(Storage("2026-12-12 00:23:43", StorageEventKind.Retried, disk: 0));

        var arrivals = new[] { Arrival("2026-12-11 08:52:19", 0, J, 2), Arrival("2026-12-12 00:24:21", 0, J, 2), Arrival("2026-12-12 09:17:17", 0, J, 2) };

        var report = AnalyzeAt(T("2026-12-12 20:00:00"), [Disk(0, J, "J:")], Log(power: power, arrivals: arrivals, storage: [.. storage]), history);
        var steps = report.Disks[0].PowerCycleSteps;

        Assert.Empty(steps[0].Events);
        Assert.Equal(1, steps[1].Unexplained);
        Assert.Equal(
            [
                (T("2026-12-11 22:44:29"), StorageEventKind.Retried, 1),
                (T("2026-12-12 00:23:42"), StorageEventKind.NotReady, 14),
                (T("2026-12-12 00:23:42"), StorageEventKind.FileSystemDamaged, 1),
                (T("2026-12-12 00:23:43"), StorageEventKind.Retried, 1),
            ],
            steps[1].Events.Select(b => (b.Time, b.Kind, b.Count)));
        Assert.Equal(0, steps[1].EventsLeftOut);
    }

    [Fact]
    public void PowerCycleEvents_MakeBurstsTwoMinutesApart_AndKeepTwelve()
    {
        var history = Series(J, v => new DiskCounters { PowerCycles = v }, ("2026-12-10 01:00:00", 700), ("2026-12-10 23:00:00", 702));
        // One an hour from 08:00 to 22:00, and two more within two minutes of each other after the first.
        var storage = Enumerable.Range(8, 15).Select(h => Storage($"2026-12-10 {h:00}:00:00", StorageEventKind.NotReady, disk: 0))
            .Append(Storage("2026-12-10 08:01:30", StorageEventKind.NotReady, disk: 0))
            .Append(Storage("2026-12-10 08:03:20", StorageEventKind.NotReady, disk: 0))
            .ToArray();

        var log = Log(arrivals: [Arrival("2026-12-10 00:30:00", 0, J, 2)], storage: storage);

        var step = Assert.Single(Analyze([Disk(0, J, "J:")], log, history).Disks[0].PowerCycleSteps);

        Assert.Equal(DiskHealthAnalyzer.MaxBursts, step.Events.Count);
        Assert.Equal(3, step.EventsLeftOut);
        Assert.Equal((3, T("2026-12-10 08:03:20")), (step.Events[0].Count, step.Events[0].Until));
    }

    [Fact]
    public void PowerCycles_AtEveryRestart_AreHowTheMachineWorks()
    {
        var history = Series(J, v => new DiskCounters { PowerCycles = v },
            ("2026-12-01 10:00:00", 700), ("2026-12-02 10:00:00", 701), ("2026-12-03 10:00:00", 702), ("2026-12-04 10:00:00", 703));
        var power = new[] { Restart("2026-12-01 12:00:00"), Restart("2026-12-02 12:00:00"), Boot("2026-12-03 12:00:00") };

        var finding = Single(Analyze([Disk(0, J, "J:")], Log(power: power), history), FindingCode.PowerCycledAtRestart);

        Assert.Equal((Severity.Info, 2L, 2L), (finding.Severity, finding.Count, finding.Expected));
        Assert.True(DiskHealthAnalyzer.EveryRestartCutsPower(finding));
    }

    [Fact]
    public void PowerCycles_AtRestart_LeaveOutIntervalsWithALossAlone()
    {
        // J: loses power on its own: a rise beyond every start says nothing about the restart in the same interval.
        var history = Series(J, v => new DiskCounters { PowerCycles = v },
            ("2026-12-01 10:00:00", 700), ("2026-12-02 10:00:00", 705), ("2026-12-03 10:00:00", 706), ("2026-12-04 10:00:00", 707));
        var power = new[] { Restart("2026-12-01 12:00:00"), Restart("2026-12-02 12:00:00"), Boot("2026-12-03 12:00:00") };

        var report = Analyze([Disk(0, J, "J:")], Log(power: power), history);
        var finding = Single(report, FindingCode.PowerCycledAtRestart);

        Assert.Equal(4, Single(report, FindingCode.PowerCycledAlone).Count);
        Assert.Equal((Severity.Info, 1L, 1L), (finding.Severity, finding.Count, finding.Expected));
        Assert.Equal([false, true, true], report.Disks[0].PowerCycleSteps.Select(s => s.TellsRestarts));
    }

    [Fact]
    public void PowerCycles_AtSomeRestartsOnly_ShouldBeLookedAt()
    {
        // Two restarts kept the disk powered, so the rises that only the two other restarts explain are suspect.
        var history = Series(J, v => new DiskCounters { PowerCycles = v },
            ("2026-12-01 10:00:00", 700), ("2026-12-02 10:00:00", 700), ("2026-12-03 10:00:00", 702), ("2026-12-04 10:00:00", 703));
        var power = new[]
        {
            Restart("2026-12-01 12:00:00"), Restart("2026-12-01 13:00:00"),
            Boot("2026-12-02 12:00:00"), Restart("2026-12-02 13:00:00"),
            Restart("2026-12-03 12:00:00"),
        };

        var report = Analyze([Disk(0, J, "J:")], Log(power: power), history);
        var finding = Single(report, FindingCode.PowerCycledAtRestart);

        Assert.Equal((Severity.Warning, 2L, 4L), (finding.Severity, finding.Count, finding.Expected));
        Assert.Equal([0L, 1, 1], report.Disks[0].PowerCycleSteps.Select(s => s.AtRestart));
        Assert.False(DiskHealthAnalyzer.EveryRestartCutsPower(finding));
        Assert.Equal(HealthLevel.Warning, report.Disks[0].Level);
    }

    [Fact]
    public void PowerCycles_RestartsEarlier_DoNotHideALaterLoss()
    {
        var history = Series(J, v => new DiskCounters { PowerCycles = v }, ("2026-12-10 01:00:00", 700), ("2026-12-10 03:00:00", 700), ("2026-12-10 23:00:00", 703));
        var restarts = new[] { Boot("2026-12-10 02:00:00"), Boot("2026-12-10 02:10:00"), Boot("2026-12-10 02:20:00") };

        var finding = Single(Analyze([Disk(0, J, "J:")], Log(power: restarts), history), FindingCode.PowerCycledAlone);

        Assert.Equal(Severity.Warning, finding.Severity);
        Assert.Equal(3, finding.Count);
    }

    [Fact]
    public void PowerCycles_BeforeTheLogStarts_CannotBeJudged()
    {
        var history = Series(J, v => new DiskCounters { PowerCycles = v }, ("2026-11-01 10:00:00", 600), ("2026-11-12 10:00:00", 650));

        Assert.DoesNotContain(Analyze([Disk(0, J, "J:")], Log(), history).Disks[0].Findings, f => f.Code == FindingCode.PowerCycledAlone);
    }

    [Fact]
    public void PowerCycles_FromBeforeThePeriod_AreNotJudged()
    {
        // The boots between 9 and 11 November are not read: the period starts at 11 November 17:00.
        var history = Series(J, v => new DiskCounters { PowerCycles = v }, ("2026-11-09 10:00:00", 600), ("2026-11-12 10:00:00", 606));

        Assert.DoesNotContain(Analyze([Disk(0, J, "J:")], Log(), history).Disks[0].Findings, f => f.Code == FindingCode.PowerCycledAlone);
    }

    [Fact]
    public void PowerCycleSteps_ShowEveryIntervalInThePeriod_AndWhichAreJudged()
    {
        // The first interval starts before the period: shown on the chart, not judged.
        var history = Series(J, v => new DiskCounters { PowerCycles = v },
            ("2026-10-20 10:00:00", 640), ("2026-11-01 10:00:00", 650), ("2026-12-08 04:02:40", 702), ("2026-12-08 13:59:41", 703),
            ("2026-12-10 20:39:19", 721));

        var report = Analyze([Disk(0, J, "J:")], Log(power: PowerUps), history);
        var steps = report.Disks[0].PowerCycleSteps;

        Assert.Equal([T("2026-11-01 10:00:00"), T("2026-12-08 04:02:40"), T("2026-12-08 13:59:41")], steps.Select(s => s.From));
        Assert.Equal([false, true, true], steps.Select(s => s.Judged));
        Assert.Equal([0L, 0, 11], steps.Select(s => s.Unexplained));
        Assert.Equal([1, 1, 7], steps.Select(s => s.MachineStarts));
        Assert.Equal([0, 0, 3], steps.Select(s => s.Restarts));
        Assert.Equal([0L, 0, 0], steps.Select(s => s.AtRestart)); // The disk lost power on its own in the third: its restarts show nothing.
        Assert.Equal(steps.Sum(s => s.Unexplained), Single(report, FindingCode.PowerCycledAlone).Count);
        Assert.Equal(PowerUps.Length, report.PowerEvents.Count);
        Assert.Equal(5, report.Disks[0].History.Count);
    }

    [Fact]
    public void DailyEvents_CountErrorsAndDisconnections_PerDay()
    {
        var log = Log(
            arrivals: [Arrival("2026-12-10 19:10:12", 0, J, 2), Arrival("2026-12-10 19:10:42", 0, J, 0), Arrival("2026-12-10 19:10:44", 0, J, 2)],
            storage:
            [
                Storage("2026-12-10 19:10:41", StorageEventKind.NotReady, disk: 0),
                Storage("2026-12-10 19:10:41", StorageEventKind.NotReady, disk: 0),
                Storage("2026-12-10 22:02:43", StorageEventKind.Retried, disk: 0),
                Storage("2026-12-11 01:00:00", StorageEventKind.Retried, disk: 0),
                Storage("2026-12-10 19:06:41", StorageEventKind.ControllerReset, provider: "LSI_SAS3i", device: @"\Device\RaidPort2"),
            ]);

        var report = Analyze([Disk(0, J, "J:")], log);

        var tenth = new DateOnly(2026, 12, 10);
        Assert.Equal(
            [
                new DailyEventCount(tenth, StorageEventKind.NotReady, 2), new DailyEventCount(tenth, StorageEventKind.Retried, 1),
                new DailyEventCount(tenth, StorageEventKind.SurpriseRemoval, 1), new DailyEventCount(new DateOnly(2026, 12, 11), StorageEventKind.Retried, 1),
            ],
            report.Disks[0].DailyEvents);
        Assert.Equal([new DailyEventCount(tenth, StorageEventKind.ControllerReset, 1)], report.MachineDailyEvents);
    }

    [Fact]
    public void LiveReading_IsComparedWithTheHistory()
    {
        var history = Series(Seagate2Tb, v => new DiskCounters { PowerCycles = v }, ("2026-12-10 20:39:18", 49));
        var disk = Disk(4, Seagate2Tb, "D:", counters: new DiskCounters { PowerCycles = 55 });

        Assert.Equal(6, Single(Analyze([disk], Log(), history), FindingCode.PowerCycledAlone).Count);
    }

    [Fact]
    public void Sectors_RisingInThePeriod_AreCritical()
    {
        // The Toshiba's reallocated sectors: 0 in March 2024, 12 in April 2026, 17 on 7 December.
        var history = Series(Toshiba, v => new DiskCounters { Reallocated = v },
            ("2024-03-08 10:00:00", 0), ("2026-04-21 21:55:03", 12), ("2026-12-07 18:13:09", 17), ("2026-12-11 14:34:18", 17));

        var finding = Single(Analyze([Disk(2, Toshiba, "H: I:")], Log(), history), FindingCode.SectorsGrowing);

        Assert.Equal(Severity.Critical, finding.Severity);
        Assert.Equal(nameof(SectorKind.Reallocated), finding.Detail);
        Assert.Equal(12, finding.Before);
        Assert.Equal(17, finding.After);
        Assert.Equal(T("2026-04-21 21:55:03"), finding.Since);
        Assert.Equal(T("2026-12-07 18:13:09"), finding.Until);
    }

    [Fact]
    public void Sectors_ThatRoseLongAgo_AreAWarning()
    {
        var history = Series(Toshiba, v => new DiskCounters { Reallocated = v }, ("2024-03-08 10:00:00", 0), ("2026-04-21 21:55:03", 12), ("2026-12-11 14:34:18", 12));

        var finding = Single(Analyze([Disk(2, Toshiba, "H:")], Log(), history), FindingCode.SectorsGrowing);

        Assert.Equal(Severity.Warning, finding.Severity);
        Assert.Equal(0, finding.Before);
        Assert.Equal(T("2026-04-21 21:55:03"), finding.Until);
    }

    [Fact]
    public void Sectors_AboveZeroButSteady_AreAWarning()
    {
        var disk = Disk(2, Toshiba, "H:", counters: new DiskCounters { Pending = 8 });

        var finding = Single(Analyze([disk], Log()), FindingCode.SectorsPresent);

        Assert.Equal(Severity.Warning, finding.Severity);
        Assert.Equal(nameof(SectorKind.Pending), finding.Detail);
        Assert.Equal(8, finding.After);
    }

    [Fact]
    public void CrcErrors_Rising_PointAtTheCable()
    {
        var history = Series(F, v => new DiskCounters { CrcErrors = v }, ("2026-12-01 10:00:00", 3), ("2026-12-10 10:00:00", 41));

        var finding = Single(Analyze([Disk(1, F, "F:")], Log(), history), FindingCode.CrcErrorsGrowing);

        Assert.Equal(Severity.Warning, finding.Severity);
        Assert.Equal(3, finding.Before);
        Assert.Equal(41, finding.After);
    }

    [Fact]
    public void HeadRetracts_BeyondTheMachinesPowerCuts_AreAWarning()
    {
        var history = Series(Seagate2Tb, v => new DiskCounters { PowerOffRetracts = v }, ("2026-12-01 10:00:00", 20), ("2026-12-10 10:00:00", 24));
        var cut = new[] { new PowerEvent(T("2026-12-05 00:44:00"), PowerEventKind.UnexpectedShutdown) };

        Assert.Equal(4, Single(Analyze([Disk(4, Seagate2Tb, "D:")], Log(), history), FindingCode.PowerLossGrowing).Count);
        Assert.Equal(3, Single(Analyze([Disk(4, Seagate2Tb, "D:")], Log(power: cut), history), FindingCode.PowerLossGrowing).Count);
    }

    [Fact]
    public void RisingC0_OnAnUltrastar_IsNoPowerLoss()
    {
        // Older versions kept C0 as power loss; on Ultrastar it follows the head load count, which rises all day.
        var history = Series("VR1HH7RK", v => new DiskCounters { PowerOffRetracts = v, PowerCycles = 58 },
            ("2026-12-01 10:00:00", 71_000), ("2026-12-10 10:00:00", 71_739));
        var disk = Disk(2, "VR1HH7RK", "G:") with { Model = "HGST HUS728T8TALE6L4" };

        var report = Analyze([disk], Log(), history);

        Assert.DoesNotContain(report.Disks[0].Findings, f => f.Code == FindingCode.PowerLossGrowing);
        Assert.Null(report.Disks[0].Latest?.Counters.PowerOffRetracts);
        Assert.All(report.Disks[0].History, s => Assert.Null(s.Counters.PowerOffRetracts));
    }

    [Fact]
    public void SmartFailurePrediction_AndFailingAttributes_AreCritical()
    {
        var data = new byte[512];
        data[2] = SmartId.Reallocated;
        data[5] = 30;
        var thresholds = new byte[512];
        thresholds[2] = SmartId.Reallocated;
        thresholds[3] = 36;
        var disk = Disk(4, Seagate2Tb, "D:") with { PredictsFailure = true, Smart = SmartTable.Parse(data, thresholds) };

        var report = Analyze([disk], Log());

        Assert.Equal(Severity.Critical, Single(report, FindingCode.PredictsFailure).Severity);
        Assert.Equal("05", Single(report, FindingCode.AttributeFailing).Detail);
        Assert.Equal(HealthLevel.Critical, report.Disks[0].Level);
    }

    [Fact]
    public void Nvme_MediaErrors_AreAWarning_CriticalBits_AreCritical()
    {
        var healthy = NvmeHealth.Parse(DeviceFixtures.AdataHealthLog)!;
        var disk = Disk(6, "ADATA", "C:", StorageBus.Nvme, DiskKind.Nvme, healthy.ToCounters()) with { Nvme = healthy };
        var failing = disk with { Nvme = healthy with { CriticalWarning = 0x04, PercentageUsed = 95 } };

        var media = Single(Analyze([disk], Log()), FindingCode.NvmeMediaErrors);
        var report = Analyze([failing], Log());

        Assert.Equal(Severity.Warning, media.Severity);
        Assert.Equal(292, media.After);
        Assert.Equal(HealthLevel.Warning, Analyze([disk], Log()).Disks[0].Level);
        Assert.Equal(4, Single(report, FindingCode.NvmeCriticalWarning).Count);
        Assert.Equal(Severity.Warning, Single(report, FindingCode.NvmeWearing).Severity);
    }

    [Theory]
    [InlineData(DiskKind.HardDisk, 54, null)]
    [InlineData(DiskKind.HardDisk, 56, Severity.Warning)]
    [InlineData(DiskKind.HardDisk, 61, Severity.Critical)]
    [InlineData(DiskKind.Ssd, 61, null)]
    [InlineData(DiskKind.Nvme, 72, Severity.Warning)]
    public void Temperature_DependsOnTheKindOfDisk(DiskKind kind, int celsius, Severity? expected)
    {
        var disk = Disk(4, Seagate2Tb, "D:", kind: kind, counters: new DiskCounters { TemperatureC = celsius });

        var finding = Analyze([disk], Log()).Disks[0].Findings.SingleOrDefault(f => f.Code == FindingCode.HighTemperature);

        Assert.Equal(expected, finding?.Severity);
    }

    [Fact]
    public void DiskBehindASasCard_SaysWhereItsNumbersComeFrom_WithoutRaisingItsLevel()
    {
        var disk = Disk(0, J, "J:", StorageBus.Sas) with { SmartMissing = SmartMissingReason.NeedsElevation };
        var history = Series(J, v => new DiskCounters { PowerCycles = v }, ("2026-12-11 14:34:18", 724));

        var health = Analyze([disk], Log(), history).Disks[0];

        Assert.Equal(HealthLevel.Good, health.Level);
        Assert.Contains(health.Findings, f => f.Code == FindingCode.SmartNeedsElevation);
        Assert.Equal(T("2026-12-11 14:34:18"), health.Findings.Single(f => f.Code == FindingCode.UsingCrystalDiskInfo).Until);
        Assert.Equal(724, health.Latest?.Counters.PowerCycles);
    }

    [Fact]
    public void MachineFindings_CoverResets_PowerCuts_UnknownDisks_AndGaps()
    {
        var log = Log(
            start: T("2026-11-20 00:00:00"),
            power: [new PowerEvent(T("2026-12-04 23:00:00"), PowerEventKind.UnexpectedShutdown), new PowerEvent(T("2026-12-05 00:44:00"), PowerEventKind.UnexpectedShutdown)],
            storage:
            [
                Storage("2026-12-10 19:06:41", StorageEventKind.ControllerReset, provider: "LSI_SAS3i", device: @"\Device\RaidPort2"),
                Storage("2026-12-10 19:07:00", StorageEventKind.ControllerReset, provider: "LSI_SAS3i", device: @"\Device\RaidPort2"),
                Storage("2026-12-05 00:36:00", StorageEventKind.ControllerReset, provider: "storahci", device: @"\Device\RaidPort0"),
                Storage("2026-12-01 10:00:00", StorageEventKind.Retried, disk: 9),
            ]);

        var machine = Analyze([Disk(0, J, "J:")], log, history: []).MachineFindings;

        var resets = machine.Where(f => f.Code == FindingCode.ControllerResets).ToList();
        Assert.Equal(["LSI_SAS3i \\Device\\RaidPort2", "storahci \\Device\\RaidPort0"], resets.Select(f => f.Detail));
        Assert.Equal(2, resets[0].Count);
        Assert.Equal(Severity.Warning, machine.Single(f => f.Code == FindingCode.UnexpectedShutdowns).Severity);
        Assert.Equal("9", machine.Single(f => f.Code == FindingCode.UnknownDiskErrors).Detail);
        Assert.Equal(T("2026-11-20 00:00:00"), machine.Single(f => f.Code == FindingCode.ShortLog).Since);
        Assert.Contains(machine, f => f.Code == FindingCode.NoHistory);
    }

    [Fact]
    public void QuietDisk_IsGood()
    {
        var disk = Disk(4, Seagate2Tb, "D:", counters: new DiskCounters { PowerCycles = 50, Reallocated = 0, TemperatureC = 38 });

        var health = Analyze([disk], Log(power: PowerUps, arrivals: [Arrival("2026-12-11 08:52:19", 4, Seagate2Tb, 2)])).Disks[0];

        Assert.Equal(HealthLevel.Good, health.Level);
        Assert.Empty(health.Findings);
    }

    private static DiskHealthReport Analyze(IReadOnlyList<DiskReading> disks, DiskLog log, IReadOnlyList<DiskSnapshot>? history = null) =>
        AnalyzeAt(Now, disks, log, history);

    private static DiskHealthReport AnalyzeAt(DateTimeOffset now, IReadOnlyList<DiskReading> disks, DiskLog log, IReadOnlyList<DiskSnapshot>? history = null) =>
        DiskHealthAnalyzer.Analyze(now, now.AddDays(-30), disks, log, history ?? [new DiskSnapshot(T("2026-01-01 00:00:00"), "OTHER", "dono", new DiskCounters())], elevated: false);

    private static DiskFinding Single(DiskHealthReport report, FindingCode code, string? serial = null) =>
        Assert.Single((serial is null ? report.Disks : report.Disks.Where(d => d.Disk.Serial == serial)).SelectMany(d => d.Findings), f => f.Code == code);

    private static DiskReading Disk(
        int number,
        string serial,
        string letters = "",
        StorageBus bus = StorageBus.Sata,
        DiskKind kind = DiskKind.HardDisk,
        DiskCounters? counters = null) =>
        new(number, "Model", serial, "FW", bus, kind, false, 1_000_000_000_000,
            [.. letters.Split(' ', StringSplitOptions.RemoveEmptyEntries).Select(l => new VolumeReading(l, "", "NTFS", 1, 1))],
            null, SmartSource.None, SmartMissingReason.None, null, null, counters);

    private static DiskLog Log(
        DateTimeOffset? start = null,
        PowerEvent[]? power = null,
        DiskArrival[]? arrivals = null,
        StorageEvent[]? storage = null,
        VolumeMount[]? mounts = null) =>
        new(start ?? LogStart, power ?? [], arrivals ?? [], storage ?? [], mounts ?? []);

    /// <summary>A CrystalDiskInfo record of one counter, the way its CSV files give it.</summary>
    private static List<DiskSnapshot> Series(string serial, Func<long, DiskCounters> counters, params (string Time, long Value)[] points) =>
        [.. points.Select(p => new DiskSnapshot(T(p.Time), serial, DiskSnapshot.CrystalDiskInfoSource, counters(p.Value)))];

    private static DiskArrival Arrival(string time, int number, string serial, int partitions) =>
        new(T(time), number, serial, "Model", StorageBus.Sas, partitions);

    private static StorageEvent Storage(
        string time,
        StorageEventKind kind,
        int? disk = null,
        string? serial = null,
        string? volume = null,
        string provider = "disk",
        string? device = null) =>
        new(T(time), kind, provider, disk, serial, volume, device);

    private static PowerEvent Boot(string time) => new(T(time), PowerEventKind.Boot);

    private static PowerEvent Resume(string time) => new(T(time), PowerEventKind.Resume);

    private static PowerEvent Restart(string time) => new(T(time), PowerEventKind.Restart);

    private static DateTimeOffset T(string time) =>
        DateTimeOffset.ParseExact(time + " +07:00", "yyyy-MM-dd HH:mm:ss zzz", CultureInfo.InvariantCulture);
}

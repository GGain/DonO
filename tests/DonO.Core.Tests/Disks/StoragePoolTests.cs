// SPDX-License-Identifier: GPL-3.0-or-later

using DonO.Core.Disks;
using DonO.Native;

namespace DonO.Core.Tests.Disks;

/// <summary>
/// Storage Spaces (docs/disks/DISK-HEALTH.md §10). The pool is built like one of two 8 TB and two 18 TB hard disks in a
/// two-way mirror with thin provisioning, from Get-StoragePool, Get-VirtualDisk and Get-PhysicalDisk; serials are made up.
/// </summary>
public class StoragePoolTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 15, 9, 0, 0, TimeSpan.FromHours(7));

    private const int Space = 6;
    private const long Tb8 = 8_001_563_222_016;
    private const long Tb18 = 18_000_207_937_536;

    [Fact]
    public void AHealthyMirror_LeavesTheVirtualDiskGood()
    {
        var report = Analyze(Pool());

        var pool = Assert.Single(report.Pools);
        Assert.Equal(HealthLevel.Good, pool.Level);
        Assert.Equal(HealthLevel.Good, VirtualDisk(report).Level);
        Assert.DoesNotContain(VirtualDisk(report).Findings, f => f.Severity != Severity.Info);
        Assert.DoesNotContain(VirtualDisk(report).Findings, f => f.Code == FindingCode.PoolUnread);
    }

    [Fact]
    public void ADiskOfThePoolInDanger_PutsItsVirtualDiskInDanger()
    {
        // The disk itself predicts its failure: DonO's own check of it, not Windows', finds it.
        var report = Analyze(Pool(), Member(3) with { PredictsFailure = true });

        var finding = Assert.Single(VirtualDisk(report).Findings, f => f.Code == FindingCode.PoolMemberFailing);
        Assert.Equal((Severity.Critical, 3, (string?)null), (finding.Severity, finding.Disk, finding.Detail));
        Assert.Equal(HealthLevel.Critical, VirtualDisk(report).Level);
        Assert.Equal(HealthLevel.Critical, Assert.Single(report.Pools).Level);
    }

    [Fact]
    public void ADiskWindowsSaysIsFailing_PutsItsVirtualDiskInDanger()
    {
        var pool = Pool() with { Members = [.. Pool().Members.Select(m => m.Number == 2 ? m with { Health = PoolHealth.Warning, Status = [PoolStatus.PredictiveFailure] } : m)] };

        var finding = Assert.Single(VirtualDisk(Analyze(pool)).Findings, f => f.Code == FindingCode.PoolMemberFailing);

        Assert.Equal((Severity.Critical, 2, "Warning, PredictiveFailure"), (finding.Severity, finding.Disk, finding.Detail));
    }

    [Fact]
    public void ALostDisk_LeavesTheMirrorWithoutItsCopy()
    {
        var pool = Pool() with
        {
            Health = PoolHealth.Warning,
            Status = [PoolStatus.Degraded],
            Members = [.. Pool().Members.Select(m => m.Number == 4 ? m with { Number = null, Status = [PoolStatus.LostCommunication] } : m)],
            Spaces = [Pool().Spaces[0] with { Health = PoolHealth.Warning, Status = [PoolStatus.Degraded] }],
        };

        var report = Analyze([pool], Machine().Where(d => d.Number != 4));

        var disk = VirtualDisk(report);
        Assert.Equal(HealthLevel.Critical, disk.Level);
        Assert.Equal(1, Assert.Single(disk.Findings, f => f.Code == FindingCode.PoolMemberMissing).Count);
        Assert.Equal("Storage space", Assert.Single(disk.Findings, f => f.Code == FindingCode.SpaceDegraded).Detail);
        Assert.Equal(Severity.Warning, Assert.Single(disk.Findings, f => f.Code == FindingCode.PoolUnhealthy).Severity);

        // With a disk gone, "no room to repair" would only repeat it.
        Assert.DoesNotContain(disk.Findings, f => f.Code is FindingCode.PoolNoRepairRoom or FindingCode.PoolTooFewDisks);
    }

    [Fact]
    public void ARepairUnderWay_IsAWarning()
    {
        var pool = Pool() with { Spaces = [Pool().Spaces[0] with { Health = PoolHealth.Warning, Status = [PoolStatus.InService] }] };

        var disk = VirtualDisk(Analyze(pool));

        Assert.Equal(Severity.Warning, Assert.Single(disk.Findings, f => f.Code == FindingCode.SpaceRepairing).Severity);
        Assert.DoesNotContain(disk.Findings, f => f.Code == FindingCode.SpaceDegraded);
        Assert.Equal(HealthLevel.Warning, disk.Level);
    }

    [Fact]
    public void ADetachedVirtualDisk_IsInDanger_EvenWithoutADiskToShowIt()
    {
        var pool = Pool() with
        {
            Spaces = [Pool().Spaces[0] with { DiskNumbers = [], Health = PoolHealth.Unknown, Status = [PoolStatus.Detached], DetachedReason = SpaceDetachedReason.Incomplete }],
        };

        var report = Analyze([pool], Machine().Where(d => d.Number != Space));

        var found = Assert.Single(report.Pools);
        Assert.Equal(HealthLevel.Critical, found.Level);
        Assert.Contains(found.Findings, f => f.Code == FindingCode.SpaceFailed);
    }

    [Fact]
    public void AVirtualDiskTakenOffline_IsToReview_NotADanger()
    {
        // Detached "By Policy": an administrator took it offline, or it is set to attach by hand.
        var pool = Pool() with
        {
            Spaces = [Pool().Spaces[0] with { DiskNumbers = [], Health = PoolHealth.Unknown, Status = [PoolStatus.Detached], DetachedReason = SpaceDetachedReason.ByPolicy }],
        };

        var found = Assert.Single(Analyze([pool], Machine().Where(d => d.Number != Space)).Pools);

        Assert.Equal(HealthLevel.Warning, found.Level);
        Assert.Contains(found.Findings, f => f.Code == FindingCode.SpaceOffline && f.Detail == "Storage space");
        Assert.DoesNotContain(found.Findings, f => f.Code == FindingCode.SpaceFailed);
    }

    [Fact]
    public void APoolReadOnlyBecauseMostDisksFailed_IsInDanger()
    {
        // Windows sets a pool read-only by itself when it loses its quorum, and may then say only "Unknown".
        var pool = Pool() with { Health = PoolHealth.Unknown, Status = [PoolStatus.Ok], IsReadOnly = true, ReadOnlyReason = PoolReadOnlyReason.MajorityDisksUnhealthy };

        var found = Assert.Single(Analyze(pool).Pools);

        Assert.Equal(HealthLevel.Critical, found.Level);
        Assert.Contains(found.Findings, f => f.Code == FindingCode.PoolUnhealthy && f.Severity == Severity.Critical);
    }

    [Fact]
    public void AThinPool_PastWindowsThreshold_IsAWarning()
    {
        var full = Pool() with { SizeBytes = 50_000_000_000_000, AllocatedBytes = 40_000_000_000_000 };

        var finding = Assert.Single(Assert.Single(Analyze(full).Pools).Findings, f => f.Code == FindingCode.PoolFilling);
        Assert.Equal((80L, 70L), (finding.After, finding.Expected));

        Assert.DoesNotContain(Assert.Single(Analyze(full with { AlertPercent = 90 }).Pools).Findings, f => f.Code == FindingCode.PoolFilling);
        Assert.DoesNotContain(Assert.Single(Analyze(full with { Spaces = [full.Spaces[0] with { IsThin = false }] }).Pools).Findings,
            f => f.Code == FindingCode.PoolFilling);
    }

    [Fact]
    public void NoRoomOnTheOtherDisks_ForWhatTheFullestHolds_IsAWarning()
    {
        // Each 18 TB disk holds 17 TB; the others have 1 TB + 1 TB + 1 TB free.
        var pool = Pool() with
        {
            Members = [.. Pool().Members.Select(m => m with { AllocatedBytes = m.SizeBytes - 1_000_000_000_000 })],
        };

        var finding = Assert.Single(Assert.Single(Analyze(pool).Pools).Findings, f => f.Code == FindingCode.PoolNoRepairRoom);

        Assert.Equal(Severity.Warning, finding.Severity);
        Assert.Equal((Tb18 - 1_000_000_000_000, 3_000_000_000_000L), (finding.Before, finding.After));
        Assert.Contains(finding.Disk, new int?[] { 2, 3 });
    }

    [Fact]
    public void AStripeOnEveryDisk_CannotBeRepairedWithoutANewDisk()
    {
        // Two columns of two copies: four disks for every stripe, and only three left after one fails.
        var pool = Pool() with { Spaces = [Pool().Spaces[0] with { Columns = 2 }] };

        var finding = Assert.Single(Assert.Single(Analyze(pool).Pools).Findings, f => f.Code == FindingCode.PoolTooFewDisks);

        Assert.Equal((Severity.Info, 3L, 4L), (finding.Severity, finding.Count, finding.Expected));
        Assert.Equal(HealthLevel.Good, VirtualDisk(Analyze(pool)).Level);
        Assert.DoesNotContain(Assert.Single(Analyze(Pool()).Pools).Findings, f => f.Code == FindingCode.PoolTooFewDisks);
    }

    [Fact]
    public void AVirtualDiskOfStorageSpaces_WithoutItsPool_SaysItWasNotJudged()
    {
        Assert.Contains(VirtualDisk(Analyze(null, Machine())).Findings, f => f.Code == FindingCode.PoolUnread);
        Assert.Contains(VirtualDisk(Analyze([], Machine())).Findings, f => f.Code == FindingCode.PoolUnread);
    }

    [Fact]
    public void ChoosingTheVirtualDisk_ReadsTheDisksOfItsPool()
    {
        Assert.True(DiskSelection.TryParse(["G:"], out var g, out _));
        Assert.True(DiskSelection.TryParse(["C"], out var c, out _));
        IEnumerable<string> LettersOf(int n) => n switch { Space => ["G:"], 5 => ["C:"], _ => [] };

        Assert.Equal([1, 2, 3, 4], StoragePool.WithMembers(g, [Pool()], LettersOf).Numbers);
        Assert.Same(c, StoragePool.WithMembers(c, [Pool()], LettersOf));
        Assert.Same(g, StoragePool.WithMembers(g, null, LettersOf));
        Assert.Same(DiskSelection.None, StoragePool.WithMembers(DiskSelection.None, [Pool()], LettersOf));
    }

    [Fact]
    public void WindowsCodes_AreNamed()
    {
        var pool = StoragePool.From(new StoragePoolData("Storage pool", 1, [3], true, 3, 100, 50, [],
            [new PoolDiskData("", "Lost", "", 1, 5, [13], 10, 5), new PoolDiskData("2", "Spare", "S2", 3, 0, [2], 10, 0)],
            [new SpaceData("Storage space", "Mirror", 2, 1, 1, 1, 1, [3, 0xD003], 4, 40, 50, 20, [6])]));

        Assert.Equal((PoolHealth.Warning, StoragePool.DefaultAlertPercent), (pool.Health, pool.AlertPercent));
        Assert.Equal([PoolStatus.Degraded], pool.Status);
        var spare = Assert.Single(pool.Members, m => m.Number == 2);
        Assert.Equal((PoolDiskUsage.HotSpare, false, false), (spare.Usage, spare.HoldsData, spare.IsMissing));
        var lost = Assert.Single(pool.Members, m => m.Number is null);
        Assert.True(lost.IsMissing);
        Assert.Equal([PoolStatus.LostCommunication], lost.Status);
        var space = Assert.Single(pool.Spaces);
        Assert.True(space.IsThin);
        Assert.Equal([PoolStatus.Degraded, PoolStatus.Incomplete], space.Status);
        Assert.Equal(SpaceDetachedReason.Incomplete, space.DetachedReason);
        Assert.Equal(PoolReadOnlyReason.MajorityDisksUnhealthy, pool.ReadOnlyReason);
        Assert.Equal("0xD00F", StoragePoolAnalyzer.StatusName((PoolStatus)0xD00F));

        var alerted = StoragePool.From(new StoragePoolData("p", 0, [2], false, 99, 1, 0, [90, 80], [], []));
        Assert.Equal(80, alerted.AlertPercent);
        Assert.Equal(PoolReadOnlyReason.Unknown, alerted.ReadOnlyReason);
    }

    [Fact]
    public void StripeWidth_CountsEveryColumnOfEveryCopy()
    {
        var mirror = Pool().Spaces[0];

        Assert.Equal(2, StoragePoolAnalyzer.StripeWidth(mirror with { Columns = 1 }));
        Assert.Equal(6, StoragePoolAnalyzer.StripeWidth(mirror with { Columns = 2, Copies = 3 }));
        Assert.Equal(3, StoragePoolAnalyzer.StripeWidth(mirror with { Resiliency = "Parity", Copies = 1, Columns = 3 }));
        Assert.Equal(3, StoragePoolAnalyzer.StripeWidth(mirror with { Resiliency = "Parity", Copies = 1, Columns = 0, Redundancy = 1 }));
        Assert.Equal(7, StoragePoolAnalyzer.StripeWidth(mirror with { Resiliency = "Parity", Copies = 1, Columns = 0, Redundancy = 2 }));
    }

    /// <summary>The pool, as Windows reports it while healthy; 19,5 TB of 52 TB used, the thin virtual disk 26 TB.</summary>
    internal static StoragePool Pool() => new(
        "Storage pool",
        PoolHealth.Healthy,
        [PoolStatus.Ok],
        false,
        PoolReadOnlyReason.None,
        52_000_850_968_576,
        19_486_803_492_864,
        StoragePool.DefaultAlertPercent,
        [
            new(1, "HGST HUS728T8TALE6L4", "M1", PoolDiskUsage.AutoSelect, PoolHealth.Healthy, [PoolStatus.Ok], Tb8, 3_900_000_000_000),
            new(2, "WUH721818ALE6L4", "M2", PoolDiskUsage.AutoSelect, PoolHealth.Healthy, [PoolStatus.Ok], Tb18, 5_843_000_000_000),
            new(3, "WUH721818ALE6L4", "M3", PoolDiskUsage.AutoSelect, PoolHealth.Healthy, [PoolStatus.Ok], Tb18, 5_843_000_000_000),
            new(4, "HGST HUS728T8TALE6L4", "M4", PoolDiskUsage.AutoSelect, PoolHealth.Healthy, [PoolStatus.Ok], Tb8, 3_900_000_000_000),
        ],
        [new("Storage space", [Space], "Mirror", 2, 1, 1, true, PoolHealth.Healthy, [PoolStatus.Ok], SpaceDetachedReason.None, 26_003_611_058_176, 19_485_729_751_040, 9_742_864_875_520)]);

    /// <summary>The disks of the machine: a system disk, the four of the pool, and the virtual disk G:; some replaced, by number.</summary>
    private static IEnumerable<DiskReading> Machine(params DiskReading[] replaced) =>
        new[] { Disk(5, StorageBus.Nvme, "C:"), Member(1), Member(2), Member(3), Member(4), Disk(Space, StorageBus.Spaces, "G:") }
            .Select(d => replaced.FirstOrDefault(r => r.Number == d.Number) ?? d);

    private static DiskHealthReport Analyze(StoragePool pool, params DiskReading[] replaced) => Analyze([pool], Machine(replaced));

    private static DiskHealthReport Analyze(IReadOnlyList<StoragePool>? pools, IEnumerable<DiskReading> disks)
    {
        var log = new DiskLog(Now.AddDays(-60), [], [], [], []);
        return DiskHealthAnalyzer.Analyze(Now, Now.AddDays(-30), [.. disks], log,
            [new DiskSnapshot(Now.AddDays(-40), "OTHER", "dono", new DiskCounters())], elevated: true, pools);
    }

    private static DiskHealth VirtualDisk(DiskHealthReport report) => Assert.Single(report.Disks, h => h.Disk.Number == Space);

    private static DiskReading Member(int number) => Disk(number, StorageBus.Sata, "", $"M{number}");

    private static DiskReading Disk(int number, StorageBus bus, string letters, string? serial = null) =>
        new(number, bus == StorageBus.Spaces ? "Microsoft Storage Space Device" : "Model", serial ?? $"D{number}", "FW", bus,
            bus switch { StorageBus.Spaces => DiskKind.Virtual, StorageBus.Nvme => DiskKind.Nvme, _ => DiskKind.HardDisk },
            false, bus == StorageBus.Spaces ? 26_003_611_058_176 : Tb8,
            [.. letters.Split(' ', StringSplitOptions.RemoveEmptyEntries).Select(l => new VolumeReading(l, "", "NTFS", 1, 1))],
            null, SmartSource.None, SmartMissingReason.None, null, null, null);
}

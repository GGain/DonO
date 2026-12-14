// SPDX-License-Identifier: GPL-3.0-or-later

using System.Text.Json;
using DonO.Core.Disks;
using DonO.DupScan;
using DonO.Native;

namespace DonO.Workflows.Tests;

/// <summary>
/// A Storage Spaces pool in what people read (docs/disks/DISK-HEALTH.md §10): the HTML report, the console line, and the
/// health the duplicate scan gives the drive letter of its virtual disk. Two 8 TB and two 18 TB disks, two-way mirror, thin.
/// </summary>
public class StoragePoolReportTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 15, 9, 0, 0, TimeSpan.FromHours(7));

    [Fact]
    public void ThePool_ReachesThePage_WithItsDisksAndProtection()
    {
        using var json = JsonDocument.Parse(Data(DiskHtmlReport.Render(Analyze())));

        var pool = Assert.Single(json.RootElement.GetProperty("pools").EnumerateArray());
        Assert.Equal(("Storage pool", "Good"), (pool.GetProperty("name").GetString(), pool.GetProperty("level").GetString()));
        Assert.Equal([1, 2, 3, 4], pool.GetProperty("members").EnumerateArray().Select(m => m.GetProperty("number").GetInt32()));
        Assert.All(pool.GetProperty("members").EnumerateArray(), m => Assert.False(m.GetProperty("isMissing").GetBoolean()));
        var space = Assert.Single(pool.GetProperty("spaces").EnumerateArray());
        Assert.Equal("Mirror 2 bản sao, chịu được 1 ổ hỏng", space.GetProperty("protection").GetString());
        Assert.Equal([6], space.GetProperty("diskNumbers").EnumerateArray().Select(n => n.GetInt32()));
        Assert.True(space.GetProperty("isThin").GetBoolean());
        Assert.Equal(["Ok"], space.GetProperty("status").EnumerateArray().Select(s => s.GetString()));
    }

    [Fact]
    public void ADiskOfThePoolInDanger_PutsTheDriveLetterInDanger_ForTheDuplicateScan()
    {
        var report = Analyze(failing: 3);

        var g = DiskCheck.Drives(report)['G'];
        Assert.Equal(DriveCondition.Critical, g.Condition);
        Assert.Equal("Ổ số 6 · nhóm ổ Storage Spaces", g.Disk);
        Assert.Contains("Ổ trong nhóm nguy hiểm", g.Summary, StringComparison.Ordinal);

        using var json = JsonDocument.Parse(Data(DiskHtmlReport.Render(report)));
        var finding = Assert.Single(json.RootElement.GetProperty("pools")[0].GetProperty("findings").EnumerateArray());
        Assert.Equal(("PoolMemberFailing", 3), (finding.GetProperty("code").GetString(), finding.GetProperty("disk").GetInt32()));
        Assert.StartsWith("Ổ số 3 trong nhóm đang ở mức Nguy hiểm theo kiểm tra của Dọn Ổ.", finding.GetProperty("text").GetString(), StringComparison.Ordinal);
    }

    [Fact]
    public void TheConsoleLine_SaysWhatIsOnThePool_AndHowItIsKept()
    {
        var pool = Analyze().Pools[0];

        Assert.Equal(
            "Nhóm ổ \"Storage pool\" (Storage Spaces): G: 26 TB (Mirror 2 bản sao, chịu được 1 ổ hỏng, Thin). Gồm ổ số 1, 2, 3, 4; đã cấp 19,5 TB / 52 TB (37 %).",
            DiskText.Pool(pool, n => n == 6 ? "G:" : string.Empty));
    }

    [Fact]
    public void Protection_SaysWhatALostDiskCosts()
    {
        var space = new PoolSpace("s", [], "Simple", 1, 0, 2, false, PoolHealth.Healthy, [], SpaceDetachedReason.None, 1, 1, 1);

        Assert.Equal("Simple, không có bản sao: một ổ hỏng là mất dữ liệu của cả ổ ảo", DiskText.Protection(space));
        Assert.Equal("Parity, chịu được 1 ổ hỏng", DiskText.Protection(space with { Resiliency = "Parity", Redundancy = 1 }));
        Assert.Equal("Mirror 3 bản sao, chịu được 2 ổ hỏng", DiskText.Protection(space with { Resiliency = "Mirror", Copies = 3, Redundancy = 2 }));
    }

    private static DiskHealthReport Analyze(int? failing = null)
    {
        var pool = new StoragePool("Storage pool", PoolHealth.Healthy, [PoolStatus.Ok], false, PoolReadOnlyReason.None, 52_000_850_968_576, 19_486_803_492_864, 70,
            [
                Member(1, 8_001_563_222_016, 3_900_000_000_000),
                Member(2, 18_000_207_937_536, 5_843_000_000_000),
                Member(3, 18_000_207_937_536, 5_843_000_000_000),
                Member(4, 8_001_563_222_016, 3_900_000_000_000),
            ],
            [new PoolSpace("Storage space", [6], "Mirror", 2, 1, 1, true, PoolHealth.Healthy, [PoolStatus.Ok], SpaceDetachedReason.None, 26_003_611_058_176, 19_485_729_751_040, 9_742_864_875_520)]);
        DiskReading[] disks =
        [
            .. Enumerable.Range(1, 4).Select(n => Disk(n, StorageBus.Sata, DiskKind.HardDisk, null) with { PredictsFailure = n == failing ? true : null }),
            Disk(6, StorageBus.Spaces, DiskKind.Virtual, new VolumeReading("G:", "Data", "NTFS", 26_003_476_840_448, 6_000_000_000_000)),
        ];
        return DiskHealthAnalyzer.Analyze(Now, Now.AddDays(-30), disks, new DiskLog(Now.AddDays(-60), [], [], [], []),
            [new DiskSnapshot(Now.AddDays(-40), "OTHER", "dono", new DiskCounters())], elevated: true, [pool]);
    }

    private static PoolMember Member(int number, long size, long allocated) =>
        new(number, "HDD", $"M{number}", PoolDiskUsage.AutoSelect, PoolHealth.Healthy, [PoolStatus.Ok], size, allocated);

    private static DiskReading Disk(int number, StorageBus bus, DiskKind kind, VolumeReading? volume) =>
        new(number, bus == StorageBus.Spaces ? "Microsoft Storage Space Device" : "HDD", $"M{number}", "FW", bus, kind, false, 1,
            volume is null ? [] : [volume], null, SmartSource.None, SmartMissingReason.None, null, null, null);

    private static string Data(string html)
    {
        const string open = "<script type=\"application/json\" id=\"data\">";
        var start = html.IndexOf(open, StringComparison.Ordinal) + open.Length;
        return html[start..html.IndexOf("</script>", start, StringComparison.Ordinal)];
    }
}

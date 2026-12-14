// SPDX-License-Identifier: GPL-3.0-or-later

using DonO.Core.Disks;
using DonO.DupScan;
using DonO.Native;
using DonO.Workflows;
using Spectre.Console.Cli;

namespace DonO.Cli.Tests;

/// <summary><c>dono-cli dupes</c> puts two modules together: the disk check, then the duplicate scan it steers.</summary>
public sealed class DupesCommandTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "DonO.Tests", Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        if (Directory.Exists(_root))
        {
            Directory.Delete(_root, recursive: true);
        }
    }

    [Fact]
    public void DiskCheck_BecomesTheHealthOfEachDrive()
    {
        var disk = new DiskReading(2, "TOSHIBA DT01ACA100", "X1", "FW", StorageBus.Sas, DiskKind.HardDisk, false, 1_000_204_886_016,
            [new VolumeReading("H:", "", "NTFS", 1, 1), new VolumeReading("I:", "", "NTFS", 1, 1)],
            null, SmartSource.None, SmartMissingReason.NeedsElevation, null, null, new DiskCounters());
        var growing = new DiskFinding(FindingCode.SectorsGrowing, Severity.Critical);
        var health = new DiskHealth(disk, HealthLevel.Critical, [new DiskFinding(FindingCode.SmartNeedsElevation, Severity.Info), growing], null);

        var drive = DiskCheck.ToDriveHealth(health);

        Assert.Equal(DriveCondition.Critical, drive.Condition);
        Assert.Equal("Ổ số 2 · TOSHIBA DT01ACA100", drive.Disk);
        Assert.Equal(DiskText.Title(growing), drive.Summary);
        Assert.Null(DiskCheck.ToDriveHealth(health with { Level = HealthLevel.Good, Findings = [] }).Summary);
    }

    [Fact]
    public void Scan_WritesTheReport_AndDeletesNothing()
    {
        var (a, b) = TwoCopies();
        var output = Path.Combine(_root, "out");
        var reports = Path.Combine(_root, "BaoCao");

        Assert.Equal(0, Run("dupes", "scan", a, b, "--out", output, "--html", reports, "--no-disk-check", "--no-git", "--min-folder", "1KB"));

        // The report goes where --html says, with the time in its name; the index and the cache stay in --out.
        var html = Assert.Single(Directory.GetFiles(reports, "trung-lap_*.html"));
        Assert.Matches(@"^trung-lap_\d{4}-\d\d-\d\d_\d\d-\d\d-\d\d\.html$", Path.GetFileName(html));
        Assert.True(File.Exists(Path.ChangeExtension(html, ".csv")));
        Assert.Contains(Path.GetFileName(Path.ChangeExtension(html, ".csv")), File.ReadAllText(html), StringComparison.Ordinal);
        Assert.Empty(Directory.GetFiles(output, "*.html"));
        Assert.Equal(3, Directory.GetFiles(a).Length);
        Assert.Equal(3, Directory.GetFiles(b).Length);

        // The report is written again from the stored scan, to a file the user names.
        var named = Path.Combine(reports, "ket-qua.html");
        Assert.Equal(0, Run("dupes", "report", "--out", output, "--html", named, "--no-disk-check", "--no-git"));
        Assert.True(File.Exists(named));
        Assert.True(File.Exists(Path.Combine(reports, "ket-qua.csv")));
    }

    [Fact]
    public void Report_WithoutAScan_FailsWithError() =>
        Assert.Equal(1, Run("dupes", "report", "--out", Path.Combine(_root, "none"), "--html", _root, "--no-disk-check", "--no-git"));

    [Fact]
    public void Compare_TellsSameContent_FromAMissingFile()
    {
        var (a, b) = TwoCopies();
        Assert.Equal(0, Run("dupes", "compare", a, b, "--out", Path.Combine(_root, "out"), "--no-disk-check"));

        File.WriteAllBytes(Path.Combine(a, "only-here.bin"), [1, 2, 3]);
        Assert.Equal(3, Run("dupes", "compare", a, b, "--out", Path.Combine(_root, "out"), "--no-disk-check", "--save", Path.Combine(_root, "BaoCao")));

        var list = Assert.Single(Directory.GetFiles(Path.Combine(_root, "BaoCao"), "so-sanh_*.txt"));
        Assert.EndsWith("only-here.bin", Assert.Single(File.ReadAllLines(list)), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("--min-size", "abc")]
    [InlineData("--min-folder", "0")]
    public void BadSizes_AreRefused(string option, string value)
    {
        var (a, _) = TwoCopies();
        Assert.NotEqual(0, Run("dupes", "scan", a, option, value, "--no-disk-check"));
    }

    [Fact]
    public void ReadOn_NeedsNoGit() =>
        Assert.NotEqual(0, Run("dupes", "report", "--out", _root, "--read-on", "D", "--no-disk-check"));

    private (string A, string B) TwoCopies()
    {
        var a = Path.Combine(_root, "a");
        var b = Path.Combine(_root, "b");
        foreach (var folder in new[] { a, b })
        {
            Directory.CreateDirectory(folder);
            for (var seed = 1; seed <= 3; seed++)
            {
                var content = new byte[5000];
                new Random(seed).NextBytes(content);
                File.WriteAllBytes(Path.Combine(folder, $"{seed}.bin"), content);
            }
        }

        return (a, b);
    }

    private static int Run(params string[] args)
    {
        var app = new CommandApp();
        app.Configure(DonOCli.Configure);
        return app.Run(args, TestContext.Current.CancellationToken);
    }
}

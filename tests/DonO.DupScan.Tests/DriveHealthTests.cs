// SPDX-License-Identifier: GPL-3.0-or-later

using DonO.DupScan.Analysis;
using DonO.DupScan.Indexing;
using DonO.DupScan.Reporting;

namespace DonO.DupScan.Tests;

/// <summary>
/// What the disk check found steers the suggestions: keep the copy on the steadier disk, say when every copy is at risk,
/// and do not read a failing disk unless asked. The health comes from the caller; this module reads no device.
/// </summary>
public sealed class DriveHealthTests : IDisposable
{
    private readonly TempTree _tree = new();

    public void Dispose() => _tree.Dispose();

    private char Letter => char.ToUpperInvariant(_tree.Root[0]);

    [Fact]
    public void IdenticalFolders_KeepTheCopyOnTheSteadierDisk()
    {
        var index = TwoIdenticalFolders();

        // "b" is put on a made-up second drive with no free space: by free space alone, "a" would be kept.
        MoveToDrive(index, "b", 'Q');
        var unchecked_ = Assert.Single(Report(index).FolderGroups);
        Assert.Equal(_tree.PathOf("a"), unchecked_.Folders[unchecked_.Keep].Path);

        var group = Assert.Single(Report(index, (Letter, DriveCondition.Critical), ('Q', DriveCondition.Good)).FolderGroups);
        Assert.Equal(_tree.PathOf("b"), group.Folders[group.Keep].Path);
        Assert.Equal($"Ổ Q: có tình trạng tốt hơn ({Letter}: nguy hiểm).", group.Reason);
        Assert.Null(group.Caution);
    }

    [Fact]
    public void ADiskNotChecked_IsTrustedLessThanAGoodOne_AndMoreThanAFailingOne()
    {
        var index = TwoIdenticalFolders();
        MoveToDrive(index, "b", 'Q');

        var group = Assert.Single(Report(index, (Letter, DriveCondition.Warning)).FolderGroups);

        Assert.Equal(_tree.PathOf("b"), group.Folders[group.Keep].Path);
        Assert.Equal($"Ổ Q: có tình trạng tốt hơn ({Letter}: nên xem lại).", group.Reason);
    }

    [Fact]
    public void EveryCopyOnAFailingDisk_SaysToCopyOneOutFirst()
    {
        var group = Assert.Single(Report(TwoIdenticalFolders(), (Letter, DriveCondition.Critical)).FolderGroups);

        Assert.Equal($"Mọi bản đều nằm trên ổ đang có vấn đề ({Letter}: nguy hiểm): chép một bản sang ổ ổn định trước khi xoá bản nào.", group.Caution);

        var watched = Assert.Single(Report(TwoIdenticalFolders(), (Letter, DriveCondition.Warning)).FolderGroups);
        Assert.Equal($"Mọi bản đều nằm trên ổ cần theo dõi ({Letter}: nên xem lại): nên có một bản ở ổ ổn định trước khi xoá bản nào.", watched.Caution);
    }

    [Fact]
    public void FolderInsideAnother_OnADiskToWatch_SaysToCopyTheKeptSideFirst()
    {
        Write("a", 1, 2, 3, 4);
        Write("b", 1, 2, 3);

        var pair = Assert.Single(Report(_tree.ScanAsUserData("a", "b"), (Letter, DriveCondition.Warning)).FolderPairs);

        Assert.Equal("a", pair.Keep);
        Assert.Equal($"Bản nên giữ nằm trên ổ {Letter}: cần theo dõi (nên xem lại): nên có một bản ở ổ ổn định trước khi xoá bản kia.", pair.Caution);

        var critical = Assert.Single(Report(_tree.ScanAsUserData("a", "b"), (Letter, DriveCondition.Critical)).FolderPairs);
        Assert.Equal($"Bản nên giữ nằm trên ổ {Letter}: đang có vấn đề (nguy hiểm): chép nó sang ổ ổn định trước, rồi mới xoá bản kia.", critical.Caution);
    }

    [Fact]
    public void Volumes_CarryTheHealth_OnlyWhenTheCheckRan()
    {
        var index = TwoIdenticalFolders();

        var plain = Report(index);
        Assert.False(plain.DrivesChecked);
        Assert.Null(Assert.Single(plain.Volumes).Health);

        var checkedReport = Report(index, (Letter, DriveCondition.Critical));
        Assert.True(checkedReport.DrivesChecked);
        var health = Assert.Single(checkedReport.Volumes).Health;
        Assert.Equal(new ReportDriveHealth("critical", $"Ổ {Letter}", "Mất kết nối"), health);
    }

    [Fact]
    public void Summary_SuggestsTheCopyToRemove_AndKeepsTheReasons()
    {
        var model = Report(TwoIdenticalFolders(), (Letter, DriveCondition.Good));

        var suggestion = Assert.Single(DupScanner.Summarize(model, "bao-cao.html", "file-trung.csv").Suggestions);

        Assert.Equal(_tree.PathOf("a"), suggestion.Keep);
        Assert.Equal([_tree.PathOf("b")], suggestion.Remove);
        Assert.Equal(3 * 5000, suggestion.Bytes);
        Assert.Null(suggestion.Caution);
    }

    [Fact]
    public void Scan_DoesNotReadAFailingDisk_UnlessAsked()
    {
        TwoIdenticalFolders();
        var options = new DupScanOptions
        {
            Output = _tree.PathOf("out"),
            Git = false,
            Drives = new Dictionary<char, DriveHealth> { [Letter] = new(DriveCondition.Critical, "Ổ số 0", "Mất kết nối") },
        };

        var refused = Assert.Throws<FailingDiskException>(() =>
            DupScanner.Scan([_tree.PathOf("a"), _tree.PathOf("b")], options, ProgressLog.Silent, TestContext.Current.CancellationToken));
        Assert.Equal([Letter], refused.Drives);
        Assert.False(Directory.Exists(_tree.PathOf("out")));

        var result = DupScanner.Scan(
            [_tree.PathOf("a"), _tree.PathOf("b")], options with { ReadFailingDisks = true }, ProgressLog.Silent, TestContext.Current.CancellationToken);
        Assert.True(File.Exists(result.ReportPath));
        Assert.True(File.Exists(result.CsvPath));
    }

    [Fact]
    public void Report_RefusesAFailingDisk_ButMayReadTheOthersOnly()
    {
        TwoIdenticalFolders();
        var options = new DupScanOptions { Output = _tree.PathOf("out"), Git = false };
        DupScanner.Scan([_tree.PathOf("a"), _tree.PathOf("b")], options, ProgressLog.Silent, TestContext.Current.CancellationToken);
        var failing = options with
        {
            Drives = new Dictionary<char, DriveHealth> { [Letter] = new(DriveCondition.Critical, "Ổ số 0", null) },
        };

        Assert.Throws<FailingDiskException>(() => DupScanner.Report(failing, ProgressLog.Silent, TestContext.Current.CancellationToken));

        // Reading only other drives: the failing one keeps the stored result.
        var result = DupScanner.Report(failing with { ReadOn = "Q" }, ProgressLog.Silent, TestContext.Current.CancellationToken);
        Assert.True(File.Exists(result.ReportPath));
    }

    [Fact]
    public void Report_WithoutAnEarlierScan_SaysSo() =>
        Assert.Throws<NoScanException>(() =>
            DupScanner.Report(new DupScanOptions { Output = _tree.PathOf("none") }, ProgressLog.Silent, TestContext.Current.CancellationToken));

    private FileIndex TwoIdenticalFolders()
    {
        Write("a", 1, 2, 3);
        Write("b", 1, 2, 3);
        return _tree.ScanAsUserData("a", "b");
    }

    private void Write(string folder, params int[] seeds)
    {
        foreach (var seed in seeds)
        {
            _tree.Write($@"{folder}\{seed}.bin", seed, 5000);
        }
    }

    /// <summary>Puts a folder and everything below it on a made-up volume, as if it were on another drive.</summary>
    private void MoveToDrive(FileIndex index, string folder, char letter)
    {
        index.Volumes.Add(new VolumeRecord($@"{letter}:\", 0, 9, true, 1000, 0));
        var volume = index.Volumes.Count - 1;
        var path = _tree.PathOf(folder);
        for (var i = 0; i < index.Dirs.Count; i++)
        {
            var dirPath = index.GetDirPath(i);
            if (dirPath.Equals(path, StringComparison.OrdinalIgnoreCase) || dirPath.StartsWith(path + @"\", StringComparison.OrdinalIgnoreCase))
            {
                index.Dirs[i] = index.Dirs[i] with { Volume = volume };
            }
        }
    }

    private static ReportModel Report(FileIndex index, params (char Letter, DriveCondition Condition)[] drives)
    {
        var tree = new FolderTree(index);
        var duplicates = TempTree.FindDuplicates(index);
        var origins = GeneratedFiles.Classify(index, duplicates);
        var pairs = new FolderAnalyzer(index, tree, duplicates, origins).Analyze(minSharedBytes: 1);
        var context = new ReportContext(drives.ToDictionary(d => d.Letter, d => new DriveHealth(d.Condition, $"Ổ {d.Letter}", "Mất kết nối")), null);
        return ReportBuilder.Build(index, tree, duplicates, origins, pairs, [], git: null, [], 1, context);
    }
}

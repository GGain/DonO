// SPDX-License-Identifier: GPL-3.0-or-later
using DonO.DupScan.Analysis;
using DonO.DupScan.Hashing;
using DonO.DupScan.Indexing;
using DonO.DupScan.Reporting;

namespace DonO.DupScan.Tests;

public sealed class LocationTests
{
    [Fact]
    public void ThreeSources_CountEachContentOnceAndDeduplicateCopiesForTheTarget()
    {
        using var tree = new TempTree();
        foreach (var f in new[] { "A/x", "A/x2", "B/x", "C/x" }) tree.Write(f, 1, 100);
        foreach (var f in new[] { "A/y", "B/y" }) tree.Write(f, 2, 200);
        tree.Write("A/z", 3, 300);
        foreach (var f in new[] { "B/w", "C/w" }) tree.Write(f, 4, 400);
        tree.Write("C/k", 5, 500);
        var index = tree.ScanAsUserData("A", "B", "C");
        var d = TempTree.FindDuplicates(index, verify: true);
        var analysis = new LocationAnalysis(index, new(index), d, GeneratedFiles.Classify(index, d));
        var result = analysis.Compare([0, 1, 2]);
        Assert.Equal(1500, result.Unique);
        Assert.Equal(100, result.Within);
        Assert.Equal(800, result.Across);
        Assert.Equal(300, result.Common[0][1]);
        Assert.Equal(500, result.Common[2][1]);
        Assert.Equal(800, result.Locations[1].Needed);
        Assert.Equal(5, result.SetCount);
        Assert.Throws<ArgumentException>(() => analysis.Compare([0, 0]));
    }

    [Fact]
    public void InternalCopiesOnBothSidesDoNotInflateOverlap()
    {
        using var tree = new TempTree();
        foreach (var f in new[] { "A/x", "A/y", "B/x", "B/y" }) tree.Write(f, 1, 100);
        var index = tree.ScanAsUserData("A", "B");
        var duplicates = TempTree.FindDuplicates(index);
        var pair = new FolderAnalyzer(index, new(index), duplicates, GeneratedFiles.Classify(index, duplicates)).Measure(0, 1);
        Assert.Equal(100, pair.SharedBytes);
        index.Volumes.Add(index.Volumes[0] with { Root = @"Z:\" });
        index.Dirs[1] = index.Dirs[1] with { Volume = 1 };
        var matrix = ReportBuilder.BuildMatrix(index, duplicates.Classes.ToList());
        Assert.Equal(pair.SharedBytes, matrix[0][1]);
        Assert.Equal(100, matrix[0][0]);
    }

    [Fact]
    public void ProtectedCopiesAreNotEvidenceAndExcludedTreesAreNotWalked()
    {
        using var tree = new TempTree();
        tree.Write("A/File.jpg", 1, 100);
        tree.Write("Ảnh/File.jpg", 1, 100);
        tree.Write("skip/nested/file.jpg", 1, 100);
        var rules = ScanRules.Read(null, ["[ignore-folder]", "ảnh", "[exclude-folder]", "ski?", "[exclude-file]", @"regex:^temp\d+\.log$"]);
        Assert.NotNull(rules.Match("Temp12.log", false, true));
        Assert.Throws<ArgumentException>(() => ScanRules.Read(null, ["[ignore-file]", "regex:("]));
        var index = new IndexBuilder(new ZoneClassifier([]), [], new DiskAccess(false), ProgressLog.Silent, rules)
            .Build([tree.Root], TestContext.Current.CancellationToken);
        Assert.Equal(2, index.Files.Count);
        Assert.Empty(TempTree.FindDuplicates(index).Classes);
        Assert.Single(index.IgnoredMatches);
        Assert.Equal(2, index.Hits.Count);
        var path = tree.PathOf("saved.bin");
        index.Save(path);
        Assert.Equal(index.Hits, FileIndex.Load(path).Hits);
    }

    [Fact]
    public void PlanCountsOneSharedSourceCopyAndWarnsAboutNameCollisions()
    {
        using var tree = new TempTree();
        tree.Write("A/one", 1, 123);
        tree.Write("B/two", 1, 123);
        tree.Write("C/one", 2, 456);
        var index = tree.ScanAsUserData("A", "B", "C");
        var d = TempTree.FindDuplicates(index, verify: true);
        var analysis = new LocationAnalysis(index, new(index), d, GeneratedFiles.Classify(index, d));
        var plan = System.Text.Json.JsonSerializer.SerializeToElement(analysis.Plan([0, 1, 2], 2, 0));
        Assert.Equal(1, plan.GetProperty("Count").GetInt32());
        Assert.Equal(1, plan.GetProperty("Collisions").GetInt32());
        var files = System.Text.Json.JsonSerializer.SerializeToElement(analysis.Contents([0, 1, 2], [0, 1], 0));
        Assert.Equal(2, files.GetArrayLength());
    }

    [Fact]
    public void ExplicitFileInputDoesNotIncludeSiblingsAndRoundTrips()
    {
        using var tree = new TempTree();
        var file = tree.Write("A/x", 1, 123);
        tree.Write("A/y", 2, 456);
        tree.Write("B/z", 1, 123);
        var index = tree.Scan("A/x", "B");
        Assert.Equal(2, index.Files.Count);
        var path = tree.PathOf("saved.bin");
        index.Save(path);
        var saved = FileIndex.Load(path);
        Assert.Contains(Path.GetFullPath(file), Enumerable.Range(0, saved.Files.Count).Select(saved.GetFilePath));
        Assert.Single(TempTree.FindDuplicates(saved, verify: true).Classes);
    }

    [Fact]
    public void RemovedFileLeavesTheCacheAfterACompleteScan()
    {
        using var tree = new TempTree();
        tree.Write("A/a", 1, 100);
        var path = tree.Write("A/b", 1, 100);
        var bin = tree.PathOf("hashes.bin");
        var first = tree.Scan("A");
        using (var cache = new HashCache(bin))
            new DuplicateFinder(first, cache, new DiskAccess(false), ProgressLog.Silent).Find(1, true, TestContext.Current.CancellationToken);
        File.Delete(path);
        using (var cache = new HashCache(bin))
        {
            cache.Compact(tree.Scan("A"));
            Assert.Equal(1, cache.Removed);
        }
        using var reload = new HashCache(bin);
        Assert.Equal(1, reload.Loaded);
    }
}

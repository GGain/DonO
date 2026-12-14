// SPDX-License-Identifier: GPL-3.0-or-later

using DonO.DupScan.Analysis;
using DonO.DupScan.Hashing;
using DonO.DupScan.Reporting;

namespace DonO.DupScan.Tests;

public sealed class FolderTests : IDisposable
{
    private readonly TempTree _tree = new();

    public void Dispose() => _tree.Dispose();

    [Fact]
    public void RenamedCopy_IsOneIdenticalPair_AtTheTopFolder()
    {
        foreach (var root in new[] { @"K\thư viện 3dsmax", @"L\thu vien 3dsmax" })
        {
            _tree.Write($@"{root}\ghế\a.max", seed: 1, 5000);
            _tree.Write($@"{root}\ghế\b.max", seed: 2, 6000);
            _tree.Write($@"{root}\bàn\c.max", seed: 3, 7000);
            _tree.Write($@"{root}\bàn\empty.txt", seed: 0, 0);
        }

        var index = _tree.Scan("K", "L");
        var pair = Assert.Single(TempTree.FindPairs(index));

        Assert.Equal(FolderRelation.Identical, pair.Relation);
        Assert.Equal(18_000, pair.SharedBytes);
        Assert.Equal(
            [_tree.PathOf(@"K\thư viện 3dsmax"), _tree.PathOf(@"L\thu vien 3dsmax")],
            new[] { pair.A.Dir, pair.B.Dir }.Select(index.GetDirPath).Order(StringComparer.Ordinal));
    }

    [Fact]
    public void OlderCopy_IsInsideTheNewerOne()
    {
        _tree.Write(@"K\old\a.max", seed: 1, 5000);
        _tree.Write(@"L\new\a.max", seed: 1, 5000);
        _tree.Write(@"L\new\b.max", seed: 2, 4000);
        var index = _tree.Scan("K", "L");

        var pair = Assert.Single(TempTree.FindPairs(index));

        var old = index.GetDirPath(pair.A.Dir).Contains(@"\K", StringComparison.Ordinal) ? pair.A : pair.B;
        var newer = old == pair.A ? pair.B : pair.A;
        Assert.Equal(old == pair.A ? FolderRelation.AInsideB : FolderRelation.BInsideA, pair.Relation);
        Assert.Equal(0, old.FilesOnlyHere);
        Assert.Equal(1, newer.FilesOnlyHere);
    }

    [Fact]
    public void BothSidesWithOwnFiles_ArePartial()
    {
        foreach (var root in new[] { @"K\x", @"L\y" })
        {
            _tree.Write($@"{root}\shared.max", seed: 1, 5000);
        }

        _tree.Write(@"K\x\only here.max", seed: 2, 1000);
        _tree.Write(@"L\y\only there.max", seed: 3, 1001);

        Assert.Equal(FolderRelation.Partial, Assert.Single(TempTree.FindPairs(_tree.Scan("K", "L"))).Relation);
    }

    [Fact]
    public void SmallOverlapOfTwoDrives_IsReportedAtTheSubfolder()
    {
        _tree.Write(@"K\3D\a.max", seed: 1, 5000);
        _tree.Write(@"L\3D\a.max", seed: 1, 5000);
        _tree.Write(@"K\own\k.max", seed: 2, 50_000);
        _tree.Write(@"L\own2\l.max", seed: 3, 60_000);
        var index = _tree.Scan("K", "L");

        var pair = Assert.Single(TempTree.FindPairs(index));

        Assert.Equal(FolderRelation.Identical, pair.Relation);
        Assert.All(new[] { pair.A.Dir, pair.B.Dir }, d => Assert.Equal("3D", index.Dirs[d].Name));
    }

    [Fact]
    public void FolderCopiedIntoItself_IsComparedWithTheRest()
    {
        _tree.Write(@"final\a.max", seed: 1, 5000);
        _tree.Write(@"final\final\a.max", seed: 1, 5000);

        var pair = Assert.Single(TempTree.FindPairs(_tree.Scan("final")));

        Assert.Equal(FolderRelation.Identical, pair.Relation);
        Assert.Equal((5000, 5000), (pair.A.Bytes, pair.B.Bytes));
    }

    [Fact]
    public void SameNamesAndSizes_AreNotCalledIdentical()
    {
        // Two cameras: equal file names and sizes, different pictures.
        for (var i = 0; i < 20; i++)
        {
            _tree.Write($@"ORG_1\{i}.bmp", seed: i, 5000);
            _tree.Write($@"ORG_2\{i}.bmp", seed: 100 + i, 5000);
        }

        var index = _tree.Scan();
        var tree = new FolderTree(index);
        var duplicates = TempTree.FindDuplicates(index, minHashSize: 1_000_000);
        var origins = GeneratedFiles.Classify(index, duplicates);
        var pairs = new FolderAnalyzer(index, tree, duplicates, origins).Analyze(minSharedBytes: 1);
        var report = ReportBuilder.Build(index, tree, duplicates, origins, pairs, [], git: null, [], 1_000_000);

        Assert.Empty(report.FolderGroups);
        var pair = Assert.Single(report.FolderPairs);
        Assert.True(pair.Unread);
        Assert.Null(pair.Keep);
        Assert.Empty(TempTree.FindPairs(index));
    }

    [Fact]
    public void Compare_DetectsASmallFileWithTheSameNameAndSize()
    {
        _tree.Write(@"a\config.json", seed: 1, 100);
        _tree.Write(@"a\same.bin", seed: 9, 100);
        _tree.Write(@"b\config.json", seed: 2, 100);
        _tree.Write(@"b\moved\same.bin", seed: 9, 100);
        using var cache = new HashCache(null);

        var result = FolderComparer.Compare(
            _tree.PathOf("a"), _tree.PathOf("b") + '\\', cache, new DiskAccess(parallel: false), ProgressLog.Silent, TestContext.Current.CancellationToken);

        Assert.Equal([_tree.PathOf(@"a\config.json")], result.A.OnlyHere);
        Assert.Equal([_tree.PathOf(@"b\config.json")], result.B.OnlyHere);
        Assert.Empty(result.Errors);
    }

    [Fact]
    public void Compare_RejectsNestedFolders()
    {
        _tree.Write(@"a\b\x.bin", seed: 1, 10);
        using var cache = new HashCache(null);

        Assert.Throws<ArgumentException>(() => FolderComparer.Compare(
            _tree.PathOf("a"), _tree.PathOf(@"a\b"), cache, new DiskAccess(parallel: false), ProgressLog.Silent, TestContext.Current.CancellationToken));
    }
}

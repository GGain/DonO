// SPDX-License-Identifier: GPL-3.0-or-later

using DonO.DupScan.Analysis;
using DonO.DupScan.Hashing;
using DonO.DupScan.Indexing;
using DonO.Native;

namespace DonO.DupScan.Tests;

public sealed class DuplicateTests : IDisposable
{
    private const int Large = 1_000_000;

    private readonly TempTree _tree = new();

    public void Dispose() => _tree.Dispose();

    [Fact]
    public void SameContent_IsGrouped_WhateverTheName()
    {
        _tree.Write(@"a\ảnh cưới.jpg", seed: 1, Large);
        _tree.Write(@"b\copy (1).jpg", seed: 1, Large);
        _tree.Write(@"b\same size, other content.jpg", seed: 2, Large);

        var found = Assert.Single(TempTree.FindDuplicates(_tree.Scan()).Classes);

        Assert.Equal(2, found.Members.Length);
        Assert.Equal(Confidence.Sampled, found.Confidence);
        Assert.Equal(Large, found.WastedBytes);
    }

    [Fact]
    public void Verify_SeparatesFilesThatOnlyDifferBetweenTheSamples()
    {
        var content = File.ReadAllBytes(_tree.Write("a.bin", seed: 1, Large));
        content[200_000] ^= 1;
        _tree.Write("b.bin", content);
        var index = _tree.Scan();

        Assert.Single(TempTree.FindDuplicates(index).Classes);
        Assert.Empty(TempTree.FindDuplicates(index, verify: true).Classes);
    }

    [Fact]
    public void Verify_MarksEqualFilesAsVerified()
    {
        _tree.Write("a.bin", seed: 1, Large);
        _tree.Write("b.bin", seed: 1, Large);

        Assert.Equal(Confidence.Verified, Assert.Single(TempTree.FindDuplicates(_tree.Scan(), verify: true).Classes).Confidence);
    }

    [Fact]
    public void PlainSamples_AreNoEvidence()
    {
        // Two X-ray images: empty margins wherever the sample looks, different parts in between.
        var first = new byte[Large];
        var second = new byte[Large];
        new Random(1).NextBytes(first.AsSpan(200_000, 100_000));
        new Random(2).NextBytes(second.AsSpan(200_000, 100_000));
        _tree.Write("1.tif", first);
        _tree.Write("2.tif", second);
        _tree.Write("copy of 2.tif", second);
        var index = _tree.Scan();

        var found = Assert.Single(TempTree.FindDuplicates(index).Classes);

        Assert.Equal(Confidence.Verified, found.Confidence);
        Assert.Equal(["2.tif", "copy of 2.tif"], found.Members.Select(m => index.Files[m].Name).Order());
    }

    [Fact]
    public void DrivesLeftOut_AreNotOpened()
    {
        _tree.Write("a.bin", seed: 1, Large);
        _tree.Write("b.bin", seed: 1, Large);
        var index = _tree.Scan();
        using var cache = new HashCache(null);
        Duplicates Find(string? readOn) => new DuplicateFinder(index, cache, new DiskAccess(parallel: false, readOn), ProgressLog.Silent)
            .Find(1, verify: true, TestContext.Current.CancellationToken);
        var otherDrive = char.ToUpperInvariant(_tree.Root[0]) == 'Q' ? "R" : "Q";

        Assert.Empty(Find(otherDrive).Classes);
        Assert.Single(Find(readOn: null).Classes);

        // Known results are still used when the drive must not be touched.
        File.Delete(_tree.PathOf("a.bin"));
        Assert.Equal(Confidence.Verified, Assert.Single(Find(otherDrive).Classes).Confidence);
    }

    [Fact]
    public void DamagedCopy_IsReportedAsConflict()
    {
        var good = new byte[Large];
        new Random(1).NextBytes(good);
        (good[0], good[1], good[2]) = (0xFF, 0xD8, 0xFF);
        var damaged = good.ToArray();
        new Random(2).NextBytes(damaged.AsSpan(0, 1000));
        var time = new DateTime(2021, 10, 3, 6, 22, 34, DateTimeKind.Utc);
        File.SetLastWriteTimeUtc(_tree.Write(@"a\1.jpg", damaged), time);
        File.SetLastWriteTimeUtc(_tree.Write(@"b\1.jpg", good), time);
        File.SetLastWriteTimeUtc(_tree.Write(@"c\1.jpg", good), time);
        File.SetLastWriteTimeUtc(_tree.Write(@"edited\1.jpg", seed: 3, Large), time.AddSeconds(1));
        var index = _tree.Scan();

        var conflict = Assert.Single(FindConflicts(index));

        Assert.Equal(
            [(@"a\1.jpg", FileHealth.BadStart), (@"b\1.jpg", FileHealth.GoodStart), (@"c\1.jpg", FileHealth.GoodStart)],
            conflict.Copies.Select(c => (Path.GetRelativePath(_tree.Root, index.GetFilePath(c.File)), c.Health)).Order());
        Assert.Equal(2, conflict.Copies.Select(c => c.Content).Distinct().Count());
    }

    [Fact]
    public void Conflicts_AreOnlyReported_BetweenFoldersThatAreCopies()
    {
        var time = new DateTime(2020, 11, 12, 9, 10, 4, DateTimeKind.Utc);
        void Write(string path, int seed) => File.SetLastWriteTimeUtc(_tree.Write(path, seed, Large), time);
        for (var i = 0; i < 4; i++)
        {
            // Two cameras that store their pictures at the same moment.
            Write($@"ORG_1\{i}.raw", seed: i);
            Write($@"ORG_2\{i}.raw", seed: 100 + i);

            // A backup in which one file went bad.
            Write($@"data\part{i}.raw", seed: 200 + i);
            Write($@"backup\part{i}.raw", seed: i == 3 ? 300 : 200 + i);
        }

        var index = _tree.Scan();

        var conflict = Assert.Single(FindConflicts(index));
        Assert.All(conflict.Copies, c => Assert.Equal("part3.raw", index.Files[c.File].Name));
    }

    private static List<Conflict> FindConflicts(FileIndex index)
    {
        using var cache = new HashCache(null);
        var access = new DiskAccess(parallel: true);
        var finder = new DuplicateFinder(index, cache, access, ProgressLog.Silent);
        finder.Find(1, verify: false, TestContext.Current.CancellationToken);
        return new ConflictFinder(index, cache, finder.Scheduler, access).Find(1);
    }

    [Fact]
    public void HardLinks_AreNotWaste()
    {
        var original = _tree.Write("a.bin", seed: 1, Large);
        _tree.HardLink("b.bin", original);

        Assert.Empty(TempTree.FindDuplicates(_tree.Scan()).Classes);
    }

    [Fact]
    public void SmallFiles_AreMatchedByNameAndSizeOnly()
    {
        _tree.Write(@"a\x.txt", seed: 1, 100);
        _tree.Write(@"b\x.txt", seed: 2, 100);
        _tree.Write(@"b\y.txt", seed: 1, 100);

        var found = Assert.Single(TempTree.FindDuplicates(_tree.Scan(), minHashSize: 1000).Classes);

        Assert.Equal(Confidence.NameAndSize, found.Confidence);
        Assert.Equal(2, found.Members.Length);
    }

    [Fact]
    public void LockedFile_IsReportedAsError_NotAsDuplicate()
    {
        _tree.Write("a.bin", seed: 1, Large);
        using var locked = new FileStream(_tree.Write("b.bin", seed: 1, Large), FileMode.Open, FileAccess.Read, FileShare.None);
        var index = _tree.Scan();
        using var cache = new HashCache(null);
        var finder = new DuplicateFinder(index, cache, new DiskAccess(parallel: false), ProgressLog.Silent);

        Assert.Empty(finder.Find(1, verify: false, TestContext.Current.CancellationToken).Classes);
        Assert.EndsWith("b.bin", Assert.Single(finder.Errors).Path);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Scan_StopsAtOnce_WhenTheDiskStopsResponding(bool parallel)
    {
        for (var i = 0; i < 200; i++)
        {
            _tree.Write($@"d{i}\a.bin", seed: 1, 10);
        }

        var calls = 0;
        var builder = new IndexBuilder(new ZoneClassifier([]), [], new DiskAccess(parallel), ProgressLog.Silent)
        {
            ListDirectory = (path, entries) =>
                Interlocked.Increment(ref calls) > 5 ? 21 : DirectoryReader.Read(path, entries),
        };

        var error = Assert.Throws<DiskFailureException>(() => builder.Build([_tree.Root], TestContext.Current.CancellationToken));

        Assert.Contains(_tree.Root, error.Message);
        Assert.InRange(calls, 6, 30);
    }

    [Fact]
    public void AccessDenied_IsNotADiskFailure()
    {
        var access = new DiskAccess(parallel: false);

        access.CheckDisk(_tree.Root, error: 5, "denied");
        access.CheckDisk(_tree.Root, new UnauthorizedAccessException());
        Assert.False(access.Stopped);

        access.CheckDisk(_tree.Root, new IOException("device", unchecked((int)0x8007045D)));
        Assert.True(access.Stopped);
    }

    [Fact]
    public void Scan_DoesNotFollowJunctions()
    {
        _tree.Write(@"real\a.bin", seed: 1, Large);
        _tree.Junction("link", _tree.PathOf("real"));

        var index = _tree.Scan();

        Assert.Single(index.Files);
        Assert.Equal(_tree.PathOf("link"), Assert.Single(index.SkippedLinks));
    }

    [Fact]
    public void Scan_HandlesLongPathsAndNestedRoots()
    {
        var deep = string.Join('\\', Enumerable.Repeat(new string('d', 50), 8));
        var path = _tree.Write($@"{deep}\a.bin", seed: 1, 10);
        Assert.True(path.Length > 260);

        var index = _tree.Scan("", deep);

        Assert.Single(index.Roots);
        Assert.Equal(path, index.GetFilePath(0));
    }

    [Fact]
    public void Index_SurvivesSaveAndLoad()
    {
        _tree.Write(@"data\thư mục\a.bin", seed: 1, 10);
        var index = _tree.Scan("data");
        var saved = _tree.PathOf("index.bin");

        index.Save(saved);
        var loaded = FileIndex.Load(saved);

        Assert.Equal(index.Files, loaded.Files);
        Assert.Equal(index.Dirs, loaded.Dirs);
        Assert.Equal(index.Volumes, loaded.Volumes);
        Assert.Equal(index.GetFilePath(0), loaded.GetFilePath(0));
    }

    [Fact]
    public void HashCache_IgnoresARecordCutInHalfByACrash()
    {
        var path = _tree.PathOf("hashes.bin");
        var first = new HashKey(1, 2, 3, 4, HashKind.Sample);
        var second = first with { FileId = 5 };
        using (var cache = new HashCache(path))
        {
            cache.Add(first, 42);
            cache.Add(second, 43);
        }

        using (var file = File.OpenWrite(path))
        {
            file.SetLength(file.Length - 7);
        }

        using (var cache = new HashCache(path))
        {
            Assert.True(cache.TryGet(first, out var hash));
            Assert.Equal((UInt128)42, hash);
            Assert.False(cache.TryGet(second, out _));
            cache.Add(second, 44);
        }

        using var reopened = new HashCache(path);
        Assert.True(reopened.TryGet(second, out var rewritten));
        Assert.Equal((UInt128)44, rewritten);
    }

    [Fact]
    public void Zones_AreInherited()
    {
        var zones = new ZoneClassifier([@"H:\3ds Max 2022"]);

        Assert.Equal(Zone.Dependencies, zones.Classify(Zone.None, "node_modules", @"D:\app\node_modules"));
        Assert.Equal(Zone.Dependencies, zones.Classify(Zone.Dependencies, "lodash", @"D:\app\node_modules\lodash"));
        Assert.Equal(Zone.InstalledApp, zones.Classify(Zone.None, "3ds Max 2022", @"H:\3ds Max 2022"));
        Assert.Equal(Zone.None, zones.Classify(Zone.None, "3ds Max 2022 scenes", @"H:\3ds Max 2022 scenes"));
    }

    [Fact]
    public void InstallLocation_IsFoundAgainAfterADriveLetterChange()
    {
        string[] existing = [@"G:\AutoCAD 2022", @"H:\3ds Max 2022"];

        Assert.Equal([@"G:\AutoCAD 2022"], ZoneClassifier.Locate(@"E:\AutoCAD 2022", [@"E:\", @"G:\", @"H:\"], existing.Contains));
        Assert.Equal([@"H:\3ds Max 2022"], ZoneClassifier.Locate(@"H:\3ds Max 2022", [@"E:\", @"G:\", @"H:\"], existing.Contains));
        Assert.Null(ZoneClassifier.NormalizeLocation(@"E:\"));
        Assert.Equal(@"H:\App", ZoneClassifier.NormalizeLocation("\"H:/App/\""));
    }

    [Fact]
    public void Reclassify_MarksTheAppAndEverythingBelow()
    {
        _tree.Write(@"app\bin\a.dll", seed: 1, 10);
        _tree.Write(@"docs\a.txt", seed: 1, 10);
        var index = _tree.Scan();

        // The test folder is below AppData, which counts as an application by itself.
        index.Dirs[0] = index.Dirs[0] with { Zone = Zone.None };

        new ZoneClassifier([_tree.PathOf("app")]).Reclassify(index);

        var zones = index.Dirs.Skip(1).ToDictionary(d => d.Name, d => d.Zone);
        Assert.Equal((Zone.InstalledApp, Zone.InstalledApp, Zone.None), (zones["app"], zones["bin"], zones["docs"]));
    }

    [Theory]
    [InlineData("500KB", 512_000)]
    [InlineData("1MB", 1_048_576)]
    [InlineData("1.5g", 1_610_612_736)]
    [InlineData("42", 42)]
    public void Sizes_AreParsed(string text, long expected)
    {
        Assert.True(Format.TryParseBytes(text, out var bytes));
        Assert.Equal(expected, bytes);
    }

    [Theory]
    [InlineData("")]
    [InlineData("MB")]
    [InlineData("-1MB")]
    public void BadSizes_AreRejected(string text) => Assert.False(Format.TryParseBytes(text, out _));
}

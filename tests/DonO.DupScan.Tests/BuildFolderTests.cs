// SPDX-License-Identifier: GPL-3.0-or-later

using System.Text;
using DonO.DupScan.Analysis;
using DonO.DupScan.Git;
using DonO.DupScan.Indexing;
using DonO.DupScan.Reporting;

namespace DonO.DupScan.Tests;

/// <summary>Folders and files that builds make (docs/dupscan/BUILD-FOLDERS.md). The cases come from the drives this tool was written for.</summary>
public sealed class BuildFolderTests : IDisposable
{
    private readonly TempTree _tree = new();

    public void Dispose() => _tree.Dispose();

    [Fact]
    public void Bin_BesideAProjectFile_IsBuildOutput()
    {
        var index = Index(@"Label-Tool\Label-Tool.csproj", @"Label-Tool\bin\Debug\Label-Tool.exe");

        Assert.Equal(Zone.BuildOutput, ZoneOf(index, @"Label-Tool\bin"));
        Assert.Equal(Zone.BuildOutput, ZoneOf(index, @"Label-Tool\bin\Debug"));
        Assert.Equal(Zone.None, ZoneOf(index, "Label-Tool"));
    }

    [Theory]
    [InlineData(@"Backup\bin\photo.jpg", @"Backup\bin")]
    [InlineData(@"CorelDRAW 2020\x64\setup.msi", @"CorelDRAW 2020\x64")]
    [InlineData(@"thu vien 3dsmax\Cesca Chair\obj\chair.obj", @"thu vien 3dsmax\Cesca Chair\obj")]
    public void BuildLikeName_WithoutAProjectFile_IsUserData(string file, string folder) =>
        Assert.Equal(Zone.None, ZoneOf(Index(file), folder));

    [Fact]
    public void Obj_BesideAProjectFile_IsACache()
    {
        var index = Index(@"App\App.csproj", @"App\obj\project.assets.json");

        Assert.Equal(Zone.BuildCache, ZoneOf(index, @"App\obj"));
    }

    [Theory]
    [InlineData(".vs")]
    [InlineData("ipch")]
    [InlineData("__pycache__")]
    [InlineData("CMakeFiles")]
    [InlineData(".dart_tool")]
    public void ToolOwnNames_AreCaches_WithoutAProjectFile(string name) =>
        Assert.Equal(Zone.BuildCache, ZoneOf(Index($@"Sources\{name}\x.bin"), $@"Sources\{name}"));

    [Fact]
    public void FlutterBuild_BesidePubspec_IsBuildOutput()
    {
        var index = Index(@"taskshare_app\pubspec.yaml", @"taskshare_app\build\windows\x64\runner\Release\taskshare_app.exe");

        Assert.Equal(Zone.BuildOutput, ZoneOf(index, @"taskshare_app\build\windows\x64\runner\Release"));
    }

    [Fact]
    public void ProjectFileTwoLevelsUp_DoesNotCount()
    {
        // X-ray images in a folder called Release, below a folder that also holds a solution.
        var index = Index(@"Battery\Battery.sln", @"Battery\Enovix\Release\scan 001.tif");

        Assert.Equal(Zone.None, ZoneOf(index, @"Battery\Enovix\Release"));
    }

    [Fact]
    public void CMakeBuildFolder_IsFound_WhateverItsName()
    {
        var index = Index(@"cmake-vs2019\CMakeCache.txt", @"cmake-vs2019\bin\app.exe");

        Assert.Equal(Zone.BuildOutput, ZoneOf(index, "cmake-vs2019"));
        Assert.Equal(Zone.BuildOutput, ZoneOf(index, @"cmake-vs2019\bin"));
    }

    [Fact]
    public void MsBuildIntermediateFolder_IsFound_WhateverItsName()
    {
        var index = Index(
            @"XinspectorPro\[int]\XinspectorPro\x64\Debug\XinspectorPro.tlog\XinspectorPro.lastbuildstate",
            @"XinspectorPro\[int]\XinspectorPro\x64\Debug\main.obj");

        Assert.Equal(Zone.BuildOutput, ZoneOf(index, @"XinspectorPro\[int]\XinspectorPro\x64\Debug"));
        Assert.Equal(Zone.None, ZoneOf(index, @"XinspectorPro\[int]\XinspectorPro\x64"));
    }

    [Fact]
    public void ProjectThatBuildsIntoItsOwnFolder_StaysAProjectFolder()
    {
        var index = Index(
            @"BCGPControls\BCGPControls.vcxproj", @"BCGPControls\BCGPControls.tlog\BCGPControls.lastbuildstate",
            @"BCGPControls\main.cpp", @"BCGPControls\main.obj", @"BCGPControls\BCGPControls.pch");

        var origins = Origins(index);

        Assert.Equal(Zone.None, ZoneOf(index, "BCGPControls"));
        Assert.Equal(FileOrigin.User, origins["main.cpp"]);
        Assert.Equal(FileOrigin.Cache, origins["main.obj"]);
        Assert.Equal(FileOrigin.Cache, origins["BCGPControls.pch"]);
    }

    [Fact]
    public void VirtualEnvironment_IsADependency()
    {
        var index = Index(@"tool\.venv\pyvenv.cfg", @"tool\.venv\Lib\site.py");

        Assert.Equal(Zone.Dependencies, ZoneOf(index, @"tool\.venv"));
        Assert.Equal(Zone.Dependencies, ZoneOf(index, @"tool\.venv\Lib"));
    }

    [Fact]
    public void Marking_FollowsTheIndex_AndDropsOldMarks()
    {
        var index = Index(@"Proj\Proj.vcxproj", @"Proj\x64\Release\main.obj");
        BuildFolders.Mark(index);
        Assert.Equal(Zone.BuildOutput, ZoneOf(index, @"Proj\x64\Release"));

        // The project file is gone: x64 holds nothing but data now.
        index.Files.RemoveAll(f => f.Name == "Proj.vcxproj");
        BuildFolders.Mark(index);

        Assert.Equal(Zone.None, ZoneOf(index, @"Proj\x64"));
        Assert.Equal(Zone.None, ZoneOf(index, @"Proj\x64\Release"));
    }

    [Fact]
    public void FilesOfABuildOutput_AreJudgedOneByOne()
    {
        var index = Index(
            @"Label-Tool\Label-Tool.csproj", @"Label-Tool\bin\Debug\Label-Tool.dll", @"Label-Tool\bin\Debug\Label-Tool.pdb",
            @"Label-Tool\bin\Debug\yolov4.weights", @"Label-Tool\bin\Debug\settings.json", @"Xray\Xray.vcxproj", @"Xray\Debug\main.obj");

        var origins = Origins(index);

        Assert.Equal(FileOrigin.BuildProduct, origins["Label-Tool.dll"]);
        Assert.Equal(FileOrigin.BuildProduct, origins["Label-Tool.pdb"]);
        Assert.Equal(FileOrigin.User, origins["yolov4.weights"]);
        Assert.Equal(FileOrigin.User, origins["settings.json"]);
        Assert.Equal(FileOrigin.Cache, origins["main.obj"]);
        Assert.Equal(FileOrigin.User, origins["Label-Tool.csproj"]);
    }

    [Fact]
    public void EverythingInACache_IsCache()
    {
        var origins = Origins(Index(@"App\.vs\App\v17\Browse.VC.db", @"App\.vs\App\v17\ipch\a.ipch", @"App\.vs\notes.txt"));

        Assert.All(origins.Values, o => Assert.Equal(FileOrigin.Cache, o));
    }

    [Fact]
    public void IdeDatabase_IsACache_OnlyBesideAVisualStudioProject()
    {
        var origins = Origins(Index(@"Sol\Sol.sln", @"Sol\Sol.sdf", @"Sol\Sol.VC.db", @"Data\customers.sdf"));

        Assert.Equal(FileOrigin.Cache, origins["Sol.sdf"]);
        Assert.Equal(FileOrigin.Cache, origins["Sol.VC.db"]);
        Assert.Equal(FileOrigin.User, origins["customers.sdf"]);
    }

    [Fact]
    public void CopyInABuildOutput_IsABuildCopy_OnlyWhenTheOriginalIsOutside()
    {
        var index = Index(
            @"App\App.csproj", @"App\Assets\logo.png", @"App\bin\Debug\Assets\logo.png",
            @"J\Label-Tool\Label-Tool.csproj", @"J\Label-Tool\bin\yolov4.weights",
            @"E\Label-Tool\Label-Tool.csproj", @"E\Label-Tool\bin\yolov4.weights");
        int[] FilesNamed(string name) => [.. Enumerable.Range(0, index.Files.Count).Where(i => index.Files[i].Name == name)];
        var classOf = Enumerable.Repeat(-1, index.Files.Count).ToArray();
        DuplicateClass[] classes = [new(1000, Confidence.Verified, FilesNamed("logo.png")), new(1000, Confidence.Verified, FilesNamed("yolov4.weights"))];
        for (var c = 0; c < classes.Length; c++)
        {
            Array.ForEach(classes[c].Members, m => classOf[m] = c);
        }

        var origins = GeneratedFiles.Classify(index, new Duplicates(classes, classOf));

        Assert.Equal([FileOrigin.User, FileOrigin.BuildCopy], FilesNamed("logo.png").Select(f => origins[f]));
        Assert.All(FilesNamed("yolov4.weights"), f => Assert.Equal(FileOrigin.User, origins[f]));
    }

    [Fact]
    public void Report_CountsOnlyCopiesOfUserData()
    {
        foreach (var drive in new[] { "J", "E" })
        {
            _tree.Write($@"{drive}\Label-Tool\Label-Tool.csproj", seed: 0, 0);
            _tree.Write($@"{drive}\Label-Tool\bin\yolov4.weights", seed: 1, 7000);
        }

        _tree.Write(@"J\Label-Tool\bin\Debug\Label-Tool.dll", seed: 2, 3000);
        _tree.Write(@"J\Label-Tool\bin\Release\Label-Tool.dll", seed: 2, 3000);
        _tree.Write(@"J\Label-Tool\Assets\logo.png", seed: 3, 2000);
        _tree.Write(@"J\Label-Tool\bin\Debug\logo.png", seed: 3, 2000);
        var report = Report(_tree.ScanAsUserData());

        Assert.Equal(7000, report.Totals.WastedBytes);
        Assert.Equal(3000 + 2000, report.Totals.GeneratedWastedBytes);
        Assert.Equal(3000 + 3000 + 2000, report.Totals.RegenerableBytes);
        var group = Assert.Single(report.FileGroups);
        Assert.Equal((2, 0), (group.UserCopies, group.GeneratedCopies));

        Assert.Equal(2, report.BuildFoldersTotal);
        var j = report.BuildFolders.Single(f => f.Path == _tree.PathOf(@"J\Label-Tool\bin"));
        Assert.Equal(("output", 7000L, 6000L, 2000L), (j.Kind, j.UserBytes, j.ProductBytes, j.CopyBytes));
        Assert.Equal(_tree.PathOf(@"J\Label-Tool\bin\yolov4.weights"), Assert.Single(j.LargestUserFiles).Path);
        Assert.Contains("Label-Tool.csproj", j.Reason, StringComparison.Ordinal);
    }

    [Fact]
    public void ProjectCopies_WithDifferentBuilds_AreIdentical()
    {
        foreach (var drive in new[] { "K", "L" })
        {
            var seed = drive == "K" ? 10 : 20;
            _tree.Write($@"{drive}\xvtBattery\xvtBattery.vcxproj", seed: 0, 0);
            _tree.Write($@"{drive}\xvtBattery\src\main.cpp", seed: 1, 50_000);
            _tree.Write($@"{drive}\xvtBattery\.vs\Browse.VC.db", seed: seed, 10_000);
            _tree.Write($@"{drive}\xvtBattery\x64\Release\xvtBattery.exe", seed: seed + 1, 9000);
        }

        var index = _tree.ScanAsUserData("K", "L");
        var pair = Assert.Single(TempTree.FindPairs(index));

        // Each side built on its own: their caches and programs differ, which used to make the pair only partial.
        Assert.Equal(FolderRelation.Identical, pair.Relation);
        Assert.Equal([_tree.PathOf("K"), _tree.PathOf("L")], new[] { pair.A.Dir, pair.B.Dir }.Select(index.GetDirPath).Order(StringComparer.Ordinal));
        Assert.All(new[] { pair.A, pair.B }, side => Assert.Equal((19_000, 0), (side.GeneratedBytes, side.FilesOnlyHere)));
    }

    [Fact]
    public void NuGetPackages_BesideASolution_AreDependencies()
    {
        var index = Index(
            @"xvtBattery\xvtBattery.sln", @"xvtBattery\packages\intelmkl.redist.2025.1.0\runtimes\win-x64\native\mkl_core.2.dll",
            @"WorkShare\pubspec.yaml", @"WorkShare\packages\taskshare_api_client\lib\client.dart");

        Assert.Equal(Zone.Dependencies, ZoneOf(index, @"xvtBattery\packages"));
        Assert.Equal(Zone.Dependencies, ZoneOf(index, @"xvtBattery\packages\intelmkl.redist.2025.1.0\runtimes\win-x64\native"));

        // A Flutter monorepo keeps its own source packages there.
        Assert.Equal(Zone.None, ZoneOf(index, @"WorkShare\packages"));
    }

    [Fact]
    public void DebugAndRelease_AreNotReportedAsCopies()
    {
        _tree.Write(@"App\App.csproj", seed: 0, 0);
        _tree.Write(@"App\bin\Debug\App.dll", seed: 1, 5000);
        _tree.Write(@"App\bin\Release\App.dll", seed: 1, 5000);

        Assert.Empty(TempTree.FindPairs(_tree.ScanAsUserData()));
    }

    [Fact]
    public void GitRepositoryClonedByABuild_IsLeftOut()
    {
        _tree.Write(@"proj\CMakeLists.txt", Encoding.UTF8.GetBytes("project(p)\n"));
        _tree.Write(@"proj\.gitignore", Encoding.UTF8.GetBytes("build/\n"));
        Commit("proj");
        Commit(@"proj\build\_deps\fmt-src");
        var index = _tree.ScanAsUserData();

        var clones = new GitAnalyzer(new DiskAccess(parallel: false), ProgressLog.Silent)
            .Analyze(index, new FolderTree(index).TotalBytes, TestContext.Current.CancellationToken)
            .SelectMany(g => g.Clones);

        Assert.Equal(_tree.PathOf("proj"), Assert.Single(clones).Path);
    }

    private void Commit(string repository)
    {
        _tree.Write(Path.Combine(repository, "a.txt"), seed: 1, 10);
        _tree.Git(repository, "init", "-q");
        _tree.Git(repository, "add", ".");
        _tree.Git(repository, "commit", "-q", "-m", "first");
    }

    private static ReportModel Report(FileIndex index)
    {
        var tree = new FolderTree(index);
        var duplicates = TempTree.FindDuplicates(index);
        var origins = GeneratedFiles.Classify(index, duplicates);
        var pairs = new FolderAnalyzer(index, tree, duplicates, origins).Analyze(minSharedBytes: 1);
        return ReportBuilder.Build(index, tree, duplicates, origins, pairs, [], git: null, [], 1);
    }

    /// <summary>An index of made-up files below D:\, marked like a scan marks it. Nothing is written to disk.</summary>
    private static FileIndex Index(params string[] files)
    {
        var index = new FileIndex();
        index.Volumes.Add(new VolumeRecord(@"D:\", 1, 0, true, 0, 0));
        index.Roots.Add(@"D:\");
        index.Dirs.Add(new DirRecord(-1, 0, @"D:\", Zone.None));
        var dirs = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        foreach (var file in files)
        {
            var parts = file.Split('\\');
            var parent = 0;
            for (var i = 0; i < parts.Length - 1; i++)
            {
                var path = string.Join('\\', parts[..(i + 1)]);
                if (!dirs.TryGetValue(path, out var dir))
                {
                    index.Dirs.Add(new DirRecord(parent, 0, parts[i], Zone.None));
                    dirs[path] = dir = index.Dirs.Count - 1;
                }

                parent = dir;
            }

            index.Files.Add(new FileRecord(parent, parts[^1], 1000, 4096, 0, index.Files.Count + 1, FileTraits.None));
        }

        BuildFolders.Mark(index);
        return index;
    }

    private static Zone ZoneOf(FileIndex index, string folder) =>
        index.Dirs[Enumerable.Range(0, index.Dirs.Count).Single(d => index.GetDirPath(d) == @"D:\" + folder)].Zone;

    private static Dictionary<string, FileOrigin> Origins(FileIndex index)
    {
        var origins = GeneratedFiles.Classify(index, new Duplicates([], Enumerable.Repeat(-1, index.Files.Count).ToArray()));
        return Enumerable.Range(0, index.Files.Count).ToDictionary(i => index.Files[i].Name, i => origins[i]);
    }
}

// SPDX-License-Identifier: GPL-3.0-or-later

using System.Diagnostics;
using DonO.DupScan.Analysis;
using DonO.DupScan.Hashing;
using DonO.DupScan.Indexing;

namespace DonO.DupScan.Tests;

/// <summary>A throw-away folder with helpers to build files, links and git repositories.</summary>
public sealed class TempTree : IDisposable
{
    private readonly List<string> _junctions = [];

    public TempTree()
    {
        Root = Path.Combine(Path.GetTempPath(), "DonO.Tests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(Root);
    }

    public string Root { get; }

    public string PathOf(string relativePath) => Path.Combine(Root, relativePath);

    /// <summary>Writes pseudo-random bytes: the same seed and size always give the same content.</summary>
    public string Write(string relativePath, int seed, int size)
    {
        var content = new byte[size];
        new Random(seed).NextBytes(content);
        return Write(relativePath, content);
    }

    public string Write(string relativePath, byte[] content)
    {
        var path = PathOf(relativePath);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllBytes(path, content);
        return path;
    }

    public void Junction(string relativePath, string target)
    {
        Run("cmd.exe", Root, "/c", "mklink", "/J", PathOf(relativePath), target);
        _junctions.Add(PathOf(relativePath));
    }

    public void HardLink(string relativePath, string target) =>
        Run("cmd.exe", Root, "/c", "mklink", "/H", PathOf(relativePath), target);

    public string Git(string relativeDirectory, params string[] arguments)
    {
        var directory = PathOf(relativeDirectory);
        Directory.CreateDirectory(directory);
        return Run("git", directory,
            ["-c", "user.name=Test", "-c", "user.email=test@example.invalid", "-c", "commit.gpgSign=false", "-c", "init.defaultBranch=main", .. arguments]);
    }

    internal FileIndex Scan(params string[] relativeRoots) =>
        new IndexBuilder(new ZoneClassifier([]), [], new DiskAccess(parallel: true), ProgressLog.Silent)
            .Build(relativeRoots.Length == 0 ? [Root] : relativeRoots.Select(PathOf), TestContext.Current.CancellationToken);

    internal static Duplicates FindDuplicates(FileIndex index, long minHashSize = 1, bool verify = false)
    {
        using var cache = new HashCache(null);
        return new DuplicateFinder(index, cache, new DiskAccess(parallel: true), ProgressLog.Silent).Find(minHashSize, verify, TestContext.Current.CancellationToken);
    }

    /// <summary>
    /// Scans like the scan command does, but as if the test folder held user data:
    /// it lies below AppData, which counts as an application by itself.
    /// </summary>
    internal FileIndex ScanAsUserData(params string[] relativeRoots)
    {
        var index = Scan(relativeRoots);
        for (var i = 0; i < index.Dirs.Count; i++)
        {
            if (index.Dirs[i].Parent < 0)
            {
                index.Dirs[i] = index.Dirs[i] with { Zone = Zone.None };
            }
        }

        new ZoneClassifier([]).Reclassify(index);
        BuildFolders.Mark(index);
        return index;
    }

    internal static List<FolderPair> FindPairs(FileIndex index)
    {
        var duplicates = FindDuplicates(index);
        return new FolderAnalyzer(index, new FolderTree(index), duplicates, GeneratedFiles.Classify(index, duplicates)).Analyze(minSharedBytes: 1);
    }

    public void Dispose()
    {
        // A recursive delete fails on junctions without administrator rights; removing the link itself works.
        _junctions.ForEach(Directory.Delete);

        // Git marks its objects read-only, which makes Directory.Delete fail.
        var options = new EnumerationOptions { RecurseSubdirectories = true, AttributesToSkip = FileAttributes.ReparsePoint };
        foreach (var file in Directory.EnumerateFiles(Root, "*", options))
        {
            File.SetAttributes(file, FileAttributes.Normal);
        }

        Directory.Delete(Root, recursive: true);
    }

    private static string Run(string program, string directory, params string[] arguments)
    {
        var start = new ProcessStartInfo(program, arguments)
        {
            WorkingDirectory = directory, RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false,
        };
        using var process = Process.Start(start)!;
        var error = process.StandardError.ReadToEndAsync();
        var output = process.StandardOutput.ReadToEnd();
        process.WaitForExit();
        Assert.True(process.ExitCode == 0, $"{program} {string.Join(' ', arguments)}: {error.Result}");
        return output.Trim();
    }
}

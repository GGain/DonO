// SPDX-License-Identifier: GPL-3.0-or-later

using System.Diagnostics;
using System.Security.Cryptography;
using System.Text.RegularExpressions;
using DonO.DupScan.Analysis;
using DonO.DupScan.Git;
using DonO.DupScan.Indexing;
using DonO.DupScan.Reporting;

namespace DonO.DupScan.Tests;

public sealed class GitTests : IDisposable
{
    private readonly TempTree _tree = new();

    public void Dispose() => _tree.Dispose();

    [Theory]
    [InlineData("https://github.com/Me/App.git", "github.com/me/app")]
    [InlineData("https://user:ghp_secret@github.com/me/app", "github.com/me/app")]
    [InlineData("git@github.com:me/app.git", "github.com/me/app")]
    [InlineData("ssh://git@github.com:22/me/app.git", "github.com/me/app")]
    [InlineData(@"D:\repos\app.git", "d:/repos/app")]
    public void Remotes_AreNormalized_WithoutCredentials(string url, string expected) =>
        Assert.Equal(expected, GitAnalyzer.NormalizeRemote(url));

    [Theory]
    [InlineData("src/app/node_modules/", true)]
    [InlineData("App/bin/", true)]
    [InlineData("trace.log", true)]
    [InlineData(".env", false)]
    [InlineData("appsettings.Local.json", false)]
    public void IgnoredFiles_AreSplitIntoBuildOutputAndKeepsakes(string path, bool regenerable) =>
        Assert.Equal(regenerable, GitAnalyzer.IsRegenerable(path));

    [Fact]
    public void Clones_AreJudgedAgainstTheMostCompleteOne()
    {
        Commit("main", "a.txt", "one");
        _tree.Git("", "clone", "-q", "main", "behind");
        _tree.Git("", "clone", "-q", "main", "diverged");
        _tree.Git("", "clone", "-q", "main", "dirty");
        Commit("main", "a.txt", "two");
        Commit("main", "a.txt", "three");
        Commit("diverged", "b.txt", "own work");
        File.WriteAllText(_tree.PathOf(@"dirty\a.txt"), "changed");
        Commit("unrelated", "z.txt", "other project");

        var groups = Analyze();

        var group = Assert.Single(groups, g => g.Clones.Count > 1);
        var byName = group.Clones.ToDictionary(c => Path.GetFileName(c.Path));
        Assert.Equal(4, byName.Count);
        Assert.All(byName.Values, c => Assert.Null(c.Error));
        Assert.Equal(CloneVerdict.Keep, byName["main"].Verdict);
        Assert.Equal((CloneVerdict.Redundant, 2), (byName["behind"].Verdict, byName["behind"].CommitsBehind));
        Assert.Equal((CloneVerdict.Diverged, 1), (byName["diverged"].Verdict, byName["diverged"].CommitsOnlyHere));
        Assert.Equal(1, byName["diverged"].UnpushedCommits);
        Assert.Equal((CloneVerdict.LocalWork, 1), (byName["dirty"].Verdict, byName["dirty"].ModifiedFiles));
    }

    [Fact]
    public void Stash_BlocksRemoval_AndIsNotCountedAsHistory()
    {
        Commit("main", "a.txt", "one");
        _tree.Git("", "clone", "-q", "main", "stashed");
        Commit("main", "a.txt", "two");
        File.WriteAllText(_tree.PathOf(@"stashed\a.txt"), "work in progress");
        _tree.Git("stashed", "stash");

        var clone = Analyze().SelectMany(g => g.Clones).Single(c => c.Path.EndsWith("stashed", StringComparison.Ordinal));

        Assert.Equal((CloneVerdict.LocalWork, 1), (clone.Verdict, clone.Stashes));
    }

    [Fact]
    public void BrokenRepository_IsNotMistakenForItsParent()
    {
        Commit("main", "a.txt", "one");
        Directory.CreateDirectory(_tree.PathOf(@"main\sub\.git"));

        var broken = Analyze().SelectMany(g => g.Clones).Single(c => c.Path.EndsWith("sub", StringComparison.Ordinal));

        Assert.NotNull(broken.Error);
        Assert.Null(broken.HeadCommit);
    }

    [Fact]
    public void BareRepository_IsNeverRedundant()
    {
        Commit("main", "a.txt", "one");
        _tree.Git("", "clone", "-q", "--bare", "main", "server.git");

        var clone = Analyze().SelectMany(g => g.Clones).Single(c => c.Kind == RepoKind.Bare);

        Assert.Equal((CloneVerdict.Server, 0), (clone.Verdict, clone.UnpushedCommits));
    }

    [Fact]
    public void Worktree_BelongsToItsRepository()
    {
        Commit("main", "a.txt", "one");
        _tree.Git("main", "worktree", "add", "-q", _tree.PathOf("tree"));

        var group = Assert.Single(Analyze());

        Assert.Equal(CloneVerdict.Linked, group.Clones.Single(c => c.Path.EndsWith("tree", StringComparison.Ordinal)).Verdict);
        Assert.Single(group.Clones, c => c.IsIndependent);
    }

    [Theory]
    [InlineData("codex/capture", "1234567890123456789012345678901234567890", true)]
    [InlineData("desktop.ini", "[.ShellClassInfo]", true)]
    [InlineData("heads/desktop.ini", "[.ShellClassInfo]", true)]
    [InlineData("remotes/origin/desktop.ini", "[.ShellClassInfo]", true)]
    [InlineData("heads/lost", "1234567890123456789012345678901234567890", false)]
    public void BrokenRefs_OnlyMatterForBranches(string name, string content, bool readable)
    {
        Commit("main", "a.txt", "one");
        var path = _tree.PathOf(Path.Combine("main", ".git", "refs", name));
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, content + "\n");

        var clone = Assert.Single(Assert.Single(Analyze()).Clones);

        Assert.Equal(readable, clone.Error is null);
        Assert.Equal(readable ? CloneVerdict.Keep : CloneVerdict.Unknown, clone.Verdict);
    }

    [Fact]
    public void Analysis_DoesNotWriteToTheRepository()
    {
        Commit("main", "a.txt", "one");

        // A touched file makes a normal "git status" rewrite the index.
        File.SetLastWriteTimeUtc(_tree.PathOf(@"main\a.txt"), DateTime.UtcNow.AddDays(-1));
        var before = Snapshot();

        Analyze();

        Assert.Equal(before, Snapshot());
    }

    [Fact]
    public void FetchCommand_BringsTheMissingCommits()
    {
        Commit("main", "a.txt", "one");
        _tree.Git("", "clone", "-q", "main", "it's diverged");
        Commit("main", "a.txt", "two");
        Commit("main", "a.txt", "three");
        var missing = Commit("it's diverged", "b.txt", "own work");
        var head = _tree.Git("main", "rev-parse", "HEAD");
        var clones = Analyze().Single(g => g.Clones.Count > 1).Clones;

        var command = ReportBuilder.FetchCommand(
            clones.Single(c => c.Verdict == CloneVerdict.Keep), clones.Single(c => c.Verdict == CloneVerdict.Diverged), 1);
        using var shell = Process.Start(new ProcessStartInfo("powershell.exe", ["-NoProfile", "-Command", command]) { UseShellExecute = false })!;
        shell.WaitForExit();

        Assert.Equal(0, shell.ExitCode);
        Assert.Equal("commit", _tree.Git("main", "cat-file", "-t", missing));
        Assert.Equal(head, _tree.Git("main", "rev-parse", "HEAD"));
        Assert.Empty(_tree.Git("main", "status", "--porcelain"));
    }

    [Fact]
    public void HtmlReport_CannotBeBrokenByACommitMessage()
    {
        Commit("main", "a.txt", "</script><script>alert(1)</script>");
        var index = _tree.Scan("main");
        var tree = new FolderTree(index);
        var git = new GitAnalyzer(new DiskAccess(parallel: false), ProgressLog.Silent).Analyze(index, tree.TotalBytes, TestContext.Current.CancellationToken);
        var duplicates = TempTree.FindDuplicates(index);
        var model = ReportBuilder.Build(index, tree, duplicates, GeneratedFiles.Classify(index, duplicates), [], [], git, [], 1);
        var path = _tree.PathOf("report.html");

        ReportWriter.WriteHtml(model, path);

        var html = File.ReadAllText(path);
        Assert.DoesNotContain("/*REPORT-DATA*/", html);
        Assert.Contains("alert(1)", html);
        Assert.Equal(2, Regex.Count(html, "</script>"));
    }

    private string Commit(string repository, string file, string message)
    {
        if (!Directory.Exists(_tree.PathOf(Path.Combine(repository, ".git"))))
        {
            _tree.Git(repository, "init", "-q");
        }

        File.AppendAllText(_tree.PathOf(Path.Combine(repository, file)), message + "\n");
        _tree.Git(repository, "add", ".");
        _tree.Git(repository, "commit", "-q", "-m", message);
        return _tree.Git(repository, "rev-parse", "HEAD");
    }

    private List<GitGroup> Analyze()
    {
        FileIndex index = _tree.Scan();
        return new GitAnalyzer(new DiskAccess(parallel: false), ProgressLog.Silent).Analyze(index, new FolderTree(index).TotalBytes, TestContext.Current.CancellationToken);
    }

    /// <summary>Every file with its write time and content. NTFS updates folder times lazily, so those are left out.</summary>
    private List<string> Snapshot() =>
        Directory.EnumerateFiles(_tree.Root, "*", new EnumerationOptions { RecurseSubdirectories = true, AttributesToSkip = 0 })
            .Select(f => $"{f} {File.GetLastWriteTimeUtc(f):O} {Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(f)))}")
            .Order(StringComparer.Ordinal)
            .ToList();
}

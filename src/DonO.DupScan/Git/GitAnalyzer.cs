// SPDX-License-Identifier: GPL-3.0-or-later

using System.Globalization;
using System.Text.RegularExpressions;
using DonO.DupScan.Indexing;

namespace DonO.DupScan.Git;

internal enum CloneVerdict : byte
{
    /// <summary>Most complete clone of its group: the one to keep.</summary>
    Keep,

    /// <summary>Clean, and every commit is in the clone to keep.</summary>
    Redundant,

    /// <summary>Every commit is in the clone to keep, but there are uncommitted changes or stashes.</summary>
    LocalWork,

    /// <summary>Holds commits that the clone to keep lacks. May be a separate line of development.</summary>
    Diverged,

    /// <summary>A bare repository: usually a server or a backup, so it is never called redundant.</summary>
    Server,

    /// <summary>A worktree or submodule. It belongs to another repository and goes with it.</summary>
    Linked,

    /// <summary>The state could not be read completely.</summary>
    Unknown,
}

/// <summary>State of one clone. Everything is local: "unpushed" is relative to the last fetch or push.</summary>
internal sealed class GitClone
{
    public required string Path { get; init; }

    /// <summary>Folder in the index, or -1.</summary>
    public int Dir { get; init; } = -1;
    public required RepoKind Kind { get; init; }
    public long Bytes { get; init; }
    public string? Error { get; set; }
    public List<string> Remotes { get; set; } = [];
    public List<string> RootCommits { get; set; } = [];
    public bool Shallow { get; set; }
    public string? Branch { get; set; }
    public string? HeadCommit { get; set; }
    public DateTimeOffset? HeadDate { get; set; }
    public string? HeadSubject { get; set; }
    public int LocalBranches { get; set; }
    public int ModifiedFiles { get; set; }
    public int UntrackedFiles { get; set; }
    public int Stashes { get; set; }
    public int UnpushedCommits { get; set; }

    /// <summary>Ignored files that a build would not recreate, such as local settings or keys.</summary>
    public List<string> IgnoredKeepsakes { get; set; } = [];

    public HashSet<string> Commits { get; set; } = [];
    public CloneVerdict Verdict { get; set; }

    /// <summary>Commits missing from the clone to keep.</summary>
    public int CommitsOnlyHere { get; set; }

    /// <summary>Commits of the clone to keep that are missing here: how far this clone is behind.</summary>
    public int CommitsBehind { get; set; }

    /// <summary>Files, .git included, whose content or name and size are missing from the clone to keep. Null when not compared.</summary>
    public int? FilesOnlyHere { get; set; }

    public bool IsIndependent => Kind != RepoKind.LinkedGitFile;

    public bool HasLocalWork => ModifiedFiles > 0 || UntrackedFiles > 0 || Stashes > 0;
}

internal sealed record GitGroup(string Name, GitClone Keeper, List<GitClone> Clones);

internal sealed partial class GitAnalyzer(DiskAccess access, ProgressLog progress)
{
    private static readonly TimeSpan Timeout = TimeSpan.FromMinutes(5);

    /// <summary>Ignored folders that tools recreate.</summary>
    private static readonly HashSet<string> Regenerable = new(StringComparer.OrdinalIgnoreCase)
    {
        "node_modules", "bin", "obj", ".vs", ".vscode", ".idea", "dist", "build", "out", "target", "packages", "__pycache__",
        "venv", ".venv", "env", "Debug", "Release", "x64", "x86", "Win32", "ipch", ".gradle", ".next", ".nuxt", ".cache",
        "coverage", "TestResults", "logs", "artifacts", "publish", "bower_components", "Pods", "DerivedData", ".pytest_cache",
        "_ReSharper.Caches", "Thumbs.db", "Desktop.ini", ".DS_Store", "GeneratedFiles", ".qmake.stash",
    };

    private static readonly string[] RegenerableSuffixes =
        [".log", ".tmp", ".cache", ".pyc", ".obj", ".pdb", ".ilk", ".user", ".suo", ".sdf", ".opensdf", ".VC.db", ".tlog", ".o", ".class"];

    /// <summary>Reads every repository, then groups the clones that share history or a remote.</summary>
    public List<GitGroup> Analyze(FileIndex index, long[] totalBytes, CancellationToken cancellationToken)
    {
        // Builds clone sources into their folders too, such as CMake into build\_deps.
        var repos = index.Repos.Where(r => (index.Dirs[r.Dir].Zone & (Zone.Dependencies | Zone.RecycleBin | BuildFolders.Mask)) == 0).ToList();
        var clones = new List<GitClone>();
        var done = 0;
        using (progress.Track(() => $"Đọc git: {done:N0}/{repos.Count:N0} kho"))
        {
            // One repository at a time per physical disk.
            access.Run(repos.GroupBy(r => index.Volumes[index.Dirs[r.Dir].Volume].DiskNumber).Select(disk => new DiskJob(1, () =>
            {
                foreach (var repo in disk.TakeWhile(_ => !cancellationToken.IsCancellationRequested && !access.Stopped))
                {
                    var clone = Read(index.GetDirPath(repo.Dir), repo.Kind, totalBytes[repo.Dir], repo.Dir);
                    if (clone.Error is not null)
                    {
                        access.CheckDisk(clone.Path, error: 0, clone.Error);
                    }

                    lock (clones)
                    {
                        clones.Add(clone);
                        done++;
                    }
                }
            })));
        }

        cancellationToken.ThrowIfCancellationRequested();
        return Group(clones);
    }

    /// <summary>Google Drive and Explorer leave desktop.ini files inside .git\refs, which git takes for broken branches.</summary>
    private static string[] Refs(string selector) => ["--exclude=desktop.ini", "--exclude=*/desktop.ini", selector];

    public static GitClone Read(string path, RepoKind kind, long bytes, int dir)
    {
        var clone = new GitClone { Path = path, Kind = kind, Bytes = bytes, Dir = dir };
        var git = new GitRunner(path, kind == RepoKind.Bare, Timeout);
        try
        {
            git.Run("rev-parse", "--git-dir");
            clone.Remotes = git.TryRun("config", "--local", "--get-regexp", @"^remote\..*\.url$")
                .Select(l => NormalizeRemote(l[(l.IndexOf(' ') + 1)..]))
                .Distinct()
                .ToList();
            clone.Shallow = git.TryRun("rev-parse", "--is-shallow-repository") is ["true"];
            clone.Branch = git.TryRun("symbolic-ref", "--short", "-q", "HEAD").FirstOrDefault();
            if (git.TryRun("log", "-1", "--format=%H%x09%cI%x09%s", "HEAD") is [var head, ..])
            {
                var parts = head.Split('\t', 3);
                clone.HeadCommit = parts[0];
                clone.HeadDate = DateTimeOffset.Parse(parts[1], CultureInfo.InvariantCulture);
                clone.HeadSubject = parts[2];
            }

            clone.LocalBranches = git.Run("for-each-ref", "--format=%(refname)", "refs/heads").Count;
            if (clone.HeadCommit is not null || git.Run("for-each-ref", "--count=1").Count > 0)
            {
                ReadHistory(git, clone);
            }

            if (kind != RepoKind.Bare)
            {
                ReadStatus(git, clone);
            }
        }
        catch (GitException e)
        {
            clone.Error = e.Message;
        }

        return clone;
    }

    private static void ReadHistory(GitRunner git, GitClone clone)
    {
        // HEAD is listed too because it may be detached on a commit that no branch holds.
        string[] head = clone.HeadCommit is null ? [] : ["HEAD"];

        // Fails when a branch or tag points to a missing commit: such a clone is damaged and must not be judged.
        git.Run(["rev-list", "--max-count=1", .. Refs("--branches"), .. Refs("--tags"), .. Refs("--remotes"), .. head]);

        // Other refs (tools, desktop.ini from a synced folder) may be broken without harm, hence --ignore-missing.
        // Stash entries are commits as well, but they are unfinished work rather than history.
        foreach (var line in git.Run(["rev-list", "--parents", "--ignore-missing", "--exclude=refs/stash", "--exclude=refs/*desktop.ini", "--all", .. head]))
        {
            var ids = line.Split(' ');
            clone.Commits.Add(ids[0]);
            if (ids.Length == 1 && !clone.Shallow)
            {
                clone.RootCommits.Add(ids[0]);
            }
        }

        clone.Stashes = git.TryRun("stash", "list", "--format=%H").Count;
        if (clone.Kind != RepoKind.Bare)
        {
            clone.UnpushedCommits = int.Parse(
                git.Run(["rev-list", "--count", .. Refs("--branches"), .. head, "--not", .. Refs("--remotes")])[0], CultureInfo.InvariantCulture);
        }
    }

    private static void ReadStatus(GitRunner git, GitClone clone)
    {
        foreach (var line in git.Run("status", "--porcelain=v1", "--untracked-files=normal", "--ignored=traditional"))
        {
            if (line.StartsWith("!! ", StringComparison.Ordinal))
            {
                var path = line[3..].Trim('"');
                if (!IsRegenerable(path))
                {
                    clone.IgnoredKeepsakes.Add(path);
                }
            }
            else if (line.StartsWith("??", StringComparison.Ordinal))
            {
                clone.UntrackedFiles++;
            }
            else
            {
                clone.ModifiedFiles++;
            }
        }
    }

    internal static bool IsRegenerable(string path) =>
        path.Split('/', StringSplitOptions.RemoveEmptyEntries).Any(Regenerable.Contains)
        || RegenerableSuffixes.Any(s => path.EndsWith(s, StringComparison.OrdinalIgnoreCase));

    /// <summary>
    /// "https://user:token@github.com/Me/App.git" and "git@github.com:me/app" both become "github.com/me/app".
    /// Dropping the user part also keeps passwords and tokens out of the report.
    /// </summary>
    internal static string NormalizeRemote(string url)
    {
        var text = url.Trim().Replace('\\', '/');
        var isLocalPath = text.Length > 1 && text[1] == ':';
        if (!isLocalPath)
        {
            text = SchemePattern().Replace(text, string.Empty);
            var slash = text.IndexOf('/');
            var authority = slash < 0 ? text : text[..slash];
            if (authority.LastIndexOf('@') is >= 0 and var at)
            {
                text = text[(at + 1)..];
            }

            text = ScpOrPortPattern().Replace(text, "$1/");
        }

        text = text.TrimEnd('/');
        if (text.EndsWith(".git", StringComparison.OrdinalIgnoreCase))
        {
            text = text[..^4];
        }

        return text.ToLowerInvariant();
    }

    [GeneratedRegex(@"^[a-zA-Z][a-zA-Z0-9+.-]*://")]
    private static partial Regex SchemePattern();

    /// <summary>"host:22/path" (port) and "host:path" (scp syntax).</summary>
    [GeneratedRegex(@"^([^/:]+):(?:\d+/)?")]
    private static partial Regex ScpOrPortPattern();

    internal static List<GitGroup> Group(List<GitClone> clones)
    {
        var owner = Enumerable.Range(0, clones.Count).ToArray();
        var seen = new Dictionary<string, int>(StringComparer.Ordinal);
        for (var i = 0; i < clones.Count; i++)
        {
            foreach (var key in clones[i].RootCommits.Select(c => "commit " + c).Concat(clones[i].Remotes.Select(r => "remote " + r)))
            {
                if (!seen.TryAdd(key, i))
                {
                    owner[Find(seen[key])] = Find(i);
                }
            }
        }

        return clones.Select((clone, i) => (clone, group: Find(i)))
            .GroupBy(x => x.group, x => x.clone)
            .Select(g => Judge(g.ToList()))
            .OrderByDescending(g => g.Clones.Count(c => c.IsIndependent))
            .ThenByDescending(g => g.Clones.Sum(c => c.Bytes))
            .ToList();

        int Find(int i)
        {
            while (owner[i] != i)
            {
                i = owner[i] = owner[owner[i]];
            }

            return i;
        }
    }

    private static GitGroup Judge(List<GitClone> clones)
    {
        // The most history wins; then the newest commit; then the clone somebody is working in.
        // Worktrees and submodules depend on another repository, so they are never the one to keep.
        var keeper = clones
            .OrderBy(c => c.Error is null ? 0 : 1)
            .ThenBy(c => c.Kind == RepoKind.LinkedGitFile ? 1 : 0)
            .ThenBy(c => c.Kind == RepoKind.Bare ? 1 : 0)
            .ThenByDescending(c => c.Commits.Count)
            .ThenByDescending(c => c.HeadDate ?? DateTimeOffset.MinValue)
            .ThenByDescending(c => c.HasLocalWork)
            .ThenBy(c => c.Path.Length)
            .First();

        foreach (var clone in clones)
        {
            clone.CommitsOnlyHere = clone == keeper ? 0 : clone.Commits.Count(c => !keeper.Commits.Contains(c));
            clone.CommitsBehind = clone == keeper ? 0 : keeper.Commits.Count(c => !clone.Commits.Contains(c));
            clone.Verdict =
                !clone.IsIndependent ? CloneVerdict.Linked
                : clone.Error is not null ? CloneVerdict.Unknown
                : clone == keeper ? CloneVerdict.Keep
                : clone.Commits.Count == 0 || keeper.Error is not null ? CloneVerdict.Unknown
                : clone.Kind == RepoKind.Bare ? CloneVerdict.Server
                : clone.CommitsOnlyHere > 0 ? CloneVerdict.Diverged
                : clone.HasLocalWork ? CloneVerdict.LocalWork
                : CloneVerdict.Redundant;
        }

        var name = clones.SelectMany(c => c.Remotes).GroupBy(r => r).OrderByDescending(g => g.Count()).FirstOrDefault()?.Key
                   ?? Path.GetFileName(keeper.Path);
        return new GitGroup(name, keeper, clones.OrderBy(c => c.Verdict).ThenByDescending(c => c.HeadDate).ToList());
    }
}

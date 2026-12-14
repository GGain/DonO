// SPDX-License-Identifier: GPL-3.0-or-later

using DonO.DupScan.Analysis;
using DonO.DupScan.Git;
using DonO.DupScan.Indexing;

namespace DonO.DupScan.Reporting;

internal static class ReportBuilder
{
    private const int MaxFileGroups = 4000;
    private const int MaxCopiesListed = 50;
    private const int MaxKeepsakesListed = 30;
    private const int MaxConflictsListed = 500;
    private const int MaxBuildFolders = 3000;
    private const int MaxUserFilesListed = 5;
    private const long MinArchiveSize = 10 * 1024 * 1024;

    /// <summary>Folders whose files belong to a program as a whole. Build folders are not among them: their files are judged one by one.</summary>
    private const Zone ManagedZones = Zone.InstalledApp | Zone.Dependencies | Zone.GitInternals | Zone.RecycleBin;

    private static readonly HashSet<string> ArchiveExtensions = new(StringComparer.OrdinalIgnoreCase) { ".rar", ".zip", ".7z" };

    public static ReportModel Build(
        FileIndex index, FolderTree tree, Duplicates duplicates, FileOrigin[] origins, List<FolderPair> pairs, List<Conflict> conflicts,
        List<GitGroup>? git, IEnumerable<ScanError> hashErrors, long minHashSize, ReportContext? context = null)
    {
        context ??= ReportContext.None;
        var contentClasses = duplicates.Classes.Where(c => c.Confidence != Confidence.NameAndSize).ToList();
        var unmanaged = contentClasses.Where(c => !c.Members.Any(m => IsManaged(index, index.Files[m].Dir))).ToList();
        var unmanagedWaste = unmanaged.Sum(c => c.WastedBytes);

        // Only copies of user data are waste; a copy that the next build writes again is not.
        var ordinary = unmanaged.Where(c => UserCopies(c, origins) > 1).ToList();
        var ordinaryWaste = ordinary.Sum(c => UserWaste(c, origins));
        var (groups, others) = SplitIdentical(pairs);
        var coverage = new FolderPairCoverage(index, pairs);
        var conflictsOf = conflicts.SelectMany(coverage.PairsSplitBy).CountBy(p => p).ToDictionary();
        var buildFolders = FindBuildFolders(index, tree, origins);
        return new ReportModel(
            index.CreatedUtc,
            index.Roots,
            minHashSize,
            new ReportTotals(
                index.Files.Count,
                index.Files.Sum(f => f.Size),
                ordinaryWaste,
                contentClasses.Sum(c => c.WastedBytes) - unmanagedWaste,
                ordinary.Where(c => c.Confidence == Confidence.Verified).Sum(c => UserWaste(c, origins)),
                unmanagedWaste - ordinaryWaste,
                RegenerableBytes(index, origins)),
            BuildVolumes(index, contentClasses, context),
            BuildMatrix(index, contentClasses),
            groups.Select(g => BuildFolderGroup(index, g, context)).OrderByDescending(g => g.WastedBytes).ToList(),
            others.Select(p => BuildFolderPair(index, p, conflictsOf.GetValueOrDefault(p), context)).ToList(),
            ordinary.OrderByDescending(c => UserWaste(c, origins)).Take(MaxFileGroups).Select(c => BuildFileGroup(index, c, origins, coverage)).ToList(),
            ordinary.Count,
            BuildConflicts(index, conflicts),
            git?.Select(BuildGitGroup).ToList() ?? [],
            git is not null,
            FindUnpackedArchives(index, tree, origins),
            index.Errors.Concat(hashErrors).ToList(),
            index.SkippedLinks,
            index.Files.Count(f => (f.Traits & FileTraits.CloudPlaceholder) != 0),
            buildFolders.Take(MaxBuildFolders).ToList(),
            buildFolders.Count,
            context.Drives.Count > 0,
            context.DiskReport);
    }

    private static bool IsManaged(FileIndex index, int dir) => (index.Dirs[dir].Zone & ManagedZones) != 0;

    private static int UserCopies(DuplicateClass c, FileOrigin[] origins) => c.Members.Count(m => origins[m] == FileOrigin.User);

    private static long UserWaste(DuplicateClass c, FileOrigin[] origins) => c.Size * Math.Max(0, UserCopies(c, origins) - 1);

    private static long RegenerableBytes(FileIndex index, FileOrigin[] origins)
    {
        long total = 0;
        for (var i = 0; i < origins.Length; i++)
        {
            if (origins[i] != FileOrigin.User && !IsManaged(index, index.Files[i].Dir))
            {
                total += index.Files[i].Size;
            }
        }

        return total;
    }

    /// <summary>The top folder of every build tree outside program-managed folders, largest first.</summary>
    private static List<ReportBuildFolder> FindBuildFolders(FileIndex index, FolderTree tree, FileOrigin[] origins)
    {
        var result = new List<ReportBuildFolder>();
        for (var dir = 0; dir < index.Dirs.Count; dir++)
        {
            var (parent, zone) = (index.Dirs[dir].Parent, index.Dirs[dir].Zone);
            if ((zone & BuildFolders.Mask) != 0 && (zone & ManagedZones) == 0 && tree.TotalFiles[dir] > 0
                && (parent < 0 || (index.Dirs[parent].Zone & BuildFolders.Mask) == 0))
            {
                result.Add(BuildBuildFolder(index, tree, origins, dir));
            }
        }

        return result.OrderByDescending(f => f.Bytes).ToList();
    }

    private static ReportBuildFolder BuildBuildFolder(FileIndex index, FolderTree tree, FileOrigin[] origins, int dir)
    {
        long cache = 0, product = 0, copy = 0, user = 0, newest = 0;
        var userFiles = 0;
        var largest = new PriorityQueue<int, long>();
        foreach (var id in tree.FilesBelow(dir))
        {
            var file = index.Files[id];
            newest = Math.Max(newest, file.LastWriteTimeUtc);
            switch (origins[id])
            {
                case FileOrigin.Cache:
                    cache += file.Size;
                    break;
                case FileOrigin.BuildProduct:
                    product += file.Size;
                    break;
                case FileOrigin.BuildCopy:
                    copy += file.Size;
                    break;
                default:
                    user += file.Size;
                    userFiles++;
                    largest.Enqueue(id, file.Size);
                    if (largest.Count > MaxUserFilesListed)
                    {
                        largest.Dequeue();
                    }

                    break;
            }
        }

        var parent = index.Dirs[dir].Parent;
        var folders = new List<string>();
        foreach (var child in tree.ChildrenOf(dir))
        {
            folders.Add(index.Dirs[child].Name);
        }

        var (evidence, detail) = BuildFolders.Explain(
            index.Dirs[dir].Name, NamesIn(index, tree, dir), folders, parent >= 0 ? NamesIn(index, tree, parent) : []);
        var reason = evidence switch
        {
            BuildEvidence.ToolName => $"Tên {detail} chỉ do công cụ lập trình tạo ra.",
            BuildEvidence.FileInside => $"Có {detail} bên trong, là thứ công cụ build ghi vào thư mục nó dùng.",
            _ when detail.Length == 0 => "Công cụ build ghi vào thư mục này.",
            _ => $"Nằm cạnh file dự án {detail}.",
        };
        var largestFiles = new List<ReportSizedFile>();
        while (largest.TryDequeue(out var id, out var size))
        {
            largestFiles.Insert(0, new ReportSizedFile(index.GetFilePath(id), size));
        }

        return new ReportBuildFolder(
            index.GetDirPath(dir), (index.Dirs[dir].Zone & Zone.BuildCache) != 0 ? "cache" : "output", reason,
            tree.TotalBytes[dir], tree.TotalFiles[dir], ToDate(newest), cache, product, copy, user, userFiles, largestFiles);
    }

    private static string[] NamesIn(FileIndex index, FolderTree tree, int dir)
    {
        var files = tree.FilesIn(dir);
        var names = new string[files.Length];
        for (var i = 0; i < files.Length; i++)
        {
            names[i] = index.Files[files[i]].Name;
        }

        return names;
    }

    private static int VolumeOf(FileIndex index, int file) => index.Dirs[index.Files[file].Dir].Volume;

    private static ReportVolume[] BuildVolumes(FileIndex index, List<DuplicateClass> classes, ReportContext context)
    {
        var scanned = new long[index.Volumes.Count];
        var recycled = new long[index.Volumes.Count];
        var duplicated = new long[index.Volumes.Count];
        foreach (var file in index.Files)
        {
            var dir = index.Dirs[file.Dir];
            scanned[dir.Volume] += file.Size;
            if ((dir.Zone & Zone.RecycleBin) != 0)
            {
                recycled[dir.Volume] += file.Size;
            }
        }

        foreach (var c in classes)
        {
            foreach (var member in c.Members)
            {
                duplicated[VolumeOf(index, member)] += c.Size;
            }
        }

        return index.Volumes.Select((v, i) => new ReportVolume(
            v.Root, v.DiskNumber, v.HasSeekPenalty, v.TotalBytes, v.FreeBytes, scanned[i], duplicated[i], recycled[i],
            context.Drives.Count == 0 ? null : context.HealthOf(v.Root) is { } h
                ? new ReportDriveHealth(ConditionKey(h.Condition), h.Disk, h.Summary)
                : new ReportDriveHealth(ConditionKey(DriveCondition.Unknown), string.Empty, null))).ToArray();
    }

    /// <summary>Bytes that two volumes have in common; on the diagonal, extra copies inside one volume.</summary>
    private static long[][] BuildMatrix(FileIndex index, List<DuplicateClass> classes)
    {
        var count = index.Volumes.Count;
        var matrix = Enumerable.Range(0, count).Select(_ => new long[count]).ToArray();
        var copies = new int[count];
        foreach (var c in classes)
        {
            Array.Clear(copies);
            foreach (var member in c.Members)
            {
                copies[VolumeOf(index, member)]++;
            }

            for (var i = 0; i < count; i++)
            {
                for (var j = 0; j < count; j++)
                {
                    if (i == j)
                    {
                        matrix[i][j] += c.Size * Math.Max(0, copies[i] - 1);
                    }
                    else if (copies[i] > 0 && copies[j] > 0)
                    {
                        matrix[i][j] += c.Size;
                    }
                }
            }
        }

        return matrix;
    }

    /// <summary>Identical pairs chain into groups: A = B and B = C is one group of three.</summary>
    private static (List<List<FolderPair>> Groups, List<FolderPair> Others) SplitIdentical(List<FolderPair> pairs)
    {
        var groupOf = new Dictionary<int, List<FolderPair>>();
        var others = new List<FolderPair>();
        foreach (var pair in pairs)
        {
            if (pair.Relation != FolderRelation.Identical || pair.IsMostlyUnread)
            {
                others.Add(pair);
                continue;
            }

            var a = groupOf.GetValueOrDefault(pair.A.Dir);
            var b = groupOf.GetValueOrDefault(pair.B.Dir);
            var group = a ?? b ?? [];
            if (a is not null && b is not null && a != b)
            {
                a.AddRange(b);
                foreach (var member in b)
                {
                    groupOf[member.A.Dir] = groupOf[member.B.Dir] = a;
                }
            }

            group.Add(pair);
            groupOf[pair.A.Dir] = groupOf[pair.B.Dir] = group;
        }

        return (groupOf.Values.Distinct().ToList(), others);
    }

    private static ReportFolderGroup BuildFolderGroup(FileIndex index, List<FolderPair> pairs, ReportContext context)
    {
        var sides = pairs.SelectMany(p => new[] { p.A, p.B }).DistinctBy(s => s.Dir).ToList();
        DriveCondition ConditionOf(FolderSide side) => context.ConditionOf(VolumeRoot(index, side.Dir));
        var keep = sides
            .OrderByDescending(s => (index.Dirs[s.Dir].Zone & Zone.InstalledApp) != 0)
            .ThenByDescending(s => Steadiness(ConditionOf(s)))
            .ThenByDescending(s => FreeShare(index, s.Dir))
            .ThenBy(s => index.GetDirPath(s.Dir).Length)
            .First();
        var ordered = sides
            .OrderByDescending(s => s.Dir == keep.Dir)
            .ThenBy(s => index.GetDirPath(s.Dir), StringComparer.OrdinalIgnoreCase)
            .ToList();
        var keepCondition = ConditionOf(keep);
        var worse = sides
            .Where(s => Steadiness(ConditionOf(s)) < Steadiness(keepCondition))
            .Select(s => Drive(VolumeRoot(index, s.Dir)) + " " + ConditionText(ConditionOf(s)))
            .Distinct()
            .ToList();
        string reason;
        if ((index.Dirs[keep.Dir].Zone & Zone.InstalledApp) != 0)
        {
            reason = "Bản nên giữ thuộc phần mềm đang cài.";
        }
        else if (worse.Count > 0)
        {
            reason = $"Ổ {Drive(VolumeRoot(index, keep.Dir))} có tình trạng tốt hơn ({string.Join(", ", worse)}).";
        }
        else if (sides.Select(s => index.Dirs[s.Dir].Volume).Distinct().Skip(1).Any())
        {
            reason = $"Ổ {index.Volumes[index.Dirs[keep.Dir].Volume].Root.TrimEnd('\\')} còn trống nhiều nhất.";
        }
        else
        {
            reason = "Các bản nằm cùng một ổ, gợi ý giữ bản có đường dẫn ngắn nhất.";
        }

        var drives = string.Join(", ", sides.Select(s => Drive(VolumeRoot(index, s.Dir)) + " " + ConditionText(ConditionOf(s))).Distinct());
        var caution = keepCondition switch
        {
            DriveCondition.Critical => $"Mọi bản đều nằm trên ổ đang có vấn đề ({drives}): chép một bản sang ổ ổn định trước khi xoá bản nào.",
            DriveCondition.Warning => $"Mọi bản đều nằm trên ổ cần theo dõi ({drives}): nên có một bản ở ổ ổn định trước khi xoá bản nào.",
            _ => null,
        };
        return new ReportFolderGroup(
            ordered.Select(s => BuildFolder(index, s)).ToList(), 0, reason,
            ordered.Skip(1).Sum(s => s.Bytes), pairs.Max(p => p.Evidence.NamedFiles), pairs.Max(p => p.Evidence.SampledFiles), caution);
    }

    /// <summary>Which disk to trust a copy to: a disk known to be good, then one not checked, then one to watch, then a failing one.</summary>
    private static int Steadiness(DriveCondition condition) => condition switch
    {
        DriveCondition.Good => 3,
        DriveCondition.Unknown => 2,
        DriveCondition.Warning => 1,
        _ => 0,
    };

    private static string ConditionKey(DriveCondition condition) => condition.ToString().ToLowerInvariant();

    private static string ConditionText(DriveCondition condition) => condition switch
    {
        DriveCondition.Good => "tốt",
        DriveCondition.Warning => "nên xem lại",
        DriveCondition.Critical => "nguy hiểm",
        _ => "chưa kiểm tra",
    };

    /// <summary>Health belongs to the volume a folder is on, not to the letter its path starts with: a volume can be mounted in a folder.</summary>
    private static string VolumeRoot(FileIndex index, int dir) => index.Volumes[index.Dirs[dir].Volume].Root;

    private static string Drive(string path) => path.Length >= 2 && path[1] == ':' ? path[..2].ToUpperInvariant() : path;

    private static double FreeShare(FileIndex index, int dir)
    {
        var volume = index.Volumes[index.Dirs[dir].Volume];
        return volume.TotalBytes == 0 ? 0 : (double)volume.FreeBytes / volume.TotalBytes;
    }

    private static List<ReportConflictGroup> BuildConflicts(FileIndex index, List<Conflict> conflicts) => conflicts
        .Select(c => c.Copies.OrderBy(copy => index.GetDirPath(index.Files[copy.File].Dir), StringComparer.OrdinalIgnoreCase).ToList())
        .GroupBy(copies => string.Join('|', copies.Select(c => index.Files[c.File].Dir)))
        .Select(group =>
        {
            var dirs = group.First().Select(c => index.Files[c.File].Dir).ToList();
            return new ReportConflictGroup(
                dirs.Select((dir, i) => new ReportConflictFolder(
                    index.GetDirPath(dir), group.Count(copies => copies[i].Health == FileHealth.BadStart))).ToList(),
                group.Take(MaxConflictsListed).Select(copies =>
                {
                    var file = index.Files[copies[0].File];
                    return new ReportConflictFile(
                        file.Name, file.Size, ToDate(file.LastWriteTimeUtc),
                        Enumerable.Range(0, copies.Count).Where(i => copies[i].Health == FileHealth.BadStart).ToList());
                }).ToList(),
                group.Count(),
                dirs.Any(d => IsManaged(index, d)));
        })
        .OrderByDescending(g => g.Folders.Sum(f => f.Damaged))
        .ThenByDescending(g => g.FilesTotal)
        .ToList();

    private static ReportFolderPair BuildFolderPair(FileIndex index, FolderPair pair, int conflicts, ReportContext context)
    {
        var (keep, reason) = (conflicts > 0, pair.IsMostlyUnread, pair.Relation) switch
        {
            (true, _, _) => ((string?)null, "Có file cùng tên nhưng khác nội dung: chọn bản lành trước, đừng chép đè."),
            (_, true, _) => (null, "Phần lớn mới trùng tên và kích thước, nội dung có thể khác nhau."),
            (_, _, FolderRelation.AInsideB) => ("b", "Một bên chứa đủ bên kia."),
            (_, _, FolderRelation.BInsideA) => ("a", "Một bên chứa đủ bên kia."),
            _ => (null, "Mỗi bên có file riêng: cần gộp trước."),
        };
        string? caution = null;
        if (keep is not null)
        {
            var kept = VolumeRoot(index, (keep == "a" ? pair.A : pair.B).Dir);
            caution = context.ConditionOf(kept) switch
            {
                DriveCondition.Critical => $"Bản nên giữ nằm trên ổ {Drive(kept)} đang có vấn đề (nguy hiểm): chép nó sang ổ ổn định trước, rồi mới xoá bản kia.",
                DriveCondition.Warning => $"Bản nên giữ nằm trên ổ {Drive(kept)} cần theo dõi (nên xem lại): nên có một bản ở ổ ổn định trước khi xoá bản kia.",
                _ => null,
            };
        }

        return new ReportFolderPair(
            BuildFolder(index, pair.A), BuildFolder(index, pair.B), keep, reason, pair.IsMostlyUnread, pair.SharedBytes,
            pair.Evidence.NamedFiles, pair.Evidence.SampledFiles, conflicts, caution);
    }

    private static ReportFolder BuildFolder(FileIndex index, FolderSide side) => new(
        index.GetDirPath(side.Dir), side.Bytes, side.Files, side.BytesOnlyHere, side.FilesOnlyHere,
        ToDate(side.NewestWriteUtc), DescribeZone(index.Dirs[side.Dir].Zone), side.GeneratedBytes);

    private static string? DescribeZone(Zone zone)
    {
        if ((zone & Zone.InstalledApp) != 0)
        {
            return "Phần mềm";
        }

        if ((zone & Zone.GitInternals) != 0)
        {
            return "Trong .git";
        }

        return (zone & Zone.Dependencies) != 0 ? "Thư viện tải về" : null;
    }

    private static ReportFileGroup BuildFileGroup(FileIndex index, DuplicateClass c, FileOrigin[] origins, FolderPairCoverage coverage)
    {
        var userCopies = UserCopies(c, origins);
        return new ReportFileGroup(
            c.Size, c.Confidence == Confidence.Verified, UserWaste(c, origins), coverage.Contains(c), userCopies, c.Members.Length - userCopies,
            c.Members
                .Select(m => new ReportFileCopy(index.GetFilePath(m), ToDate(index.Files[m].LastWriteTimeUtc), DescribeOrigin(origins[m])))
                .OrderBy(f => f.Origin is not null)
                .ThenBy(f => f.Path, StringComparer.OrdinalIgnoreCase)
                .Take(MaxCopiesListed)
                .ToList());
    }

    internal static string? DescribeOrigin(FileOrigin origin) => origin switch
    {
        FileOrigin.Cache => "cache",
        FileOrigin.BuildProduct => "product",
        FileOrigin.BuildCopy => "copy",
        _ => null,
    };

    private static List<ReportArchive> FindUnpackedArchives(FileIndex index, FolderTree tree, FileOrigin[] origins)
    {
        var result = new List<ReportArchive>();
        for (var i = 0; i < index.Files.Count; i++)
        {
            var file = index.Files[i];
            if (file.Size < MinArchiveSize || IsManaged(index, file.Dir) || origins[i] != FileOrigin.User
                || !ArchiveExtensions.Contains(Path.GetExtension(file.Name)))
            {
                continue;
            }

            var name = Path.GetFileNameWithoutExtension(file.Name).Trim();
            foreach (var child in tree.ChildrenOf(file.Dir))
            {
                if (index.Dirs[child].Name.Equals(name, StringComparison.OrdinalIgnoreCase) && tree.TotalBytes[child] > 0)
                {
                    result.Add(new ReportArchive(index.GetFilePath(i), file.Size, index.GetDirPath(child), tree.TotalBytes[child]));
                }
            }
        }

        return result.OrderByDescending(a => a.Bytes).ToList();
    }

    private static ReportGitGroup BuildGitGroup(GitGroup group)
    {
        return new ReportGitGroup(group.Name, group.Clones.Select((c, i) => new ReportClone(
            c.Path,
            c.Kind switch { RepoKind.Bare => "bare", RepoKind.LinkedGitFile => "linked", _ => "normal" },
            c.Bytes,
            c.Error,
            c.Verdict switch
            {
                CloneVerdict.Keep => "keep",
                CloneVerdict.Redundant => "redundant",
                CloneVerdict.LocalWork => "work",
                CloneVerdict.Diverged => "diverged",
                CloneVerdict.Server => "server",
                CloneVerdict.Linked => "linked",
                _ => "unknown",
            },
            c.Branch, c.HeadCommit?[..10], c.HeadDate, c.HeadSubject, c.LocalBranches, c.ModifiedFiles, c.UntrackedFiles, c.Stashes,
            c.UnpushedCommits, c.CommitsOnlyHere, c.CommitsBehind, c.Shallow, c.Remotes.Count > 0,
            c.IgnoredKeepsakes.Take(MaxKeepsakesListed).ToList(), c.IgnoredKeepsakes.Count,
            c.FilesOnlyHere,
            c.CommitsOnlyHere > 0 && c.Error is null && group.Keeper.IsIndependent ? FetchCommand(group.Keeper, c, i) : null)).ToList());
    }

    /// <summary>Copies the missing commits into the clone to keep, under their own prefix. Touches no branch and no working file.</summary>
    internal static string FetchCommand(GitClone keeper, GitClone source, int number)
    {
        // --no-tags and --no-write-fetch-head: nothing but the new prefix changes.
        var refSpecs = $"'+refs/heads/*:refs/remotes/ban-{number}/*'";
        if (source.Branch is null)
        {
            refSpecs += $" '+HEAD:refs/remotes/ban-{number}/HEAD-roi'";
        }

        return $"git -C {Quote(keeper.Path)} fetch --no-tags --no-write-fetch-head {Quote(source.Path)} {refSpecs}";
    }

    private static string Quote(string path) => "'" + path.Replace("'", "''", StringComparison.Ordinal) + "'";

    private static DateTime? ToDate(long fileTime)
    {
        try
        {
            return fileTime > 0 ? DateTime.FromFileTimeUtc(fileTime) : null;
        }
        catch (ArgumentOutOfRangeException)
        {
            return null;
        }
    }

    /// <summary>Answers whether two copies of a file are on opposite sides of a reported pair of folders.</summary>
    private sealed class FolderPairCoverage
    {
        private readonly FileIndex _index;
        private readonly List<FolderPair> _pairs;
        private readonly ILookup<int, (int Pair, bool IsA)> _sides;

        public FolderPairCoverage(FileIndex index, List<FolderPair> pairs)
        {
            _index = index;
            _pairs = pairs;
            _sides = pairs
                .SelectMany((p, i) => new[] { (p.A.Dir, Side: (Pair: i, IsA: true)), (p.B.Dir, Side: (Pair: i, IsA: false)) })
                .ToLookup(x => x.Dir, x => x.Side);
        }

        public bool Contains(DuplicateClass c)
        {
            var seen = new HashSet<(int Pair, bool IsA)>();
            foreach (var member in c.Members)
            {
                var own = SidesOf(member);
                if (own.Any(s => seen.Contains((s.Pair, !s.IsA))))
                {
                    return true;
                }

                seen.UnionWith(own);
            }

            return false;
        }

        /// <summary>Pairs of folders that hold different versions of the file on their two sides.</summary>
        public IEnumerable<FolderPair> PairsSplitBy(Conflict conflict)
        {
            var sides = conflict.Copies.SelectMany(c => SidesOf(c.File).Select(s => (s.Pair, s.IsA, c.Content))).ToList();
            return sides
                .Where(a => a.IsA && sides.Any(b => !b.IsA && b.Pair == a.Pair && b.Content != a.Content))
                .Select(a => a.Pair)
                .Distinct()
                .Select(p => _pairs[p]);
        }

        private List<(int Pair, bool IsA)> SidesOf(int file)
        {
            var sides = new List<(int Pair, bool IsA)>();
            for (var dir = _index.Files[file].Dir; dir >= 0; dir = _index.Dirs[dir].Parent)
            {
                sides.AddRange(_sides[dir]);
            }

            return sides;
        }
    }
}

// SPDX-License-Identifier: GPL-3.0-or-later

using DonO.DupScan.Indexing;
using DonO.DupScan.Analysis;

namespace DonO.DupScan.Reporting;

/// <summary>Everything the HTML report shows. Serialized as JSON inside the page.</summary>
internal sealed record ReportModel(
    DateTime CreatedUtc,
    IReadOnlyList<string> Roots,
    long MinHashSize,
    ReportTotals Totals,
    IReadOnlyList<ReportVolume> Volumes,
    long[][] VolumeMatrix,
    IReadOnlyList<ReportFolderGroup> FolderGroups,
    IReadOnlyList<ReportFolderPair> FolderPairs,
    IReadOnlyList<ReportFileGroup> FileGroups,
    int FileGroupsTotal,
    IReadOnlyList<ReportConflictGroup> Conflicts,
    IReadOnlyList<ReportGitGroup> GitGroups,
    bool GitScanned,
    IReadOnlyList<ReportArchive> Archives,
    IReadOnlyList<ScanError> Errors,
    IReadOnlyList<string> SkippedLinks,
    int CloudFiles,
    IReadOnlyList<ReportBuildFolder> BuildFolders,
    int BuildFoldersTotal,
    bool DrivesChecked,
    string? DiskReport,
    string? CsvFile = null)
{
    public List<LocationGroup> Locations { get; init; } = [];
    public object? Performance { get; init; }
    public object? Rules { get; init; }
    public bool Incomplete { get; init; }

    /// <summary>
    /// Folders that may go, largest first: the copies in a group of identical folders, and the side of a pair that the other side
    /// holds whole. Program-managed folders (applications, libraries, .git), pairs that each hold files of their own and pairs
    /// matched mostly by name are left out. The tab "Gợi ý giữ/bỏ" of the page and <see cref="DupScanResult.Suggestions"/> list
    /// these, so that the page, the window and the command line agree.
    /// </summary>
    public IReadOnlyList<ReportSuggestion> Suggestions =>
    [
        .. FolderGroups
            .Select((g, i) => (g, i))
            .Where(x => x.g.Folders.All(f => f.Zone is null))
            .Select(x => new ReportSuggestion(ReportSuggestion.Group, x.i, x.g.WastedBytes))
            .Concat(FolderPairs
                .Select((p, i) => (p, i))
                .Where(x => x.p.Keep is not null && !x.p.Unread && x.p.A.Zone is null && x.p.B.Zone is null)
                .Select(x => new ReportSuggestion(ReportSuggestion.Pair, x.i, (x.p.Keep == "a" ? x.p.B : x.p.A).Bytes)))
            .OrderByDescending(s => s.Bytes),
    ];
}

/// <summary>One of <see cref="ReportModel.Suggestions"/>: it points at the group or the pair, which the page shows in full.</summary>
/// <param name="Kind"><see cref="Group"/> for an index into FolderGroups, <see cref="Pair"/> for one into FolderPairs.</param>
/// <param name="Bytes">Space that removing every copy of the suggestion frees.</param>
internal sealed record ReportSuggestion(string Kind, int Index, long Bytes)
{
    public const string Group = "group";
    public const string Pair = "pair";
}

/// <summary>What the caller knows beyond the files: the health of each drive, and where the disk report is.</summary>
internal sealed record ReportContext(IReadOnlyDictionary<char, DriveHealth> Drives, string? DiskReport)
{
    public static ReportContext None { get; } = new(new Dictionary<char, DriveHealth>(), null);

    public DriveHealth? HealthOf(string path) =>
        path.Length >= 2 && path[1] == ':' && Drives.TryGetValue(char.ToUpperInvariant(path[0]), out var health) ? health : null;

    public DriveCondition ConditionOf(string path) => HealthOf(path)?.Condition ?? DriveCondition.Unknown;
}

/// <param name="Condition">"good", "warning", "critical" or "unknown".</param>
internal sealed record ReportDriveHealth(string Condition, string Disk, string? Summary);

/// <param name="WastedBytes">Extra copies of user data outside program-managed folders.</param>
/// <param name="ManagedWastedBytes">Extra copies that involve applications, dependencies or .git.</param>
/// <param name="VerifiedBytes">Part of <paramref name="WastedBytes"/> that was compared byte for byte.</param>
/// <param name="GeneratedWastedBytes">Extra copies that a build makes: the rest of the duplicates.</param>
/// <param name="RegenerableBytes">Every file that a build or IDE makes again, duplicated or not, outside program-managed folders.</param>
internal sealed record ReportTotals(
    long Files, long Bytes, long WastedBytes, long ManagedWastedBytes, long VerifiedBytes, long GeneratedWastedBytes, long RegenerableBytes);

/// <param name="Health">What the disk check found about the disk under this volume, or null when it did not run.</param>
internal sealed record ReportVolume(
    string Root, int Disk, bool IsHardDisk, long TotalBytes, long FreeBytes, long ScannedBytes, long DuplicatedBytes, long RecycleBinBytes,
    ReportDriveHealth? Health);

/// <param name="GeneratedBytes">Part of <paramref name="Bytes"/> that a build makes again; never counted as "only here".</param>
internal sealed record ReportFolder(
    string Path, long Bytes, int Files, long BytesOnlyHere, int FilesOnlyHere, DateTime? Newest, string? Zone, long GeneratedBytes, int Id = -1);

/// <param name="NamedFiles">Matches by name and size only.</param>
/// <param name="SampledFiles">Matches by a sample of the content.</param>
/// <param name="Caution">Why to wait before removing a copy, for example every copy is on a failing disk; or null.</param>
internal sealed record ReportFolderGroup(
    IReadOnlyList<ReportFolder> Folders, int Keep, string Reason, long WastedBytes, int NamedFiles, int SampledFiles, string? Caution);

/// <param name="Keep">"a", "b", or null when both sides hold unique files or too little content was read.</param>
/// <param name="Unread">Most of the match rests on names and sizes: the content may differ.</param>
/// <param name="Conflicts">Files that should be copies of each other, but differ in content.</param>
/// <param name="Caution">Why to wait before removing the copy, for example the side to keep is on a failing disk; or null.</param>
internal sealed record ReportFolderPair(
    ReportFolder A, ReportFolder B, string? Keep, string Reason, bool Unread, long SharedBytes, int NamedFiles, int SampledFiles, int Conflicts,
    string? Caution);

/// <param name="Damaged">Files in this folder that do not start as their format requires.</param>
internal sealed record ReportConflictFolder(string Path, int Damaged);

/// <param name="Damaged">Indexes of the folders whose copy is damaged.</param>
internal sealed record ReportConflictFile(string Name, long Size, DateTime? Modified, IReadOnlyList<int> Damaged);

/// <summary>Conflicting files that share the same set of folders.</summary>
internal sealed record ReportConflictGroup(
    IReadOnlyList<ReportConflictFolder> Folders, IReadOnlyList<ReportConflictFile> Files, int FilesTotal, bool Managed);

/// <param name="Origin">null for user data; "cache", "product" or "copy" for a file that a build makes.</param>
internal sealed record ReportFileCopy(string Path, DateTime? Modified, string? Origin);

/// <param name="WastedBytes">Extra copies of user data only. Copies that a build makes are listed but not counted.</param>
/// <param name="InFolderPair">Already explained by a pair of duplicate folders.</param>
internal sealed record ReportFileGroup(
    long Size, bool Verified, long WastedBytes, bool InFolderPair, int UserCopies, int GeneratedCopies, IReadOnlyList<ReportFileCopy> Copies);

internal sealed record ReportSizedFile(string Path, long Size);

/// <summary>The top folder of a tree that a build tool or IDE fills.</summary>
/// <param name="Kind">"cache": everything inside is made again; "output": judged file by file.</param>
/// <param name="Reason">Why the folder was taken for a build folder.</param>
/// <param name="UserBytes">Files a build does not make, such as trained models or photos. They are data.</param>
/// <param name="LargestUserFiles">The biggest of those files, to see at a glance what would be lost.</param>
internal sealed record ReportBuildFolder(
    string Path, string Kind, string Reason, long Bytes, int Files, DateTime? Newest,
    long CacheBytes, long ProductBytes, long CopyBytes, long UserBytes, int UserFiles, IReadOnlyList<ReportSizedFile> LargestUserFiles);

internal sealed record ReportArchive(string Path, long Bytes, string Folder, long FolderBytes);

internal sealed record ReportClone(
    string Path, string Kind, long Bytes, string? Error, string Verdict, string? Branch, string? Commit, DateTimeOffset? Date,
    string? Subject, int Branches, int Modified, int Untracked, int Stashes, int Unpushed, int OnlyHere, int Behind, bool Shallow,
    bool HasRemote, IReadOnlyList<string> Keepsakes, int KeepsakesTotal, int? FilesOnlyHere, string? FetchCommand);

internal sealed record ReportGitGroup(string Name, IReadOnlyList<ReportClone> Clones);

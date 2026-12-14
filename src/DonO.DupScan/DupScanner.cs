// SPDX-License-Identifier: GPL-3.0-or-later

using DonO.DupScan.Analysis;
using DonO.DupScan.Git;
using DonO.DupScan.Hashing;
using DonO.DupScan.Indexing;
using DonO.DupScan.Reporting;

namespace DonO.DupScan;

/// <summary>How the disk under a drive letter is doing, as a disk check judged it.</summary>
public enum DriveCondition
{
    /// <summary>Not checked, or the drive is on no disk the check knows (network, subst).</summary>
    Unknown,
    Good,
    Warning,
    Critical,
}

/// <summary>What a disk check found about the disk under one drive letter. This module reads no device: the caller supplies it.</summary>
/// <param name="Disk">How the report names the disk, for example "Ổ số 2 · TOSHIBA DT01ACA100".</param>
/// <param name="Summary">The main findings in a few words, or null.</param>
public sealed record DriveHealth(DriveCondition Condition, string Disk, string? Summary);

/// <summary>Settings of one run. The run writes only <see cref="Output"/> and the report files; nothing is ever deleted or moved.</summary>
public sealed record DupScanOptions
{
    /// <summary>Folder of the index and of the cache of file hashes, kept for the next run. It is left out of the scan.</summary>
    public required string Output { get; init; }

    /// <summary>
    /// File of the HTML report; the list of every duplicate file goes beside it, same name ending in .csv.
    /// Null: <see cref="DupScanner.ReportFile"/> and <see cref="DupScanner.CsvFile"/> in <see cref="Output"/>.
    /// </summary>
    public string? Report { get; init; }

    /// <summary>Files from this size on are compared by content; smaller ones by name and size only.</summary>
    public long MinFileBytes { get; init; } = 1L << 20;

    /// <summary>Pairs of folders that share less than this are not reported.</summary>
    public long MinFolderBytes { get; init; } = 10L << 20;

    /// <summary>Compare the whole content of every candidate, not only samples. Slow; an interrupted run goes on next time.</summary>
    public bool Verify { get; init; }

    /// <summary>Analyze git clones. Git reads every scanned drive.</summary>
    public bool Git { get; init; } = true;

    /// <summary>Read every drive at once instead of one after another.</summary>
    public bool Parallel { get; init; }

    /// <summary>For <see cref="DupScanner.Report"/>: letters of the drives whose files may be opened again, or null for all. Needs <see cref="Git"/> off.</summary>
    public string? ReadOn { get; init; }

    /// <summary>Health of the disk under each drive letter, keyed by the upper-case letter. Empty when no check ran.</summary>
    /// <remarks>Decides which copy the report suggests to keep, and stops a run that would read a failing disk.</remarks>
    public IReadOnlyDictionary<char, DriveHealth> Drives { get; init; } = new Dictionary<char, DriveHealth>();

    /// <summary>Read drives whose disk is <see cref="DriveCondition.Critical"/> anyway.</summary>
    public bool ReadFailingDisks { get; init; }

    /// <summary>Link from the report to a disk report, relative to the folder of the report and URL-escaped, or null.</summary>
    public string? DiskReport { get; init; }
}

/// <param name="WastedBytes">Extra copies of user data, if each file kept one copy. Excludes applications, libraries, .git and build output.</param>
/// <param name="VerifiedBytes">Part of <paramref name="WastedBytes"/> that was compared byte for byte.</param>
/// <param name="RegenerableBytes">Files that a build or an IDE makes again, duplicated or not.</param>
public sealed record DupScanTotals(long Files, long Bytes, long WastedBytes, long VerifiedBytes, long RegenerableBytes);

/// <summary>Folders that may go, because <see cref="Keep"/> holds everything they hold. A suggestion only: the user decides.</summary>
/// <param name="Bytes">Space that removing every folder in <paramref name="Remove"/> frees.</param>
/// <param name="Verified">Every file was compared byte for byte, not only by samples or by name and size.</param>
/// <param name="Caution">Why to wait before removing anything, or null.</param>
public sealed record DupScanSuggestion(long Bytes, string Keep, IReadOnlyList<string> Remove, string Reason, bool Verified, string? Caution);

/// <param name="Suggestions">Largest first. Program-managed folders (applications, libraries, .git) are left out.</param>
/// <param name="PairsToMerge">Pairs of folders where each side holds files of its own: merge first, then one side may go.</param>
/// <param name="ConflictFiles">Files that should be copies of each other but differ: one of them may be damaged.</param>
public sealed record DupScanResult(
    DupScanTotals Totals,
    IReadOnlyList<DupScanSuggestion> Suggestions,
    int FolderGroups,
    int PairsToMerge,
    int ConflictFiles,
    int GitProjects,
    int BuildFolders,
    string ReportPath,
    string CsvPath);

/// <summary>A run would read drives whose disk is failing. Reading every file can make such a disk fail sooner.</summary>
public sealed class FailingDiskException(IReadOnlyList<char> drives)
    : Exception($"Ổ {string.Join(", ", drives.Select(d => d + ":"))} đang ở mức nguy hiểm.")
{
    public IReadOnlyList<char> Drives { get; } = drives;
}

/// <summary><see cref="DupScanner.Report"/> found no earlier scan in the output folder.</summary>
public sealed class NoScanException(string output) : Exception($"Chưa có lần quét nào trong {output}.")
{
    public string Output { get; } = output;
}

/// <summary>
/// Finds duplicate files, folders and git clones, and writes a report that suggests which copies may go (docs/dupscan).
/// Read-only: files are opened for reading, and only <see cref="DupScanOptions.Output"/> and the report files are written.
/// </summary>
public static class DupScanner
{
    public const string ReportFile = "bao-cao.html";
    public const string CsvFile = "file-trung.csv";

    /// <summary>The tab of the report that lists every suggestion, as the part after # in its address.</summary>
    public const string SuggestionsTab = "goi-y";
    private const string IndexFile = "index.bin";
    private const string HashFile = "hashes.bin";

    /// <summary>Lists <paramref name="paths"/>, compares the candidates and writes the report.</summary>
    public static DupScanResult Scan(IReadOnlyList<string> paths, DupScanOptions options, ProgressLog progress, CancellationToken cancellationToken)
    {
        CheckDrives(paths.Select(Letter), options);
        var output = CreateOutput(options);
        var access = new DiskAccess(options.Parallel);
        var zones = new ZoneClassifier(ZoneClassifier.ReadInstallLocations());
        var index = new IndexBuilder(zones, [output], access, progress).Build(paths, cancellationToken);
        BuildFolders.Mark(index);
        index.Save(Path.Combine(output, IndexFile));
        return Analyze(index, output, access, options, progress, cancellationToken);
    }

    /// <summary>Writes the report again from the last scan in the output folder. Opens only the files whose content is not known yet.</summary>
    public static DupScanResult Report(DupScanOptions options, ProgressLog progress, CancellationToken cancellationToken)
    {
        var output = Path.GetFullPath(options.Output);
        var path = Path.Combine(output, IndexFile);
        if (!File.Exists(path))
        {
            throw new NoScanException(output);
        }

        var index = FileIndex.Load(path);
        var roots = index.Roots.Select(Letter).ToList();
        CheckDrives(options.ReadOn is { } readOn && !options.Git ? roots.Where(r => readOn.Contains(r, StringComparison.OrdinalIgnoreCase)) : roots, options);
        new ZoneClassifier(ZoneClassifier.ReadInstallLocations()).Reclassify(index);
        BuildFolders.Mark(index);
        progress.Write($"Dùng lại chỉ mục quét lúc {index.CreatedUtc.ToLocalTime():dd/MM/yyyy HH:mm}.");
        return Analyze(index, output, new DiskAccess(options.Parallel, options.ReadOn), options, progress, cancellationToken);
    }

    /// <summary>Compares two folders by the content of every file: which files one side has and the other lacks. The check to run before removing a copy.</summary>
    public static Comparison Compare(string a, string b, DupScanOptions options, ProgressLog progress, CancellationToken cancellationToken)
    {
        CheckDrives([Letter(a), Letter(b)], options);
        var output = CreateOutput(options);
        using var cache = new HashCache(Path.Combine(output, HashFile));
        return FolderComparer.Compare(a, b, cache, new DiskAccess(options.Parallel), progress, cancellationToken);
    }

    private static char Letter(string path) => char.ToUpperInvariant(Path.GetFullPath(path)[0]);

    private static string CreateOutput(DupScanOptions options)
    {
        var output = Path.GetFullPath(options.Output);
        Directory.CreateDirectory(output);
        return output;
    }

    private static void CheckDrives(IEnumerable<char> letters, DupScanOptions options)
    {
        if (options.ReadFailingDisks)
        {
            return;
        }

        var failing = letters.Distinct()
            .Where(l => options.Drives.TryGetValue(l, out var health) && health.Condition == DriveCondition.Critical)
            .Order()
            .ToList();
        if (failing.Count > 0)
        {
            throw new FailingDiskException(failing);
        }
    }

    private static DupScanResult Analyze(
        FileIndex index, string output, DiskAccess access, DupScanOptions options, ProgressLog progress, CancellationToken cancellationToken)
    {
        using var cache = new HashCache(Path.Combine(output, HashFile));
        var finder = new DuplicateFinder(index, cache, access, progress);
        var duplicates = finder.Find(options.MinFileBytes, options.Verify, cancellationToken);
        var origins = GeneratedFiles.Classify(index, duplicates);

        progress.Write("Tìm các thư mục trùng nhau...");
        var tree = new FolderTree(index);
        var folders = new FolderAnalyzer(index, tree, duplicates, origins);
        var pairs = folders.Analyze(options.MinFolderBytes);
        var conflicts = new ConflictFinder(index, cache, finder.Scheduler, access).Find(options.MinFileBytes);
        var git = options.Git ? AnalyzeGit(index, tree, access, progress, cancellationToken) : null;
        foreach (var group in git ?? [])
        {
            foreach (var clone in group.Clones.Where(c => c != group.Keeper && c.IsIndependent))
            {
                clone.FilesOnlyHere = folders.Measure(clone.Dir, group.Keeper.Dir).A.FilesOnlyHere;
            }
        }

        progress.Write("Xuất báo cáo...");
        var (report, csv) = ReportFiles(options, output);
        var context = new ReportContext(options.Drives, options.DiskReport);
        var model = ReportBuilder.Build(index, tree, duplicates, origins, pairs, conflicts, git, finder.Errors, options.MinFileBytes, context)
            with { CsvFile = Path.GetFileName(csv) };
        Directory.CreateDirectory(Path.GetDirectoryName(report)!);
        ReportWriter.WriteHtml(model, report);
        ReportWriter.WriteCsv(index, duplicates, origins, csv);
        return Summarize(model, report, csv);
    }

    internal static (string Html, string Csv) ReportFiles(DupScanOptions options, string output)
    {
        if (options.Report is null)
        {
            return (Path.Combine(output, ReportFile), Path.Combine(output, CsvFile));
        }

        var html = Path.GetFullPath(options.Report);
        var csv = Path.ChangeExtension(html, ".csv");
        return (html, string.Equals(csv, html, StringComparison.OrdinalIgnoreCase) ? html + ".csv" : csv);
    }

    private static List<GitGroup>? AnalyzeGit(
        FileIndex index, FolderTree tree, DiskAccess access, ProgressLog progress, CancellationToken cancellationToken)
    {
        if (GitRunner.IsAvailable())
        {
            return new GitAnalyzer(access, progress).Analyze(index, tree.TotalBytes, cancellationToken);
        }

        progress.Write("Không tìm thấy git trong PATH: bỏ qua phần git.");
        return null;
    }

    internal static DupScanResult Summarize(ReportModel model, string report, string csv)
    {
        DupScanSuggestion Suggest(ReportSuggestion s)
        {
            if (s.Kind == ReportSuggestion.Group)
            {
                var g = model.FolderGroups[s.Index];
                return new DupScanSuggestion(
                    s.Bytes, g.Folders[g.Keep].Path, g.Folders.Where((_, i) => i != g.Keep).Select(f => f.Path).ToList(),
                    g.Reason, g.NamedFiles + g.SampledFiles == 0, g.Caution);
            }

            var p = model.FolderPairs[s.Index];
            var (keep, copy) = p.Keep == "a" ? (p.A, p.B) : (p.B, p.A);
            return new DupScanSuggestion(s.Bytes, keep.Path, [copy.Path], p.Reason, p.NamedFiles + p.SampledFiles == 0, p.Caution);
        }

        var t = model.Totals;
        return new DupScanResult(
            new DupScanTotals(t.Files, t.Bytes, t.WastedBytes, t.VerifiedBytes, t.RegenerableBytes),
            model.Suggestions.Select(Suggest).ToList(),
            model.FolderGroups.Count,
            model.FolderPairs.Count(p => p.Keep is null && !p.Unread),
            model.Conflicts.Sum(g => g.FilesTotal),
            model.GitGroups.Count(g => g.Clones.Count(c => c.Kind != "linked") > 1),
            model.BuildFoldersTotal,
            report,
            csv);
    }
}

// SPDX-License-Identifier: GPL-3.0-or-later

using System.Globalization;
using DonO.Core;
using DonO.Core.Disks;
using DonO.DupScan;
using DonO.Native;

namespace DonO.Workflows;

/// <summary>
/// The disk check as both front-ends run it (docs/disks/DISK-HEALTH.md): what to tell after it, and the health of each
/// drive letter that the duplicate scan needs before it reads anything (docs/dupscan/DUPES.md §4.3).
/// </summary>
public static class DiskCheck
{
    /// <summary>Start of the name of a disk report in a folder: o-dia_2026-12-13_14-30-05.html.</summary>
    public const string ReportKind = "o-dia";

    /// <summary>What to tell after the result: disks named but not found, then the history (<see cref="HistoryNotes"/>).</summary>
    public static IReadOnlyList<(bool Warning, string Text)> Notes(DiskHealthReport report, bool save) =>
        [
            .. report.NotFound.IsEmpty ? [] : new[]
            {
                (true, $"Không thấy {DiskText.Names(report.NotFound)} trong máy: chữ ổ chưa dùng, ổ mạng, ổ chưa sẵn sàng, hoặc không có ổ số đó. " +
                    "Báo cáo chỉ gồm các ổ còn lại."),
            },
            .. HistoryNotes(report, save),
        ];

    /// <summary>
    /// Where the history is, and what could not be done with it: a warning, then the details and what to do.
    /// A history that could not be read or written is not an error: the check ran, the report is written.
    /// </summary>
    public static IReadOnlyList<(bool Warning, string Text)> HistoryNotes(DiskHealthReport report, bool save)
    {
        var notes = new List<(bool, string)>();
        var path = report.HistoryPath;
        if (report.HistoryReadProblem is { } read)
        {
            notes.Add((true, $"Không đọc được lịch sử ổ {path}: {FileProblemText.Reason(read)}. Lần này chỉ so được với lịch sử CrystalDiskInfo (nếu có), " +
                "nên có thể bỏ sót thay đổi của bộ đếm kể từ lần chạy trước." +
                (save ? " Lần đọc này cũng chưa được lưu: Dọn Ổ không ghi thêm vào file mà nó không đọc được." : string.Empty)));
        }
        else if (report.HistoryWriteProblem is { } write)
        {
            notes.Add((true, $"Lần đọc này chưa được lưu vào lịch sử ổ {path}: {FileProblemText.Reason(write)}. Kết quả lần này vẫn đầy đủ."));
        }

        if ((report.HistoryReadProblem ?? report.HistoryWriteProblem) is { } problem)
        {
            notes.AddRange(FileProblemText.Advice(problem).Select(line => (false, line)));
        }
        else if (path is not null)
        {
            notes.Add((false, save ? $"Lịch sử ổ: {path}" : $"Lịch sử ổ: {path} (lần này không lưu)"));
        }

        return notes;
    }

    /// <summary>
    /// The same check as <c>dono-cli disks</c>, without saving, before the duplicate scan reads anything: device queries
    /// and Windows logs only. Returns the health of each drive letter, and whether the disk report was written.
    /// A check that cannot run leaves the drives unknown: the suggestions then rest on free space alone.
    /// </summary>
    /// <param name="disks">The drives about to be read: only their disks are asked for SMART. Empty for every disk.</param>
    /// <param name="historyPath">The history of <c>disks</c> to compare with, read only; null for its default file.</param>
    /// <param name="diskReport">Where to write the disk report, or null for none.</param>
    /// <param name="devices">Device answers read by an elevated helper, or null to read them here.</param>
    public static (IReadOnlyDictionary<char, DriveHealth> Drives, bool Written) BeforeReading(
        DiskSelection disks, string? historyPath, string? diskReport, ProgressLog progress, IReadOnlyList<PhysicalDiskData>? devices = null)
    {
        progress.Write("Kiểm tra tình trạng ổ (SMART, nhật ký Windows; không đọc dữ liệu)...");
        DiskHealthReport report;
        try
        {
            report = DiskHealthCheck.Run(new DiskHealthOptions(Save: false, HistoryPath: historyPath, Disks: disks, Devices: devices));
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            progress.Write($"Không kiểm tra được tình trạng ổ ({e.Message}). Gợi ý chỉ dựa vào chỗ trống trên ổ.");
            return (new Dictionary<char, DriveHealth>(), false);
        }

        // Without the history the check still reads every disk now; only a rise of a counter since the last run may be missed.
        if (report.HistoryReadProblem is { } problem)
        {
            progress.Write($"! Không đọc được lịch sử ổ {report.HistoryPath}: {FileProblemText.Reason(problem)}. " +
                "Vẫn kiểm tra ổ bằng lần đọc này, chỉ không so được với các lần trước.");
        }

        var drives = Drives(report);
        if (diskReport is null)
        {
            return (drives, false);
        }

        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(diskReport)!);
            DiskHtmlReport.Write(report, diskReport);
            return (drives, true);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            progress.Write($"Không ghi được báo cáo ổ đĩa ({FileProblemText.Reason(FileProblem.From(e))}).");
            return (drives, false);
        }
    }

    /// <summary>The health of each drive letter, keyed by the upper-case letter.</summary>
    public static IReadOnlyDictionary<char, DriveHealth> Drives(DiskHealthReport report)
    {
        var drives = new Dictionary<char, DriveHealth>();
        foreach (var health in report.Disks)
        {
            foreach (var volume in health.Disk.Volumes)
            {
                if (volume.Letter is [var letter, ..] && char.IsAsciiLetter(letter))
                {
                    drives[char.ToUpperInvariant(letter)] = ToDriveHealth(health);
                }
            }
        }

        return drives;
    }

    /// <summary>A disk as the duplicate scan sees it: its condition, a short name, and its main findings.</summary>
    public static DriveHealth ToDriveHealth(DiskHealth health)
    {
        var disk = health.Disk;
        var name = disk.Bus == StorageBus.Spaces
            ? $"Ổ số {disk.Number.ToString(CultureInfo.InvariantCulture)} · nhóm ổ Storage Spaces"
            : string.IsNullOrWhiteSpace(disk.Model)
            ? $"Ổ số {disk.Number.ToString(CultureInfo.InvariantCulture)}"
            : $"Ổ số {disk.Number.ToString(CultureInfo.InvariantCulture)} · {disk.Model}";
        var findings = health.Findings
            .Where(f => f.Severity != Severity.Info)
            .OrderByDescending(f => f.Severity)
            .Select(DiskText.Title)
            .Distinct()
            .Take(3)
            .ToList();
        var condition = health.Level switch
        {
            HealthLevel.Critical => DriveCondition.Critical,
            HealthLevel.Warning => DriveCondition.Warning,
            _ => DriveCondition.Good,
        };
        return new DriveHealth(condition, name, findings.Count > 0 ? string.Join(", ", findings) : null);
    }
}

/// <summary>What the duplicate commands share between the front-ends (docs/dupscan/DUPES.md §5).</summary>
public static class Duplicates
{
    /// <summary>Start of the name of a duplicate report in a folder: trung-lap_2026-12-13_14-30-05.html, and .csv beside it.</summary>
    public const string ReportKind = "trung-lap";

    /// <summary>Start of the name of a list of files found on one side only, saved by a comparison.</summary>
    public const string CompareKind = "so-sanh";

    /// <summary>Every fixed drive that is ready, as "C:\": what a scan reads when no folder is named.</summary>
    public static string[] EveryDrive() =>
        [.. DriveInfo.GetDrives().Where(d => d.DriveType == DriveType.Fixed && d.IsReady).Select(d => d.RootDirectory.FullName)];

    /// <summary>The upper-case drive letter of a path.</summary>
    public static char Letter(string path) => char.ToUpperInvariant(Path.GetFullPath(path)[0]);

    /// <summary>
    /// The newest duplicate report in <paramref name="folder"/>, to see again after the program was closed; null when there is
    /// none or the folder cannot be read. The time in the names sorts them.
    /// </summary>
    public static string? LatestReport(string folder)
    {
        try
        {
            return Directory.Exists(folder)
                ? Directory.EnumerateFiles(folder, ReportKind + "_*.html").Max(StringComparer.OrdinalIgnoreCase)
                : null;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException)
        {
            return null;
        }
    }

    /// <summary>
    /// The folders to scan when none is named: every fixed drive, except those whose disk is failing unless
    /// <paramref name="readFailing"/>. A drive left out is not refused: the scan goes on without it.
    /// </summary>
    public static (IReadOnlyList<string> Paths, IReadOnlyList<char> Failing) EveryDrive(IReadOnlyDictionary<char, DriveHealth> drives, bool readFailing)
    {
        var every = EveryDrive();
        var failing = readFailing ? [] : every
            .Where(p => drives.TryGetValue(Letter(p), out var health) && health.Condition == DriveCondition.Critical).ToList();
        return ([.. every.Except(failing)], [.. failing.Select(Letter)]);
    }
}

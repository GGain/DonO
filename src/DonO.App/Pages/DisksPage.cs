// SPDX-License-Identifier: GPL-3.0-or-later

using System.Collections.ObjectModel;
using System.Globalization;
using System.IO;
using DonO.App.Infrastructure;
using DonO.Core;
using DonO.Core.Disks;
using DonO.Workflows;

namespace DonO.App.Pages;

/// <summary>A drive letter the user may tick.</summary>
public sealed class DriveChoice(char letter, string detail) : Observable
{
    private bool _isChecked;

    public char Letter { get; } = letter;

    public string Name => $"{Letter}:";

    /// <summary>Its label and size, as Windows tells them.</summary>
    public string Detail { get; } = detail;

    public bool IsChecked
    {
        get => _isChecked;
        set => Set(ref _isChecked, value);
    }

    public override string ToString() => $"{Name} {Detail}";

    /// <summary>The fixed and removable drives that are ready, with their label and size. Asks Windows only; reads no data.</summary>
    public static IReadOnlyList<DriveChoice> OnThisComputer()
    {
        var drives = new List<DriveChoice>();
        foreach (var drive in DriveInfo.GetDrives())
        {
            try
            {
                if (drive.DriveType is not (DriveType.Fixed or DriveType.Removable) || !drive.IsReady)
                {
                    continue;
                }

                var label = drive.VolumeLabel is { Length: > 0 } name ? name + " · " : string.Empty;
                drives.Add(new DriveChoice(char.ToUpperInvariant(drive.Name[0]), label + DiskText.Size(drive.TotalSize)));
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                // A drive that stops answering is left out of the list; it can still be named by its number.
            }
        }

        return drives;
    }
}

/// <summary>One disk in the result.</summary>
public sealed record DiskRow(
    int Number, string Letters, string Model, string Kind, string Size, string Temperature, string Hours, HealthLevel Level, string? Summary)
{
    public string Title => Letters.Length > 0 ? $"Ổ số {Number} · {Letters}" : $"Ổ số {Number}";

    public string LevelText => DiskText.Level(Level);

    public override string ToString() => Summary is null ? $"{Title}: {LevelText}" : $"{Title}: {LevelText}, {Summary}";
}

/// <summary>
/// The disk check (docs/disks/DISK-HEALTH.md), as <c>dono-cli disks</c> runs it: which disks, how many days of the logs,
/// whether to keep the reading in the history, and where the report goes. Device queries and Windows logs only.
/// </summary>
public sealed class DisksPage : RunPage
{
    private bool _allDisks = true;
    private string _numbers = string.Empty;
    private string _days = "30";
    private bool _save = true;
    private string _history = DiskHistoryStore.DefaultPath;
    private bool _keepReport = true;
    private string _reportFolder = ProductInfo.ReportsDirectory;
    private string? _verdict;
    private HealthLevel _worst;
    private string? _readAt;

    private readonly Func<IReadOnlyList<DriveChoice>> _listDrives;
    private ObservableCollection<DriveChoice>? _drives;

    /// <param name="listDrives">Lists the drive letters to offer; the drives of this computer when null.</param>
    public DisksPage(Func<IReadOnlyList<DriveChoice>>? listDrives = null)
    {
        _listDrives = listDrives ?? DriveChoice.OnThisComputer;
        RefreshDrives = new Command(() =>
        {
            var ticked = Drives.Where(d => d.IsChecked).Select(d => d.Letter).ToHashSet();
            Drives.Clear();
            foreach (var drive in _listDrives())
            {
                drive.IsChecked = ticked.Contains(drive.Letter);
                Drives.Add(drive);
            }
        });
        BrowseHistory = new Command(() => History = PickFile("Chọn file lịch sử ổ đĩa", History, "Lịch sử ổ (*.jsonl)|*.jsonl|Mọi file|*.*") ?? History);
        BrowseReportFolder = new Command(() => ReportFolder = PickFolder("Chọn thư mục ghi báo cáo", ReportFolder) ?? ReportFolder);
        DefaultHistory = new Command(() => History = DiskHistoryStore.DefaultPath);
    }

    /// <summary>The drive letters to tick, asked of Windows when the screen first needs them.</summary>
    public ObservableCollection<DriveChoice> Drives => _drives ??= [.. _listDrives()];

    public ObservableCollection<DiskRow> Disks { get; } = [];

    /// <summary>Findings about the whole computer, such as sudden shutdowns.</summary>
    public ObservableCollection<Note> MachineFindings { get; } = [];

    public Command RefreshDrives { get; }

    public Command BrowseHistory { get; }

    public Command DefaultHistory { get; }

    public Command BrowseReportFolder { get; }

    /// <summary>Every disk of the computer, with or without a drive letter.</summary>
    public bool AllDisks
    {
        get => _allDisks;
        set => Set(ref _allDisks, value);
    }

    /// <summary>Disk numbers typed by the user, for disks without a letter: "3 5".</summary>
    public string Numbers
    {
        get => _numbers;
        set => Set(ref _numbers, value);
    }

    public string Days
    {
        get => _days;
        set => Set(ref _days, value);
    }

    /// <summary>Keep this reading in the history, so that the next check sees what changed (the opposite of --no-save).</summary>
    public bool Save
    {
        get => _save;
        set => Set(ref _save, value);
    }

    public string History
    {
        get => _history;
        set => Set(ref _history, value);
    }

    /// <summary>Keep the report as a file in <see cref="ReportFolder"/>; otherwise it is only shown, then deleted.</summary>
    public bool KeepReport
    {
        get => _keepReport;
        set => Set(ref _keepReport, value);
    }

    /// <summary>A folder, or a file ending in .html.</summary>
    public string ReportFolder
    {
        get => _reportFolder;
        set => Set(ref _reportFolder, value);
    }

    public string? Verdict
    {
        get => _verdict;
        private set => Set(ref _verdict, value);
    }

    public HealthLevel Worst
    {
        get => _worst;
        private set => Set(ref _worst, value);
    }

    /// <summary>"Đọc lúc 14:30 13/12/2026, xét 30 ngày gần nhất".</summary>
    public string? ReadAt
    {
        get => _readAt;
        private set => Set(ref _readAt, value);
    }

    protected override string CancelledText => "Đã hủy. Lần đọc này chưa được lưu vào lịch sử ổ.";

    /// <summary>The disks the user chose, or why the choice cannot be used.</summary>
    internal (DiskSelection? Selection, string? Error) Choice()
    {
        if (AllDisks)
        {
            return (DiskSelection.None, null);
        }

        var items = Drives.Where(d => d.IsChecked).Select(d => d.Name)
            .Concat(Numbers.Split([' ', ',', ';'], StringSplitOptions.RemoveEmptyEntries))
            .ToList();
        if (items.Count == 0)
        {
            return (null, "Chọn ít nhất một ổ, hoặc chọn \"Mọi ổ trong máy\".");
        }

        return DiskSelection.TryParse(items, out var selection, out var invalid)
            ? (selection, null)
            : (null, $"Không hiểu số ổ \"{invalid}\". Ghi số ổ như 3 hoặc 3 5; số ổ có trong báo cáo của lần kiểm tra mọi ổ.");
    }

    /// <summary>The number of days, or null when it is not a whole number from 1 to 3650.</summary>
    internal int? DayCount() =>
        int.TryParse(Days.Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out var days) && days is >= 1 and <= 3650 ? days : null;

    protected override void Reset()
    {
        base.Reset();
        Disks.Clear();
        MachineFindings.Clear();
        Verdict = null;
        ReadAt = null;
    }

    protected override async Task RunAsync(CancellationToken cancellationToken)
    {
        var (selection, choiceError) = Choice();
        if (selection is null)
        {
            Note(NoteKind.Error, choiceError!);
            return;
        }

        if (DayCount() is not { } days)
        {
            Note(NoteKind.Error, "Số ngày xét phải là số nguyên từ 1 đến 3650.");
            return;
        }

        var history = FullPath(History, "File lịch sử");
        if (history is null && !string.IsNullOrWhiteSpace(History))
        {
            return;
        }

        // The place of the report is checked first: a wrong path stops before the history is written.
        string report;
        if (KeepReport)
        {
            try
            {
                var target = ReportTarget.Resolve(string.IsNullOrWhiteSpace(ReportFolder) ? null : ReportFolder.Trim(), DateTimeOffset.Now);
                Directory.CreateDirectory(target.Folder);
                report = target.Main(DiskCheck.ReportKind, ".html");
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
            {
                Problem($"Không dùng được chỗ ghi báo cáo {ReportFolder}", e);
                return;
            }
        }
        else
        {
            report = TemporaryReports.NewFile(DiskCheck.ReportKind);
        }

        var devices = await ElevatedDevicesAsync(selection, cancellationToken);
        Status = "Đang đọc thông tin ổ và nhật ký của Windows...";
        DiskHealthReport result;
        try
        {
            result = await Task.Run(
                () => DiskHealthCheck.Run(new DiskHealthOptions(days, history, Save, Disks: selection, Devices: devices), cancellationToken),
                cancellationToken);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            Problem("Không kiểm tra được ổ đĩa", e);
            return;
        }

        if (!result.Selection.IsEmpty && result.Disks.Count == 0)
        {
            Note(NoteKind.Error, $"Không thấy ổ nào trong số đã chọn: {DiskText.Names(result.Selection)}. Chọn \"Mọi ổ trong máy\" để xem mọi ổ, với chữ ổ và số ổ của chúng.");
            return;
        }

        Show(result);
        foreach (var (warning, text) in DiskCheck.Notes(result, Save))
        {
            Note(warning ? NoteKind.Warning : NoteKind.Info, text);
        }

        try
        {
            await Task.Run(() => DiskHtmlReport.Write(result, report), CancellationToken.None);
            ReportKept = KeepReport;
            ReportPath = report;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            Problem($"Không ghi được báo cáo {report}", e);
        }
    }

    private void Show(DiskHealthReport report)
    {
        var vietnamese = CultureInfo.GetCultureInfo("vi-VN");
        var members = report.Pools.SelectMany(p => p.Pool.MemberNumbers).ToHashSet();
        foreach (var health in report.Disks.OrderBy(h => h.Disk.Number))
        {
            var disk = health.Disk;
            var counters = health.Latest?.Counters;
            Disks.Add(new DiskRow(
                disk.Number,
                members.Contains(disk.Number) ? "(nhóm ổ)" : string.Join(" ", disk.Volumes.Select(v => v.Letter)),
                disk.Model,
                DiskText.Kind(disk),
                DiskText.Size(disk.SizeBytes),
                counters?.TemperatureC is { } celsius ? $"{celsius}°C" : "–",
                counters?.PowerOnHours is { } hours ? hours.ToString("N0", vietnamese) + " giờ" : "–",
                health.Level,
                DiskCheck.ToDriveHealth(health).Summary));
        }

        foreach (var finding in report.MachineFindings)
        {
            MachineFindings.Add(Finding(finding));
        }

        // A pool's disks have no drive letter but hold the data of its virtual disks (docs/disks/DISK-HEALTH.md §10).
        string LettersOf(int number) => string.Join(" ", report.Disks.FirstOrDefault(h => h.Disk.Number == number)?.Disk.Volumes.Select(v => v.Letter) ?? []);
        foreach (var pool in report.Pools)
        {
            var level = report.Disks.Where(h => pool.Pool.SpaceNumbers.Contains(h.Disk.Number)).Select(h => h.Level).Append(pool.Level).Max();
            Note(level switch { HealthLevel.Critical => NoteKind.Error, HealthLevel.Warning => NoteKind.Warning, _ => NoteKind.Info },
                $"{DiskText.Pool(pool, LettersOf)} Các ổ của nhóm không có chữ ổ nhưng đang chứa dữ liệu của ổ ảo: đừng format, chia phân vùng hay xoá chúng.");
        }

        Worst = report.Disks.Select(h => h.Level).DefaultIfEmpty(HealthLevel.Good).Max();
        Verdict = DiskText.Verdict(report);
        ReadAt = $"Đọc lúc {DiskText.Time(report.Now)}, xét {(report.Now - report.Since).Days} ngày gần nhất. {DiskText.ReadOnlyNote}";
    }

    private static Note Finding(DiskFinding finding) => new(
        finding.Severity switch
        {
            Severity.Critical => NoteKind.Error,
            Severity.Warning => NoteKind.Warning,
            _ => NoteKind.Info,
        },
        DiskText.Describe(finding));
}

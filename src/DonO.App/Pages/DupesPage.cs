// SPDX-License-Identifier: GPL-3.0-or-later

using System.Collections.ObjectModel;
using System.Globalization;
using System.IO;
using DonO.App.Infrastructure;
using DonO.Core;
using DonO.Core.Disks;
using DonO.DupScan;
using DonO.DupScan.Analysis;
using DonO.Workflows;

namespace DonO.App.Pages;

/// <summary>The three duplicate tasks of <c>dono-cli dupes</c>.</summary>
public enum DupesMode
{
    /// <summary>Read the drives or folders, then write the report.</summary>
    Scan,

    /// <summary>Write the report again from the last scan.</summary>
    Report,

    /// <summary>Compare two folders byte for byte.</summary>
    Compare,
}

/// <summary>
/// Duplicate files, folders and git clones (docs/dupscan/DUPES.md), as <c>dono-cli dupes</c> runs them. The disks are
/// checked first and a failing disk is not read unless the user says so. Nothing is ever deleted: the report suggests.
/// The suggestions are read in the report, which stays on disk: the window shows the newest one again after a restart.
/// </summary>
public sealed class DupesPage : RunPage
{
    private const int MaxOnlyHere = 40;
    private static readonly CultureInfo Vietnamese = CultureInfo.GetCultureInfo("vi-VN");

    private DupesMode _mode;
    private string _minSize = "1MB";
    private string _minFolder = "10MB";
    private bool _verify;
    private bool _git = true;
    private string _readOn = string.Empty;
    private string _reportFolder = ProductInfo.ReportsDirectory;
    public static string DefaultCache => Path.Combine(ProductInfo.UserDataDirectory, "dupes");
    private static string CachePreference => Path.Combine(ProductInfo.UserDataDirectory, "dupes-location.txt");
    private string _cache = DefaultCache;

    private void RememberCache(string path)
    {
        Cache = path;
        try
        {
            if (path.Equals(DefaultCache, StringComparison.OrdinalIgnoreCase))
            {
                if (File.Exists(CachePreference)) File.Delete(CachePreference);
                return;
            }
            Directory.CreateDirectory(ProductInfo.UserDataDirectory);
            File.WriteAllText(CachePreference, path);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            Note(NoteKind.Warning, $"Không thể ghi nhớ thư mục chỉ mục. {e.Message}");
        }
    }
    private bool _parallel;
    private bool _diskCheck = true;
    private string _diskHistory = DiskHistoryStore.DefaultPath;
    private bool _readFailing;
    private string _a = string.Empty;
    private string _b = string.Empty;
    private bool _saveList;
    private string _saveFolder = ProductInfo.ReportsDirectory;
    private string? _summary;
    private string? _detail;
    private bool _lastReportShown;

    public DupesPage()
        : this(Duplicates.LatestReport(ProductInfo.ReportsDirectory))
    {
    }

    /// <param name="lastReport">The newest duplicate report of an earlier run, or null.</param>
    internal DupesPage(string? lastReport)
    {
        try
        {
            if (File.Exists(CachePreference) && File.ReadAllText(CachePreference).Trim() is { Length: > 0 } saved &&
                Path.IsPathFullyQualified(saved)) _cache = saved;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { _cache = DefaultCache; }
        ResetCache = new Command(() => Cache = DefaultCache);
        LastReport = lastReport;
        _lastReportShown = lastReport is not null;
        ShowLastReport = new Command(ShowEarlierReport, () => !IsRunning && LastReport is not null);
        AddFiles = new Command(() =>
        {
            var picker = new Microsoft.Win32.OpenFileDialog { Multiselect = true, Title = "Chọn tệp cần quét" };
            if (picker.ShowDialog() == true)
                foreach (var path in picker.FileNames)
                    if (!Folders.Contains(path, StringComparer.OrdinalIgnoreCase)) Folders.Add(path);
        });
        PickRules = new Command(() => RulesFile = PickFile("Quy tắc quét", RulesFile, "Văn bản|*.txt|Mọi tệp|*.*") ?? RulesFile);
        AddFolder = new Command(() =>
        {
            if (PickFolder("Chọn ổ hoặc thư mục cần quét", null) is { } folder && !Folders.Contains(folder, StringComparer.OrdinalIgnoreCase))
            {
                Folders.Add(folder);
            }
        });
        RemoveFolder = new Command<string>(folder => Folders.Remove(folder));
        PickA = new Command(() => A = PickFolder("Chọn thư mục thứ nhất", A) ?? A);
        PickB = new Command(() => B = PickFolder("Chọn thư mục thứ hai", B) ?? B);
        PickReportFolder = new Command(() => ReportFolder = PickFolder("Chọn thư mục ghi báo cáo", ReportFolder) ?? ReportFolder);
        PickSaveFolder = new Command(() => SaveFolder = PickFolder("Chọn thư mục ghi danh sách", SaveFolder) ?? SaveFolder);
        PickCache = new Command(() => Cache = PickFolder("Chọn thư mục lưu chỉ mục", Cache) ?? Cache);
        PickDiskHistory = new Command(() => DiskHistory = PickFile("Chọn file lịch sử ổ đĩa", DiskHistory, "Lịch sử ổ (*.jsonl)|*.jsonl|Mọi file|*.*") ?? DiskHistory);
    }

    /// <summary>The drives or folders to scan; none for every fixed drive.</summary>
    public ObservableCollection<string> Folders { get; } = [];

    /// <summary>For a comparison: the files found on one side only, a side at a time.</summary>
    public ObservableCollection<string> OnlyOneSide { get; } = [];

    /// <summary>The newest duplicate report written before the window opened, or null.</summary>
    public string? LastReport { get; }

    /// <summary>When <see cref="LastReport"/> was written, to tell which run it is.</summary>
    public string? LastReportText => LastReport is null ? null : $"Lần quét trước: {WrittenAt(LastReport)}";

    /// <summary>Offer the earlier report until something else fills the screen.</summary>
    public bool LastReportShown { get => _lastReportShown; private set => Set(ref _lastReportShown, value); }

    public Command ShowLastReport { get; }

    public Command AddFiles { get; }
    public Command PickRules { get; }
    private string _rulesFile = "";
    public string RulesFile { get => _rulesFile; set => Set(ref _rulesFile, value); }
    public bool SnapshotOnly { get; set; }
    public AnalysisSession? Analysis { get; private set; }
    public Command AddFolder { get; }

    public Command<string> RemoveFolder { get; }

    public Command PickA { get; }

    public Command PickB { get; }

    public Command PickReportFolder { get; }

    public Command PickSaveFolder { get; }

    public Command ResetCache { get; }
    public Command PickCache { get; }

    public Command PickDiskHistory { get; }

    public DupesMode Mode
    {
        get => _mode;
        set
        {
            if (Set(ref _mode, value))
            {
                Changed(nameof(IsScan));
                Changed(nameof(IsReport));
                Changed(nameof(IsCompare));
                Changed(nameof(IsAnalysis));
                Changed(nameof(RunText));
            }
        }
    }

    public bool IsScan
    {
        get => Mode == DupesMode.Scan;
        set => Mode = value ? DupesMode.Scan : Mode;
    }

    public bool IsReport
    {
        get => Mode == DupesMode.Report;
        set => Mode = value ? DupesMode.Report : Mode;
    }

    public bool IsCompare
    {
        get => Mode == DupesMode.Compare;
        set => Mode = value ? DupesMode.Compare : Mode;
    }

    /// <summary>Scan and report share the options of the analysis.</summary>
    public bool IsAnalysis => Mode != DupesMode.Compare;

    public string RunText => Mode switch
    {
        DupesMode.Report => "Xuất báo cáo",
        DupesMode.Compare => "So sánh",
        _ => "Quét",
    };

    public string MinSize { get => _minSize; set => Set(ref _minSize, value); }

    public string MinFolder { get => _minFolder; set => Set(ref _minFolder, value); }

    public bool Verify { get => _verify; set => Set(ref _verify, value); }

    /// <summary>Analyze git clones (the opposite of --no-git). Git reads every scanned drive.</summary>
    public bool Git { get => _git; set => Set(ref _git, value); }

    /// <summary>For the report again: only open files on these drives, as "DE". Needs <see cref="Git"/> off.</summary>
    public string ReadOn { get => _readOn; set => Set(ref _readOn, value); }

    public string ReportFolder { get => _reportFolder; set => Set(ref _reportFolder, value); }

    /// <summary>Folder of the index and the hash cache (--out).</summary>
    public string Cache
    {
        get => _cache;
        set { if (Set(ref _cache, value)) Changed(nameof(EffectiveCache)); }
    }

    public string EffectiveCache => string.IsNullOrWhiteSpace(Cache) ? DefaultCache : Cache.Trim();

    public bool Parallel { get => _parallel; set => Set(ref _parallel, value); }

    /// <summary>Check the disks before reading (the opposite of --no-disk-check).</summary>
    public bool DiskCheck { get => _diskCheck; set => Set(ref _diskCheck, value); }

    public string DiskHistory { get => _diskHistory; set => Set(ref _diskHistory, value); }

    /// <summary>Read drives whose disk is failing anyway (--read-failing-disks).</summary>
    public bool ReadFailing { get => _readFailing; set => Set(ref _readFailing, value); }

    public string A { get => _a; set => Set(ref _a, value); }

    public string B { get => _b; set => Set(ref _b, value); }

    /// <summary>Write the files found on one side only to a text file (--save).</summary>
    public bool SaveList { get => _saveList; set => Set(ref _saveList, value); }

    public string SaveFolder { get => _saveFolder; set => Set(ref _saveFolder, value); }

    /// <summary>The headline of the result.</summary>
    public string? Summary { get => _summary; private set => Set(ref _summary, value); }

    /// <summary>The lines under the headline.</summary>
    public string? Detail { get => _detail; private set => Set(ref _detail, value); }

    protected override string CancelledText => "Đã hủy. Phần nội dung đã so được giữ lại cho lần chạy sau.";

    /// <summary>The sizes typed by the user, or the reason they cannot be used.</summary>
    internal (long MinFile, long MinFolder, string? Error) Sizes() =>
        Format.TryParseBytes(MinSize.Trim(), out var file) && file >= 1 && Format.TryParseBytes(MinFolder.Trim(), out var folder) && folder >= 1
            ? (file, folder, null)
            : (0, 0, "Kích thước không hợp lệ. Ví dụ đúng: 500KB, 1MB, 2GB.");

    /// <summary>Why the drives to open again cannot be used, or null.</summary>
    internal string? ReadOnError()
    {
        var letters = ReadOn.Trim();
        return letters.Length > 0 && (Git || !letters.All(char.IsAsciiLetter))
            ? "\"Chỉ mở file trên các ổ\" cần các chữ cái ổ viết liền, ví dụ DE, và phải tắt phân tích bản clone git vì git đọc trên mọi ổ."
            : null;
    }

    protected override void Reset()
    {
        Analysis = null;
        base.Reset();
        LastReportShown = false;
        OnlyOneSide.Clear();
        Summary = null;
        Detail = null;
    }

    protected override Task RunAsync(CancellationToken cancellationToken) =>
        Mode == DupesMode.Compare ? CompareAsync(cancellationToken) : AnalyzeAsync(cancellationToken);

    private async Task AnalyzeAsync(CancellationToken cancellationToken)
    {
        var (minFile, minFolder, sizeError) = Sizes();
        if ((sizeError ?? (Mode == DupesMode.Report ? ReadOnError() : null)) is { } error)
        {
            Note(NoteKind.Error, error);
            return;
        }

        var paths = Mode == DupesMode.Scan ? Folders.ToList() : [];
        if (paths.FirstOrDefault(p => !Directory.Exists(p) && !File.Exists(p)) is { } missing)
        {
            Note(NoteKind.Error, $"Không tìm thấy: {missing}");
            return;
        }

        // Reading every drive takes long and reads a lot: said before it starts, not after.
        if (Mode == DupesMode.Scan && paths.Count == 0 && !Confirm(
                $"Chưa chọn ổ hay thư mục nào, nên Dọn Ổ sẽ quét mọi ổ cố định trong máy ({string.Join(" ", Duplicates.EveryDrive().Select(p => Duplicates.Letter(p) + ":"))}). " +
                "Việc này đọc rất nhiều và có thể mất nhiều giờ; ổ đang ở mức nguy hiểm được bỏ qua.\n\nVẫn quét mọi ổ?"))
        {
            return;
        }

        if (ReadFailing && !ConfirmReadFailing())
        {
            return;
        }

        var output = FullPath(EffectiveCache, "Thư mục lưu chỉ mục");
        if (output is null) return;
        var history = FullPath(DiskHistory, "File lịch sử ổ");

        // Every file of the run carries the same time. The folder is made now, so that a wrong path fails before a long scan.
        ReportTarget target;
        try
        {
            target = ReportTarget.Resolve(string.IsNullOrWhiteSpace(ReportFolder) ? null : ReportFolder.Trim(), DateTimeOffset.Now);
            Directory.CreateDirectory(target.Folder);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            Problem($"Không dùng được chỗ ghi báo cáo {ReportFolder}", e);
            return;
        }

        var progress = NewProgress();
        var diskReport = target.Related(Workflows.DiskCheck.ReportKind, ".html");
        var checkedDisks = paths.Count > 0 ? DiskSelection.OfPaths(paths) : DiskSelection.None;
        var (drives, diskWritten) = await CheckDisksAsync(checkedDisks, history, diskReport, progress, cancellationToken);
        if (Mode == DupesMode.Scan)
        {
            TellTroubled(drives, paths.Count > 0 ? paths : Duplicates.EveryDrive());
        }

        var dispatcher = System.Windows.Threading.Dispatcher.CurrentDispatcher;
        var options = new DupScanOptions
        {
            Output = output,
            Report = target.Main(Duplicates.ReportKind, ".html"),
            MinFileBytes = minFile,
            MinFolderBytes = minFolder,
            Verify = Verify,
            Interactive = true,
            MatchingStarted = () => dispatcher.Invoke(() => Activity = MascotActivity.Search),
            RulesFile = RulesFile.Trim(),
            SnapshotOnly = Mode == DupesMode.Report && SnapshotOnly,
            Git = Git,
            Parallel = Parallel,
            Drives = drives,
            ReadFailingDisks = ReadFailing,
            DiskReport = diskWritten ? Uri.EscapeDataString(Path.GetFileName(diskReport)) : null,
            ReadOn = Mode == DupesMode.Report && ReadOn.Trim().Length > 0 ? ReadOn.Trim().ToUpperInvariant() : null,
        };
        DupScanResult result;
        try
        {
            result = await Task.Run(() => Mode == DupesMode.Scan ? Scan(paths, options, progress, cancellationToken) : DupScanner.Report(options, progress, cancellationToken), cancellationToken);
        }
        catch (FailingDiskException e)
        {
            Refuse(e, diskWritten ? diskReport : null);
            return;
        }
        catch (ArgumentException e)
        {
            Note(NoteKind.Error, e.Message);
            return;
        }
        catch (NoScanException e)
        {
            Note(NoteKind.Error, e.Message + " Hãy quét trước, hoặc chọn đúng thư mục lưu chỉ mục trong phần Nâng cao.");
            return;
        }
        catch (DiskFailureException e)
        {
            Note(NoteKind.Error, "ĐÃ DỪNG. " + e.Message);
            Note(NoteKind.Info, "Không xuất báo cáo, vì kết quả sẽ thiếu. Hãy kiểm tra nguồn, cáp và ổ đĩa, và sao lưu dữ liệu quan trọng trước khi quét lại.");
            return;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            Problem("Không ghi được kết quả", e);
            return;
        }

        RememberCache(output);
        Analysis = result.Session;
        Show(result);
        ReportTab = result.Suggestions.Count > 0 ? DupScanner.SuggestionsTab : null;
        ReportKept = true;
        ReportPath = result.ReportPath;
    }

    /// <summary>The report of an earlier run, as it was written: the drives may have changed since.</summary>
    private void ShowEarlierReport()
    {
        if (LastReport is not { } path || !File.Exists(path))
        {
            LastReportShown = false;
            return;
        }

        Reset();
        Analysis = null;
        Note(NoteKind.Info, $"Báo cáo của lần quét lúc {WrittenAt(path)}: {path}");
        Note(NoteKind.Warning, "Ổ và thư mục có thể đã thay đổi từ lúc đó. Quét lại trước khi xoá theo báo cáo này.");
        ReportTab = DupScanner.SuggestionsTab;
        ReportKept = true;
        ReportPath = path;
    }

    /// <summary>When the run started, from the time in the name (as the report says it); else when the file was written.</summary>
    internal static string WrittenAt(string path)
    {
        var name = Path.GetFileNameWithoutExtension(path);
        if (DateTime.TryParseExact(name[(name.IndexOf('_') + 1)..], "yyyy-MM-dd_HH-mm-ss", CultureInfo.InvariantCulture, DateTimeStyles.None, out var started))
        {
            return started.ToString("HH:mm dd/MM/yyyy", Vietnamese);
        }

        try
        {
            return File.GetLastWriteTime(path).ToString("HH:mm dd/MM/yyyy", Vietnamese);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return name;
        }
    }

    /// <summary>No folder named: every fixed drive, without those whose disk is failing (unless the user said to read them).</summary>
    private static DupScanResult Scan(IReadOnlyList<string> paths, DupScanOptions options, ProgressLog progress, CancellationToken cancellationToken)
    {
        if (paths.Count > 0)
        {
            return DupScanner.Scan(paths, options, progress, cancellationToken);
        }

        var (every, failing) = Duplicates.EveryDrive(options.Drives, options.ReadFailingDisks);
        if (failing.Count > 0)
        {
            progress.Write($"Bỏ qua {string.Join(" ", failing.Select(l => l + ":"))}: ổ đang ở mức nguy hiểm, đọc nhiều có thể làm ổ hỏng nhanh hơn. " +
                "Muốn quét vẫn phải chọn riêng ổ đó và bật \"Vẫn đọc ổ đang ở mức nguy hiểm\".");
        }

        if (every.Count == 0)
        {
            throw new FailingDiskException([.. failing]);
        }

        progress.Write($"Không chọn ổ nào: quét mọi ổ cố định trong máy ({string.Join(" ", every.Select(p => Duplicates.Letter(p) + ":"))}).");
        return DupScanner.Scan(every, options, progress, cancellationToken);
    }

    private async Task CompareAsync(CancellationToken cancellationToken)
    {
        if (new[] { A, B }.FirstOrDefault(p => string.IsNullOrWhiteSpace(p) || !Directory.Exists(p)) is { } missing)
        {
            Note(NoteKind.Error, missing.Length == 0 ? "Chọn đủ hai thư mục để so." : $"Không tìm thấy: {missing}");
            return;
        }

        if (ReadFailing && !ConfirmReadFailing())
        {
            return;
        }

        string? save = null;
        if (SaveList)
        {
            try
            {
                var target = ReportTarget.Resolve(string.IsNullOrWhiteSpace(SaveFolder) ? null : SaveFolder.Trim(), DateTimeOffset.Now);
                Directory.CreateDirectory(target.Folder);
                save = target.Main(Duplicates.CompareKind, ".txt");
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
            {
                Problem($"Không dùng được chỗ ghi danh sách {SaveFolder}", e);
                return;
            }
        }

        var output = FullPath(EffectiveCache, "Thư mục lưu chỉ mục");
        if (output is null) return;
        var history = FullPath(DiskHistory, "File lịch sử ổ");
        var progress = NewProgress();
        var (drives, _) = await CheckDisksAsync(DiskSelection.OfPaths([A, B]), history, diskReport: null, progress, cancellationToken);
        TellTroubled(drives, [A, B]);
        Comparison result;
        try
        {
            var options = new DupScanOptions { Output = output, Parallel = Parallel, Drives = drives, ReadFailingDisks = ReadFailing };
            Activity = MascotActivity.Search;
            result = await Task.Run(() => DupScanner.Compare(A, B, options, progress, cancellationToken), cancellationToken);
        }
        catch (FailingDiskException e)
        {
            Refuse(e, diskReport: null);
            return;
        }
        catch (DiskFailureException e)
        {
            Note(NoteKind.Error, "ĐÃ DỪNG. " + e.Message);
            return;
        }
        catch (ArgumentException e)
        {
            Note(NoteKind.Error, e.Message);
            return;
        }

        RememberCache(output);
        var differences = result.A.OnlyHere.Count + result.B.OnlyHere.Count + result.Errors.Count;
        Summary = differences == 0
            ? "Hai thư mục có cùng nội dung: mọi file của bên này đều có ở bên kia. Xoá bên nào là do bạn quyết định."
            : "Hai thư mục khác nhau. Chép các file chỉ có ở một bên sang bên giữ lại trước khi xoá.";
        Detail = $"A: {Side(result.A)}\nB: {Side(result.B)}";
        foreach (var (name, side) in new[] { ("A", result.A), ("B", result.B) })
        {
            OnlyOneSide.AddRange(side.OnlyHere.Take(MaxOnlyHere).Select(p => $"Chỉ có ở {name}: {p}"));
            if (side.OnlyHere.Count > MaxOnlyHere)
            {
                OnlyOneSide.Add($"… và {(side.OnlyHere.Count - MaxOnlyHere).ToString("N0", Vietnamese)} file nữa chỉ có ở {name}.");
            }
        }

        foreach (var error in result.Errors)
        {
            Note(NoteKind.Warning, $"Không đọc được: {error.Path} ({error.Message})");
        }

        if (save is not null)
        {
            try
            {
                await File.WriteAllLinesAsync(save, result.A.OnlyHere.Concat(result.B.OnlyHere), CancellationToken.None);
                Note(NoteKind.Info, $"Đã ghi danh sách file chỉ có ở một bên: {save}");
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                Problem("Không ghi được danh sách", e);
            }
        }
    }

    /// <summary>The disk check before reading, unless turned off. Returns the health of each drive letter.</summary>
    private async Task<(IReadOnlyDictionary<char, DriveHealth> Drives, bool Written)> CheckDisksAsync(
        DiskSelection disks, string? history, string? diskReport, ProgressLog progress, CancellationToken cancellationToken)
    {
        if (!DiskCheck || (Mode == DupesMode.Report && SnapshotOnly))
        {
            return (new Dictionary<char, DriveHealth>(), false);
        }

        var devices = await ElevatedDevicesAsync(disks, cancellationToken);
        return await Task.Run(() => Workflows.DiskCheck.BeforeReading(disks, history, diskReport, progress, devices), cancellationToken);
    }

    private void TellTroubled(IReadOnlyDictionary<char, DriveHealth> drives, IEnumerable<string> paths)
    {
        foreach (var (letter, health) in paths.Select(Duplicates.Letter).Distinct().Order()
                     .Select(l => (l, drives.GetValueOrDefault(l)))
                     .Where(d => d.Item2?.Condition is DriveCondition.Warning or DriveCondition.Critical)
                     .OrderByDescending(d => d.Item2!.Condition))
        {
            var level = health!.Condition == DriveCondition.Critical ? "nguy hiểm" : "nên xem lại";
            var disk = health.Disk.Length > 0 ? char.ToLowerInvariant(health.Disk[0]) + health.Disk[1..] : health.Disk;
            Note(health.Condition == DriveCondition.Critical ? NoteKind.Error : NoteKind.Warning,
                $"{letter}: nằm trên {disk}, đang ở mức {level}" + (health.Summary is { } summary ? $" ({summary})." : "."));
        }
    }

    private void Refuse(FailingDiskException e, string? diskReport)
    {
        // The state of each drive was told before the run: the refusal goes first, without repeating it.
        Notes.Insert(0, new Note(NoteKind.Error, "Không đọc ổ đang ở mức nguy hiểm: " + string.Join(", ", e.Drives.Select(d => d + ":")) + "."));
        Note(NoteKind.Info,
            "Tìm trùng phải mở nội dung rất nhiều file, có thể làm ổ đang hỏng hỏng nhanh hơn. Hãy chép dữ liệu quan trọng ra khỏi ổ này trước.");
        Note(NoteKind.Info, "Nếu vẫn muốn đọc, bật \"Vẫn đọc ổ đang ở mức nguy hiểm\" trong phần Nâng cao rồi chạy lại.");
        if (diskReport is not null)
        {
            ReportKept = true;
            ReportPath = diskReport;
        }
    }

    private bool ConfirmReadFailing() => Confirm(
        "Bạn đã bật \"Vẫn đọc ổ đang ở mức nguy hiểm\". Đọc nhiều có thể làm ổ đang hỏng hỏng nhanh hơn; " +
        "nên chép dữ liệu quan trọng ra khỏi ổ đó trước.\n\nVẫn đọc?");

    private void Show(DupScanResult result)
    {
        var t = result.Totals;
        Summary = $"Bản sao thừa: {Format.Bytes(t.WastedBytes)}";
        Detail =
            $"Đã quét {t.Files.ToString("N0", Vietnamese)} file, {Format.Bytes(t.Bytes)}. Đã so toàn bộ nội dung: {Format.Bytes(t.VerifiedBytes)}.\n" +
            $"Thư mục build và cache: {result.BuildFolders.ToString("N0", Vietnamese)} thư mục, {Format.Bytes(t.RegenerableBytes)} tạo lại được khi build.\n" +
            $"Nhóm thư mục trùng: {result.FolderGroups.ToString("N0", Vietnamese)} · cặp cần gộp trước: {result.PairsToMerge.ToString("N0", Vietnamese)} · " +
            $"file lẽ ra giống mà khác: {result.ConflictFiles.ToString("N0", Vietnamese)} · dự án git: {result.GitProjects.ToString("N0", Vietnamese)}.\n" +
            (result.Suggestions.Count > 0
                ? $"Gợi ý giữ/bỏ: {result.Suggestions.Count.ToString("N0", Vietnamese)} gợi ý, xem từng cái ở tab \"Gợi ý giữ/bỏ\" của báo cáo bên dưới. " +
                  "Báo cáo được lưu lại, lần sau mở Dọn Ổ vẫn xem lại được.\n"
                : "Không có thư mục nào chắc chắn là bản sao của thư mục khác.\n") +
            "Đây chỉ là gợi ý: Dọn Ổ không xoá gì. Đọc kỹ báo cáo rồi tự quyết định.";

        if (result.ConflictFiles > 0)
        {
            Note(NoteKind.Warning, $"{result.ConflictFiles.ToString("N0", Vietnamese)} file lẽ ra là bản sao của nhau nhưng khác nội dung: một bản có thể đã hỏng. Xem trong báo cáo trước khi xoá bên nào.");
        }

        Note(NoteKind.Info, $"Danh sách mọi file trùng: {result.CsvPath}");
    }

    private static string Side(ComparedSide side) =>
        $"{side.Path} · {side.Files.ToString("N0", Vietnamese)} file, {Format.Bytes(side.Bytes)} · chỉ có ở bên này: {side.OnlyHere.Count.ToString("N0", Vietnamese)} file";
}

internal static class CollectionExtensions
{
    public static void AddRange<T>(this ObservableCollection<T> collection, IEnumerable<T> items)
    {
        foreach (var item in items)
        {
            collection.Add(item);
        }
    }
}

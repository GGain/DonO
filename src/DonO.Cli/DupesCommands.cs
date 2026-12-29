// SPDX-License-Identifier: GPL-3.0-or-later

using System.ComponentModel;
using System.Globalization;
using System.Text.Json;
using DonO.Core;
using DonO.Core.Disks;
using DonO.DupScan;
using DonO.DupScan.Analysis;
using DonO.Workflows;
using Spectre.Console;
using Spectre.Console.Cli;

namespace DonO.Cli;

internal class DupesSettings : CommandSettings
{
    [CommandOption("-o|--out <DIR>")]
    [Description("Thư mục lưu chỉ mục và bộ nhớ đệm của lần quét, để lần sau không phải đọc lại file đã so " +
        "(mặc định %LOCALAPPDATA%\\DonO\\dupes). Báo cáo không ghi vào đây")]
    public string? Output { get; init; }

    [CommandOption("--parallel")]
    [Description("Đọc mọi ổ cùng lúc. Nhanh hơn, nhưng chỉ nên dùng khi nguồn, cáp và các ổ đều ổn định")]
    public bool Parallel { get; init; }

    [CommandOption("--disk-history <FILE>")]
    [Description("File lịch sử của lệnh disks, để đánh giá tình trạng ổ đúng hơn. Chỉ đọc, không ghi (mặc định %LOCALAPPDATA%\\DonO\\disks\\history.jsonl)")]
    public string? DiskHistory { get; init; }

    [CommandOption("--no-disk-check")]
    [Description("Không kiểm tra tình trạng ổ trước khi đọc")]
    public bool NoDiskCheck { get; init; }

    [CommandOption("--read-failing-disks")]
    [Description("Vẫn đọc ổ đang ở mức nguy hiểm. Đọc nhiều có thể làm ổ hỏng nhanh hơn: chép dữ liệu quan trọng ra trước")]
    public bool ReadFailingDisks { get; init; }

    public string OutputPath => Path.GetFullPath(Output ?? Path.Combine(ProductInfo.UserDataDirectory, "dupes"));
}

internal class DupesAnalysisSettings : DupesSettings
{
    [CommandOption("--location <PATH>")]
    [Description("Đưa vị trí đã lập chỉ mục vào nhóm so sánh. Có thể lặp lại.")]
    public string[] Locations { get; init; } = [];

    [CommandOption("--min-size <SIZE>")]
    [Description("File từ cỡ này trở lên mới được so nội dung. File nhỏ hơn chỉ so tên và kích thước")]
    [DefaultValue("1MB")]
    public string MinSize { get; init; } = "1MB";

    [CommandOption("--min-folder <SIZE>")]
    [Description("Chỉ báo cáo cặp thư mục trùng nhau từ cỡ này trở lên")]
    [DefaultValue("10MB")]
    public string MinFolder { get; init; } = "10MB";

    [CommandOption("--verify")]
    [Description("So toàn bộ nội dung các file nghi trùng. Chậm nhưng chắc chắn. Ngắt giữa chừng thì lần sau chạy tiếp")]
    public bool Verify { get; init; }

    [CommandOption("--no-git")]
    [Description("Bỏ qua phần phân tích các bản clone git")]
    public bool NoGit { get; init; }

    [CommandOption("--json")]
    [Description("In kết quả dạng JSON thay cho bảng; tiến độ đi ra stderr")]
    public bool Json { get; init; }

    [CommandOption("--html <PATH>")]
    [Description("Nơi ghi báo cáo: một thư mục, hoặc một file có đuôi như trung-lap.html. Không ghi thì dùng thư mục Documents\\DonO. " +
        "Trong thư mục, tên báo cáo kèm thời gian chạy, ví dụ trung-lap_2026-12-13_14-30-05.html. " +
        "Danh sách .csv và báo cáo ổ đĩa ghi cạnh báo cáo")]
    public string? Html { get; init; }

    public long MinSizeBytes { get; private set; }

    public long MinFolderBytes { get; private set; }

    public override ValidationResult Validate()
    {
        if (!Format.TryParseBytes(MinSize, out var minSize) || minSize < 1
            || !Format.TryParseBytes(MinFolder, out var minFolder) || minFolder < 1)
        {
            return ValidationResult.Error("Kích thước không hợp lệ. Ví dụ đúng: 500KB, 1MB, 2GB.");
        }

        (MinSizeBytes, MinFolderBytes) = (minSize, minFolder);
        return ValidationResult.Success();
    }
}

internal sealed class DupesScanSettings : DupesAnalysisSettings
{
    [CommandOption("--rules <FILE>")]
    [Description("Quy tắc exclude/ignore dạng văn bản")]
    public string? Rules { get; init; }
    [CommandOption("--exclude-folder <PATTERN>")]
    public string[] ExcludeFolders { get; init; } = [];
    [CommandOption("--exclude-file <PATTERN>")]
    public string[] ExcludeFiles { get; init; } = [];
    [CommandOption("--ignore-folder <PATTERN>")]
    public string[] IgnoreFolders { get; init; } = [];
    [CommandOption("--ignore-file <PATTERN>")]
    public string[] IgnoreFiles { get; init; } = [];

    [CommandArgument(0, "[PATH]")]
    [Description("Ổ, thư mục hoặc tệp cần quét, có thể ghi nhiều mục. Không ghi thì quét mọi ổ cố định trong máy, bỏ qua ổ đang ở mức nguy hiểm")]
    public string[] Paths { get; init; } = [];

    public override ValidationResult Validate() =>
        Paths.FirstOrDefault(p => !Directory.Exists(p) && !File.Exists(p)) is { } missing
            ? ValidationResult.Error($"Không tìm thấy: {missing}")
            : base.Validate();
}

internal sealed class DupesReportSettings : DupesAnalysisSettings
{
    [CommandOption("--snapshot")]
    [Description("Chỉ dùng chỉ mục và mã băm đã lưu, không đọc lại tệp nguồn")]
    public bool Snapshot { get; init; }

    [CommandOption("--read-on <DRIVES>")]
    [Description("Chỉ mở file trên các ổ này, ví dụ DE. Ổ khác dùng kết quả đã lưu. Dùng khi có ổ đang lỗi, phải kèm --no-git")]
    public string? ReadOn { get; init; }

    public override ValidationResult Validate() =>
        ReadOn is not null && (!NoGit || ReadOn.Length == 0 || !ReadOn.All(char.IsAsciiLetter))
            ? ValidationResult.Error("--read-on cần các chữ cái ổ viết liền, ví dụ DE, và phải đi kèm --no-git vì git đọc trên mọi ổ.")
            : base.Validate();
}

internal sealed class DupesCompareSettings : DupesSettings
{
    [CommandArgument(0, "<A>")]
    [Description("Thư mục thứ nhất")]
    public string A { get; init; } = string.Empty;

    [CommandArgument(1, "<B>")]
    [Description("Thư mục thứ hai")]
    public string B { get; init; } = string.Empty;

    [CommandOption("--save [PATH]")]
    [Description("Ghi toàn bộ danh sách file chỉ có ở một bên vào file văn bản. Sau --save có thể ghi một thư mục, hoặc một file có đuôi như so-sanh.txt; " +
        "không ghi gì thì dùng thư mục Documents\\DonO. Trong thư mục, tên file kèm thời gian chạy, ví dụ so-sanh_2026-12-13_14-30-05.txt")]
    public FlagValue<string>? Save { get; init; }

    public override ValidationResult Validate() =>
        new[] { A, B }.FirstOrDefault(p => !Directory.Exists(p)) is { } missing
            ? ValidationResult.Error($"Không tìm thấy: {missing}")
            : ValidationResult.Success();
}

/// <summary>
/// <c>dono-cli dupes</c>: duplicate files, folders and git clones, with suggestions of what may go (docs/dupscan).
/// Composes two modules: the disk check (DonO.Core.Disks) runs first, and its result steers the duplicate scan (DonO.DupScan).
/// Nothing is deleted: the user reads the report and decides.
/// </summary>
internal static class DupesCommands
{
    internal const string Name = "dupes";

    /// <summary>Exit codes follow DESIGN §A5.3.</summary>
    internal const int Success = 0, Error = 1, Differences = 3, Cancelled = 10;

    private const int MaxSuggestionsPrinted = 15;

    public static void Configure(IConfigurator config) => config.AddBranch(Name, dupes =>
    {
        dupes.SetDescription(
            "Tìm file, thư mục và bản clone git bị trùng, rồi gợi ý bản nào có thể xoá. " +
            "Xét cả tình trạng ổ, để bản nên giữ nằm trên ổ ổn định. Chỉ đọc, không xoá gì.");
        dupes.AddCommand<DupesScanCommand>("scan")
            .WithDescription("Quét các ổ hoặc thư mục (không ghi thì quét mọi ổ) rồi xuất báo cáo HTML gợi ý bản nào có thể xoá.")
            .WithExample(Name, "scan")
            .WithExample(Name, "scan", @"D:\", @"E:\")
            .WithExample(Name, "scan", @"D:\", @"E:\", "--out", @"C:\DonO\trung", "--disk-history", @"C:\DonO\history.jsonl")
            .WithExample(Name, "scan", @"D:\Anh", @"E:\Anh cu", "--verify");
        dupes.AddCommand<DupesReportCommand>("report")
            .WithDescription("Xuất lại báo cáo từ lần quét trước. Thêm --verify để so toàn bộ nội dung các file nghi trùng.")
            .WithExample(Name, "report", "--out", @"C:\DonO\trung")
            .WithExample(Name, "report", "--out", @"C:\DonO\trung", "--read-on", "DE", "--no-git");
        dupes.AddCommand<DupesCompareCommand>("compare")
            .WithDescription("So từng byte hai thư mục: bên nào còn file mà bên kia không có. Nên chạy trước khi xoá một bên.")
            .WithExample(Name, "compare", @"D:\Anh", @"E:\Anh cu");
    });

    /// <summary>
    /// The disk check before reading (<see cref="DiskCheck.BeforeReading"/>), unless <c>--no-disk-check</c>.
    /// Returns the health of each drive letter, and whether the disk report was written to <paramref name="diskReport"/>.
    /// </summary>
    /// <param name="disks">The drives about to be read: only their disks are asked for SMART. Empty for every disk.</param>
    public static (IReadOnlyDictionary<char, DriveHealth> Drives, bool Written) CheckDisks(
        DupesSettings settings, DiskSelection disks, string? diskReport, ProgressLog progress)
    {
        if (settings.NoDiskCheck || settings is DupesReportSettings { Snapshot: true })
        {
            return (new Dictionary<char, DriveHealth>(), false);
        }

        string? history;
        try
        {
            history = settings.DiskHistory is { } file ? Path.GetFullPath(file) : null;
        }
        catch (Exception e) when (e is ArgumentException or NotSupportedException or PathTooLongException)
        {
            progress.Write($"Đường dẫn --disk-history không hợp lệ ({e.Message}). Gợi ý chỉ dựa vào chỗ trống trên ổ.");
            return (new Dictionary<char, DriveHealth>(), false);
        }

        return DiskCheck.BeforeReading(disks, history, diskReport, progress);
    }

    /// <summary>Start of the name of a duplicate report in a folder: trung-lap_2026-12-13_14-30-05.html, and .csv beside it.</summary>
    internal const string ReportKind = Duplicates.ReportKind;

    /// <summary>Start of the name of a list saved by <c>dupes compare --save</c> in a folder.</summary>
    internal const string CompareKind = Duplicates.CompareKind;

    /// <summary>Every fixed drive that is ready, as "C:\": what <c>dupes scan</c> reads when no folder is named.</summary>
    public static string[] EveryDrive() => Duplicates.EveryDrive();

    /// <summary>The upper-case drive letter of a path.</summary>
    public static char Letter(string path) => Duplicates.Letter(path);

    public static void PrintTroubled(IReadOnlyDictionary<char, DriveHealth> drives, IEnumerable<char> letters)
    {
        foreach (var (letter, health) in letters.Distinct().Order()
            .Select(l => (l, drives.GetValueOrDefault(l)))
            .Where(d => d.Item2?.Condition is DriveCondition.Warning or DriveCondition.Critical)
            .OrderByDescending(d => d.Item2!.Condition))
        {
            AnsiConsole.MarkupLine($"{ConditionMark(health!.Condition)} Ổ {letter}: ({Markup.Escape(health.Disk)}) {ConditionText(health.Condition)}" +
                (health.Summary is { } summary ? $": {Markup.Escape(summary)}" : string.Empty));
        }
    }

    public static int Refuse(FailingDiskException e, IReadOnlyDictionary<char, DriveHealth> drives, string? diskReport, bool canReadOn)
    {
        AnsiConsole.MarkupLine("[red]Không đọc ổ đang ở mức nguy hiểm:[/]");
        PrintTroubled(drives, e.Drives);
        AnsiConsole.MarkupLine(
            "Quét trùng phải mở nội dung rất nhiều file, có thể làm ổ đang hỏng hỏng nhanh hơn. " +
            "Hãy chép dữ liệu quan trọng ra khỏi ổ này trước" +
            (diskReport is null ? "." : $" (xem báo cáo ổ đĩa: [link]{Markup.Escape(diskReport)}[/])."));
        AnsiConsole.MarkupLine("Nếu vẫn muốn đọc, chạy lại với [bold]--read-failing-disks[/].");
        if (canReadOn)
        {
            AnsiConsole.MarkupLine("Hoặc chỉ đọc lại các ổ khác, ví dụ [bold]--read-on DE --no-git[/]: ổ không có trong danh sách dùng kết quả đã lưu.");
        }

        return Error;
    }

    public static void Print(DupScanResult result)
    {
        var t = result.Totals;
        AnsiConsole.MarkupLine($"Đã quét {t.Files.ToString("N0", Vietnamese)} file, {Format.Bytes(t.Bytes)}.");
        AnsiConsole.MarkupLine($"[bold]Bản sao thừa: {Format.Bytes(t.WastedBytes)}[/] (đã so toàn bộ nội dung: {Format.Bytes(t.VerifiedBytes)}).");
        AnsiConsole.MarkupLine(
            $"Thư mục build và cache: {result.BuildFolders.ToString("N0", Vietnamese)} thư mục, {Format.Bytes(t.RegenerableBytes)} tạo lại được khi build " +
            "(không tính vào bản sao thừa).");
        if (result.Suggestions.Count > 0)
        {
            AnsiConsole.WriteLine();
            AnsiConsole.MarkupLine($"[bold]Gợi ý: thư mục có thể xoá[/] [dim]({result.Suggestions.Count.ToString("N0", Vietnamese)} gợi ý, lớn nhất trước; bỏ qua phần mềm, thư viện, .git)[/]");
            var table = new Table().Border(TableBorder.Rounded);
            foreach (var column in new[] { "Dung lượng", "Có thể xoá", "Giữ lại", "Đã so", "Vì sao" })
            {
                table.AddColumn(column);
            }

            foreach (var s in result.Suggestions.Take(MaxSuggestionsPrinted))
            {
                table.AddRow(
                    Format.Bytes(s.Bytes),
                    Markup.Escape(string.Join("\n", s.Remove)),
                    Markup.Escape(s.Keep),
                    s.Verified ? "[green]toàn bộ[/]" : "[yellow]một phần[/]",
                    Markup.Escape(s.Reason) + (s.Caution is { } caution ? $"\n[red]Chú ý:[/] {Markup.Escape(caution)}" : string.Empty));
            }

            AnsiConsole.Write(table);

            // The screen scrolls away; the report stays, with every suggestion and filters to go through them.
            AnsiConsole.MarkupLine(result.Suggestions.Count > MaxSuggestionsPrinted
                ? $"Bảng trên chỉ có {MaxSuggestionsPrinted} gợi ý lớn nhất. Đủ {result.Suggestions.Count.ToString("N0", Vietnamese)} gợi ý, lọc được theo ổ và đường dẫn, ở tab [bold]Gợi ý giữ/bỏ[/] của báo cáo."
                : "Các gợi ý này cũng có ở tab [bold]Gợi ý giữ/bỏ[/] của báo cáo, để xem lại sau.");

            if (result.Suggestions.Any(s => !s.Verified))
            {
                AnsiConsole.MarkupLine("[dim]\"Một phần\": mới so mẫu nội dung hoặc tên và kích thước. Chạy lại với --verify, hoặc dùng dupes compare, trước khi xoá.[/]");
            }
        }
        else
        {
            AnsiConsole.MarkupLine("Không có thư mục nào chắc chắn là bản sao của thư mục khác.");
        }

        AnsiConsole.WriteLine();
        if (result.PairsToMerge > 0)
        {
            AnsiConsole.MarkupLine($"Cần gộp trước: {result.PairsToMerge.ToString("N0", Vietnamese)} cặp thư mục mà mỗi bên có file riêng.");
        }

        if (result.ConflictFiles > 0)
        {
            AnsiConsole.MarkupLine($"[red]Nghi hỏng:[/] {result.ConflictFiles.ToString("N0", Vietnamese)} file cùng tên, kích thước và giờ sửa nhưng nội dung khác nhau. Xem trước khi xoá bản nào.");
        }

        if (result.GitProjects > 0)
        {
            AnsiConsole.MarkupLine($"Git: {result.GitProjects.ToString("N0", Vietnamese)} dự án có nhiều bản.");
        }

        AnsiConsole.MarkupLine($"Báo cáo: [link]{Markup.Escape(result.ReportPath)}[/]");
        AnsiConsole.MarkupLine($"Danh sách mọi file trùng: {Markup.Escape(result.CsvPath)}");
        AnsiConsole.MarkupLine(
            "[dim]DonO chỉ gợi ý, không xoá gì. Trước khi xoá một thư mục, chạy dono-cli dupes compare <giữ lại> <có thể xoá> để so từng byte.[/]");
    }

    private static string ConditionMark(DriveCondition condition) => condition == DriveCondition.Critical ? "[red]✖[/]" : "[yellow]![/]";

    private static string ConditionText(DriveCondition condition) => condition == DriveCondition.Critical ? "[red]nguy hiểm[/]" : "[yellow]nên xem lại[/]";

    internal static readonly CultureInfo Vietnamese = CultureInfo.GetCultureInfo("vi-VN");

    internal static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        Converters = { new System.Text.Json.Serialization.JsonStringEnumConverter() },
    };
}

/// <summary>Shared by scan and report: check the disks, run the scan, print what may go.</summary>
internal abstract class DupesAnalysisCommand<TSettings> : Command<TSettings>
    where TSettings : DupesAnalysisSettings
{
    protected abstract bool CanReadOn { get; }

    protected abstract DupScanResult Run(TSettings settings, DupScanOptions options, ProgressLog progress, CancellationToken cancellationToken);

    protected virtual void BeforeRun(TSettings settings, IReadOnlyDictionary<char, DriveHealth> drives)
    {
    }

    /// <summary>The drives whose disks are checked before reading; empty for every disk.</summary>
    protected virtual DiskSelection DisksToCheck(TSettings settings) => DiskSelection.None;

    public override int Execute(CommandContext context, TSettings settings, CancellationToken cancellationToken)
    {
        // With --json, standard output carries only the JSON.
        var progress = new ProgressLog(settings.Json ? Console.Error : Console.Out, !Console.IsOutputRedirected);
        string output;
        try
        {
            output = settings.OutputPath;
        }
        catch (Exception e) when (e is ArgumentException or NotSupportedException or PathTooLongException)
        {
            AnsiConsole.MarkupLine($"[red]Đường dẫn --out không hợp lệ:[/] {Markup.Escape(e.Message)}");
            return DupesCommands.Error;
        }

        // Every file of the run carries the same time. The folder is made now, so that a wrong path fails before a long scan.
        ReportTarget target;
        try
        {
            target = ReportTarget.Resolve(settings.Html, DateTimeOffset.Now);
            Directory.CreateDirectory(target.Folder);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            ConsoleProblem.Print("red", $"Không dùng được chỗ ghi báo cáo {settings.Html ?? ProductInfo.ReportsDirectory}", FileProblem.From(e));
            return DupesCommands.Error;
        }

        var diskReport = target.Related(DisksCommand.ReportKind, ".html");
        var (drives, diskWritten) = DupesCommands.CheckDisks(settings, DisksToCheck(settings), diskReport, progress);
        if (!settings.Json)
        {
            BeforeRun(settings, drives);
        }

        var options = new DupScanOptions
        {
            Output = output,
            Report = target.Main(DupesCommands.ReportKind, ".html"),
            MinFileBytes = settings.MinSizeBytes,
            Locations = settings.Locations,
            MinFolderBytes = settings.MinFolderBytes,
            Verify = settings.Verify,
            SnapshotOnly = settings is DupesReportSettings { Snapshot: true },
            Git = !settings.NoGit,
            Parallel = settings.Parallel,
            Drives = drives,
            ReadFailingDisks = settings.ReadFailingDisks,
            DiskReport = diskWritten ? Uri.EscapeDataString(Path.GetFileName(diskReport)) : null,
        };
        DupScanResult result;
        try
        {
            result = Run(settings, options, progress, cancellationToken);
        }
        catch (ArgumentException e)
        {
            AnsiConsole.MarkupLine($"[red]{Markup.Escape(e.Message)}[/]");
            return DupesCommands.Error;
        }
        catch (FailingDiskException e)
        {
            return DupesCommands.Refuse(e, drives, diskWritten ? diskReport : null, CanReadOn);
        }
        catch (NoScanException e)
        {
            AnsiConsole.MarkupLine($"[red]{Markup.Escape(e.Message)}[/] Hãy chạy [bold]dono-cli dupes scan[/] trước, hoặc chỉ đúng thư mục bằng --out.");
            return DupesCommands.Error;
        }
        catch (OperationCanceledException)
        {
            progress.Write("Đã hủy. Phần nội dung đã so được giữ lại cho lần chạy sau.");
            return DupesCommands.Cancelled;
        }
        catch (DiskFailureException e)
        {
            progress.Write("ĐÃ DỪNG. " + e.Message);
            progress.Write("Không xuất báo cáo, vì kết quả sẽ thiếu. Hãy kiểm tra nguồn, cáp và ổ đĩa, và sao lưu dữ liệu quan trọng trước khi quét lại.");
            return DupesCommands.Error;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            AnsiConsole.MarkupLine($"[red]Không ghi được kết quả:[/] {Markup.Escape(e.Message)}");
            return DupesCommands.Error;
        }

        if (settings.Json)
        {
            Console.WriteLine(JsonSerializer.Serialize(result, DupesCommands.JsonOptions));
        }
        else
        {
            AnsiConsole.WriteLine();
            DupesCommands.Print(result);
        }

        return DupesCommands.Success;
    }
}

internal sealed class DupesScanCommand : DupesAnalysisCommand<DupesScanSettings>
{
    protected override bool CanReadOn => false;

    protected override DiskSelection DisksToCheck(DupesScanSettings settings) =>
        settings.Paths.Length > 0 ? DiskSelection.OfPaths(settings.Paths) : DiskSelection.None;

    protected override void BeforeRun(DupesScanSettings settings, IReadOnlyDictionary<char, DriveHealth> drives) =>
        DupesCommands.PrintTroubled(drives, (settings.Paths.Length > 0 ? settings.Paths : DupesCommands.EveryDrive()).Select(DupesCommands.Letter));

    protected override DupScanResult Run(DupesScanSettings settings, DupScanOptions options, ProgressLog progress, CancellationToken cancellationToken)
    {
        options = options with
        {
            RulesFile = settings.Rules,
            ExtraRules = ["[exclude-folder]", .. settings.ExcludeFolders, "[exclude-file]", .. settings.ExcludeFiles,
                "[ignore-folder]", .. settings.IgnoreFolders, "[ignore-file]", .. settings.IgnoreFiles],
        };
        if (settings.Paths.Length > 0)
        {
            return DupScanner.Scan(settings.Paths, options, progress, cancellationToken);
        }

        // Nothing named: every fixed drive. A drive the user did not name is left out when its disk is failing, instead of refusing the whole run.
        var (paths, failing) = Duplicates.EveryDrive(options.Drives, options.ReadFailingDisks);
        if (failing.Count > 0)
        {
            progress.Write($"Bỏ qua {string.Join(" ", failing.Select(l => l + ":"))}: ổ đang ở mức nguy hiểm, đọc nhiều có thể làm ổ hỏng nhanh hơn. " +
                "Muốn quét vẫn phải ghi rõ ổ đó và thêm --read-failing-disks.");
        }

        if (paths.Count == 0)
        {
            throw new FailingDiskException([.. failing]);
        }

        progress.Write($"Không ghi ổ nào: quét mọi ổ cố định trong máy ({string.Join(" ", paths.Select(p => DupesCommands.Letter(p) + ":"))}).");
        return DupScanner.Scan(paths, options, progress, cancellationToken);
    }
}

internal sealed class DupesReportCommand : DupesAnalysisCommand<DupesReportSettings>
{
    protected override bool CanReadOn => true;

    protected override DupScanResult Run(DupesReportSettings settings, DupScanOptions options, ProgressLog progress, CancellationToken cancellationToken) =>
        DupScanner.Report(options with { ReadOn = settings.ReadOn }, progress, cancellationToken);
}

internal sealed class DupesCompareCommand : Command<DupesCompareSettings>
{
    private const int MaxPrinted = 40;

    public override int Execute(CommandContext context, DupesCompareSettings settings, CancellationToken cancellationToken)
    {
        var progress = new ProgressLog(Console.Out, !Console.IsOutputRedirected);
        string? save = null;
        if (settings.Save is { IsSet: true } requested)
        {
            try
            {
                var target = ReportTarget.Resolve(requested.Value, DateTimeOffset.Now);
                Directory.CreateDirectory(target.Folder);
                save = target.Main(DupesCommands.CompareKind, ".txt");
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
            {
                AnsiConsole.MarkupLine($"[red]Không dùng được chỗ ghi danh sách --save:[/] {Markup.Escape(e.Message)}");
                return DupesCommands.Error;
            }
        }

        var (drives, _) = DupesCommands.CheckDisks(settings, DiskSelection.OfPaths([settings.A, settings.B]), diskReport: null, progress);
        DupesCommands.PrintTroubled(drives, new[] { settings.A, settings.B }.Select(DupesCommands.Letter));
        Comparison result;
        try
        {
            var options = new DupScanOptions
            {
                Output = settings.OutputPath, Parallel = settings.Parallel, Drives = drives, ReadFailingDisks = settings.ReadFailingDisks,
            };
            result = DupScanner.Compare(settings.A, settings.B, options, progress, cancellationToken);
        }
        catch (FailingDiskException e)
        {
            return DupesCommands.Refuse(e, drives, diskReport: null, canReadOn: false);
        }
        catch (DiskFailureException e)
        {
            progress.Write("ĐÃ DỪNG. " + e.Message);
            return DupesCommands.Error;
        }
        catch (ArgumentException e)
        {
            AnsiConsole.MarkupLine($"[red]{Markup.Escape(e.Message)}[/]");
            return DupesCommands.Error;
        }
        catch (OperationCanceledException)
        {
            return DupesCommands.Cancelled;
        }

        Print("A", result.A);
        Print("B", result.B);
        foreach (var error in result.Errors)
        {
            AnsiConsole.MarkupLine($"[yellow]Không đọc được:[/] {Markup.Escape(error.Path)} ({Markup.Escape(error.Message)})");
        }

        if (save is not null)
        {
            try
            {
                File.WriteAllLines(save, result.A.OnlyHere.Concat(result.B.OnlyHere));
                AnsiConsole.MarkupLine($"Đã ghi danh sách: {Markup.Escape(save)}");
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                AnsiConsole.MarkupLine($"[red]Không ghi được danh sách:[/] {Markup.Escape(e.Message)}");
                return DupesCommands.Error;
            }
        }

        var differences = result.A.OnlyHere.Count + result.B.OnlyHere.Count + result.Errors.Count;
        AnsiConsole.WriteLine();
        AnsiConsole.MarkupLine(differences == 0
            ? "[green]Hai thư mục có cùng nội dung: mọi file của bên này đều có ở bên kia.[/] Xoá bên nào là do bạn quyết định."
            : "[yellow]Hai thư mục khác nhau.[/] Chép các file chỉ có ở một bên sang bên giữ lại trước khi xoá.");
        return differences == 0 ? DupesCommands.Success : DupesCommands.Differences;
    }

    private static void Print(string name, ComparedSide side)
    {
        AnsiConsole.WriteLine();
        AnsiConsole.MarkupLine($"[bold]{name}:[/] {Markup.Escape(side.Path)}");
        AnsiConsole.MarkupLine(
            $"   {side.Files.ToString("N0", DupesCommands.Vietnamese)} file, {Format.Bytes(side.Bytes)}. " +
            $"Chỉ có ở bên này: {side.OnlyHere.Count.ToString("N0", DupesCommands.Vietnamese)} file.");
        foreach (var path in side.OnlyHere.Take(MaxPrinted))
        {
            AnsiConsole.MarkupLine("   + " + Markup.Escape(path));
        }

        if (side.OnlyHere.Count > MaxPrinted)
        {
            AnsiConsole.MarkupLine($"   … và {(side.OnlyHere.Count - MaxPrinted).ToString("N0", DupesCommands.Vietnamese)} file nữa.");
        }
    }
}

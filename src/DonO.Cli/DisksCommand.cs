// SPDX-License-Identifier: GPL-3.0-or-later

using System.ComponentModel;
using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;
using DonO.Core;
using DonO.Core.Disks;
using DonO.Native;
using DonO.Workflows;
using Spectre.Console;
using Spectre.Console.Cli;

namespace DonO.Cli;

internal sealed class DisksSettings : CommandSettings
{
    [CommandArgument(0, "[DRIVES]")]
    [Description("Ổ cần kiểm tra: chữ ổ (J hoặc J:) hoặc số ổ (cột Số của bảng), có thể ghi nhiều ổ. Không ghi thì kiểm tra mọi ổ")]
    public string[] Drives { get; init; } = [];

    /// <summary>The disks named in <see cref="Drives"/>; <see cref="DiskSelection.None"/>, every disk, when none is.</summary>
    public DiskSelection Selection => DiskSelection.TryParse(Drives, out var selection, out _) ? selection : DiskSelection.None;

    [CommandOption("--days <N>")]
    [Description("Xét bao nhiêu ngày gần nhất")]
    [DefaultValue(30)]
    public int Days { get; init; } = 30;

    [CommandOption("--json")]
    [Description("Xuất dữ liệu dạng JSON thay vì bảng")]
    public bool Json { get; init; }

    [CommandOption("--history <FILE>")]
    [Description("Nên dùng. File lưu lịch sử số liệu ổ, để so bộ đếm giữa các lần chạy. Chỉ ghi tên file thì file nằm ở thư mục đang đứng (mặc định %LOCALAPPDATA%\\DonO\\disks\\history.jsonl)")]
    public string? History { get; init; }

    [CommandOption("--no-save")]
    [Description("Không ghi lần đọc này vào lịch sử")]
    public bool NoSave { get; init; }

    [CommandOption("--html <PATH>")]
    [Description("Nơi ghi báo cáo HTML (tổng quan, biểu đồ, giải thích thuật ngữ): một thư mục, hoặc một file có đuôi như o-dia.html. " +
        "Không ghi thì dùng thư mục Documents\\DonO. Trong thư mục, tên báo cáo kèm thời gian chạy, ví dụ o-dia_2026-12-13_14-30-05.html")]
    public string? Html { get; init; }

    [CommandOption("--no-html")]
    [Description("Không ghi báo cáo HTML. Với --json thì báo cáo chỉ được ghi khi có --html")]
    public bool NoHtml { get; init; }

    /// <summary>The report is written unless the user says no, or asks for JSON without naming a place for it.</summary>
    public bool WritesHtml => !NoHtml && (Html is not null || !Json);

    public override ValidationResult Validate() =>
        !DiskSelection.TryParse(Drives, out _, out var invalid)
            ? ValidationResult.Error($"Không hiểu ổ \"{invalid}\": ghi chữ ổ như J hoặc J:, hoặc số ổ như 2 (cột Số trong bảng của dono-cli disks).")
        : Days is < 1 or > 3650 ? ValidationResult.Error("--days phải từ 1 đến 3650.")
        : NoHtml && Html is not null ? ValidationResult.Error("Không dùng --html cùng --no-html.")
        : ValidationResult.Success();
}

/// <summary><c>dono-cli disks</c>: disk information, errors from the Windows logs and warnings (docs/disks/DISK-HEALTH.md).</summary>
internal sealed class DisksCommand : Command<DisksSettings>
{
    internal const string Name = "disks";

    /// <summary>Start of the name of a disk report in a folder: o-dia_2026-12-13_14-30-05.html.</summary>
    internal const string ReportKind = DiskCheck.ReportKind;

    private static readonly CultureInfo Vietnamese = CultureInfo.GetCultureInfo("vi-VN");

    public override int Execute(CommandContext context, DisksSettings settings, CancellationToken cancellationToken)
    {
        // The place of the report is checked first: a wrong path stops the command before the history is written.
        string? htmlPath = null;
        if (settings.WritesHtml)
        {
            try
            {
                var target = ReportTarget.Resolve(settings.Html, DateTimeOffset.Now);
                Directory.CreateDirectory(target.Folder);
                htmlPath = target.Main(ReportKind, ".html");
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
            {
                ConsoleProblem.Print("red", $"Không dùng được chỗ ghi báo cáo HTML {settings.Html ?? ProductInfo.ReportsDirectory}", FileProblem.From(e));
                return 1;
            }
        }

        string? historyPath = null;
        if (settings.History is { } history)
        {
            try
            {
                historyPath = Path.GetFullPath(history);
            }
            catch (Exception e) when (e is ArgumentException or NotSupportedException or PathTooLongException)
            {
                AnsiConsole.MarkupLine($"[red]Đường dẫn --history không hợp lệ:[/] {Markup.Escape(e.Message)}");
                return 1;
            }
        }

        // A history that cannot be read or written does not stop the command: the report lacks it, and says so (HistoryNotes).
        DiskHealthReport report;
        try
        {
            report = DiskHealthCheck.Run(new DiskHealthOptions(settings.Days, historyPath, !settings.NoSave, Disks: settings.Selection));
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            ConsoleProblem.Print("red", "Không kiểm tra được ổ đĩa", FileProblem.From(e));
            return 1;
        }

        if (!report.Selection.IsEmpty && report.Disks.Count == 0)
        {
            AnsiConsole.MarkupLine($"[red]Không thấy ổ nào trong số đã chọn:[/] {Markup.Escape(DiskText.Names(report.Selection))}.");
            AnsiConsole.MarkupLine("[dim]Chạy dono-cli disks không kèm ổ để xem mọi ổ trong máy, với chữ ổ và số ổ của chúng.[/]");
            return 1;
        }

        if (htmlPath is not null)
        {
            try
            {
                DiskHtmlReport.Write(report, htmlPath);
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                ConsoleProblem.Print("red", $"Không ghi được báo cáo HTML {htmlPath}", FileProblem.From(e));
                return 1;
            }
        }

        var notes = DiskCheck.Notes(report, !settings.NoSave);

        if (settings.Json)
        {
            Console.WriteLine(JsonSerializer.Serialize(report, new JsonSerializerOptions
            {
                WriteIndented = true,
                PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
                DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
                Converters = { new JsonStringEnumConverter() },
            }));

            // Standard output carries only the JSON.
            foreach (var (warning, text) in notes)
            {
                Console.Error.WriteLine(warning ? "! " + text : text);
            }

            if (htmlPath is not null)
            {
                Console.Error.WriteLine($"Đã ghi báo cáo HTML: {htmlPath}");
            }

            return 0;
        }

        Render(report);
        if (notes.Count > 0)
        {
            AnsiConsole.WriteLine();
        }

        foreach (var (warning, text) in notes)
        {
            AnsiConsole.MarkupLine(warning ? $"[yellow]![/] {Markup.Escape(text)}" : $"[dim]{Markup.Escape(text)}[/]");
        }

        if (htmlPath is not null)
        {
            AnsiConsole.MarkupLine($"Đã ghi báo cáo HTML: [link]{Markup.Escape(htmlPath)}[/]");
        }

        return 0;
    }

    private static void Render(DiskHealthReport report)
    {
        var title = report.Selection.IsEmpty ? "Ổ đĩa trên máy" : $"Ổ đĩa đã chọn ({DiskText.Names(report.Selection)})";
        AnsiConsole.MarkupLine($"[bold]{Markup.Escape(title)}[/] [dim](đọc lúc {DiskText.Time(report.Now)}, xét {(report.Now - report.Since).Days} ngày gần nhất)[/]");
        var table = new Table().Border(TableBorder.Rounded);
        foreach (var column in new[] { "Số", "Phân vùng", "Model", "Serial", "Loại", "Dung lượng", "Nhiệt độ", "Giờ chạy", "Bật/tắt", "Tình trạng" })
        {
            table.AddColumn(column);
        }

        var borrowed = false;
        var members = report.Pools.SelectMany(p => p.Pool.MemberNumbers).ToHashSet();
        foreach (var health in report.Disks.OrderBy(h => h.Disk.Number))
        {
            var disk = health.Disk;
            var counters = health.Latest?.Counters;
            var mark = health.Latest is { Source: DiskSnapshot.CrystalDiskInfoSource } ? "*" : string.Empty;
            borrowed |= mark.Length > 0;
            table.AddRow(
                disk.Number.ToString(CultureInfo.InvariantCulture),
                members.Contains(disk.Number) ? "[dim](nhóm ổ)[/]" : Markup.Escape(string.Join(" ", disk.Volumes.Select(v => v.Letter))),
                Markup.Escape(disk.Model),
                Markup.Escape(disk.Serial.Length > 20 ? $"{disk.Serial[..8]}…{disk.Serial[^8..]}" : disk.Serial),
                Markup.Escape(DiskText.Kind(disk)),
                DiskText.Size(disk.SizeBytes),
                counters?.TemperatureC is { } celsius ? $"{celsius}°C{mark}" : "–",
                counters?.PowerOnHours is { } hours ? $"{hours.ToString("N0", Vietnamese)}{mark}" : "–",
                counters?.PowerCycles is { } cycles ? $"{cycles.ToString("N0", Vietnamese)}{mark}" : "–",
                LevelText(health.Level));
        }

        AnsiConsole.Write(table);
        if (borrowed)
        {
            AnsiConsole.MarkupLine("[dim]* số liệu từ lịch sử CrystalDiskInfo, lần đọc gần nhất của nó.[/]");
        }

        // A pool's disks have no drive letter but hold the data of its virtual disks: say which, and how it is protected.
        string LettersOf(int number) => string.Join(" ", report.Disks.FirstOrDefault(h => h.Disk.Number == number)?.Disk.Volumes.Select(v => v.Letter) ?? []);
        foreach (var pool in report.Pools)
        {
            var level = report.Disks.Where(h => pool.Pool.SpaceNumbers.Contains(h.Disk.Number)).Select(h => h.Level).Append(pool.Level).Max();
            AnsiConsole.MarkupLine($"{LevelText(level)} {Markup.Escape(DiskText.Pool(pool, LettersOf))}");
            AnsiConsole.MarkupLine("[dim]  Các ổ của nhóm không có chữ ổ nhưng đang chứa dữ liệu của ổ ảo: đừng format, chia phân vùng hay xoá chúng.[/]");
        }

        foreach (var health in report.Disks.Where(h => h.Findings.Count > 0).OrderByDescending(h => h.Level).ThenBy(h => h.Disk.Number))
        {
            var disk = health.Disk;
            var letters = disk.Volumes.Count > 0 ? string.Join(" ", disk.Volumes.Select(v => v.Letter)) + " · " : string.Empty;
            AnsiConsole.WriteLine();
            AnsiConsole.MarkupLine($"{LevelText(health.Level)} [bold]Ổ số {disk.Number}[/] ({Markup.Escape($"{letters}{disk.Model}, serial {disk.Serial}")})");
            foreach (var finding in health.Findings)
            {
                AnsiConsole.MarkupLine($"  {Icon(finding.Severity)} {Markup.Escape(DiskText.Describe(finding))}");
            }
        }

        if (report.MachineFindings.Count > 0)
        {
            AnsiConsole.WriteLine();
            AnsiConsole.MarkupLine("[bold]Toàn máy[/]");
            foreach (var finding in report.MachineFindings)
            {
                AnsiConsole.MarkupLine($"  {Icon(finding.Severity)} {Markup.Escape(DiskText.Describe(finding))}");
            }
        }

        var worst = report.Disks.Select(h => h.Level).DefaultIfEmpty(HealthLevel.Good).Max();
        var color = worst switch { HealthLevel.Critical => "red", HealthLevel.Warning => "yellow", _ => "green" };
        AnsiConsole.WriteLine();
        AnsiConsole.MarkupLine($"[{color}]{Markup.Escape(DiskText.Verdict(report))}[/]");
        AnsiConsole.MarkupLine($"[dim]{Markup.Escape(DiskText.ReadOnlyNote)}[/]");
    }

    private static string LevelText(HealthLevel level) => level switch
    {
        HealthLevel.Critical => $"[red]{DiskText.Level(level)}[/]",
        HealthLevel.Warning => $"[yellow]{DiskText.Level(level)}[/]",
        _ => $"[green]{DiskText.Level(level)}[/]",
    };

    private static string Icon(Severity severity) => severity switch
    {
        Severity.Critical => "[red]✖[/]",
        Severity.Warning => "[yellow]![/]",
        _ => "[dim]i[/]",
    };
}

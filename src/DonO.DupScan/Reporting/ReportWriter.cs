// SPDX-License-Identifier: GPL-3.0-or-later

using System.Globalization;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using DonO.DupScan.Analysis;
using DonO.DupScan.Indexing;

namespace DonO.DupScan.Reporting;

internal static class ReportWriter
{
    private const string DataPlaceholder = "/*REPORT-DATA*/";

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,

        // Keeps Vietnamese names readable and small. "<" is escaped separately because the JSON sits inside a script element.
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    /// <summary>Writes one self-contained HTML file: no network access, no other files needed.</summary>
    public static void WriteHtml(ReportModel model, string path) =>
        File.WriteAllText(path, Render(model), new UTF8Encoding(false));

    public static string Render(ReportModel model)
    {
        using var stream = typeof(ReportWriter).Assembly.GetManifestResourceStream("DonO.DupScan.report.html")!;
        using var reader = new StreamReader(stream, Encoding.UTF8);
        var json = JsonSerializer.Serialize(model, JsonOptions).Replace("<", "\\u003c", StringComparison.Ordinal);
        return reader.ReadToEnd().Replace(DataPlaceholder, json, StringComparison.Ordinal);
    }

    /// <summary>Every group of duplicate files, one row per copy. The HTML report only lists the largest groups.</summary>
    /// <remarks>The origin is the last column, so that scripts reading the first five columns keep working.</remarks>
    public static void WriteCsv(FileIndex index, Duplicates duplicates, FileOrigin[] origins, string path)
    {
        // The BOM makes Excel read the file as UTF-8.
        using var writer = new StreamWriter(path, append: false, new UTF8Encoding(true));
        writer.WriteLine("Nhóm,Kích thước (byte),Mức kiểm tra,Ngày sửa,Đường dẫn,Nguồn gốc");
        var number = 0;
        foreach (var c in duplicates.Classes.Where(c => c.Confidence != Confidence.NameAndSize).OrderByDescending(c => c.WastedBytes))
        {
            number++;
            var level = c.Confidence == Confidence.Verified ? "Toàn bộ nội dung" : "Mẫu nội dung";
            foreach (var member in c.Members)
            {
                var modified = DateTime.FromFileTimeUtc(Math.Max(0, index.Files[member].LastWriteTimeUtc)).ToLocalTime();
                writer.WriteLine(string.Create(
                    CultureInfo.InvariantCulture,
                    $"{number},{c.Size},{level},{modified:yyyy-MM-dd HH:mm:ss},\"{index.GetFilePath(member)}\",{DescribeOrigin(origins[member])}"));
            }
        }
    }

    private static string DescribeOrigin(FileOrigin origin) => origin switch
    {
        FileOrigin.Cache => "Cache của công cụ",
        FileOrigin.BuildProduct => "Sản phẩm build",
        FileOrigin.BuildCopy => "Bản chép khi build",
        _ => "Dữ liệu",
    };
}

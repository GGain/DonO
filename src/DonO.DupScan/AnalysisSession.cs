// SPDX-License-Identifier: GPL-3.0-or-later
using System.Text.Json;
using DonO.DupScan.Analysis;
using DonO.DupScan.Reporting;

namespace DonO.DupScan;

public sealed class AnalysisSession
{
    private readonly LocationAnalysis _analysis;
    private readonly ReportModel _report;

    internal AnalysisSession(LocationAnalysis analysis, ReportModel report) => (_analysis, _report) = (analysis, report);

    public string? DiskReport => _report.DiskReport;

    public string Html() => ReportWriter.Render(_report);

    private record Query(string Action, int[]? Ids, int Parent = -1, string? Search = null, int Offset = 0, int Target = -1, int[]? Members = null);

    public string QueryJson(string json)
    {
        if (json.Length > 8192) throw new ArgumentException("Yêu cầu quá dài.");
        var q = JsonSerializer.Deserialize<Query>(json, JsonSerializerOptions.Web) ?? throw new ArgumentException();
        if (q.Offset < 0 || q.Search?.Length > 256) throw new ArgumentException("Bộ lọc không hợp lệ.");
        object result = q.Action switch
        {
            "browse" => _analysis.Browse(q.Parent, q.Search).Skip(q.Offset).Take(101).ToArray(),
            "compare" => _analysis.Compare(q.Ids ?? []),
            "contents" => _analysis.Contents(q.Ids ?? [], q.Members ?? [], q.Offset),
            "plan" => _analysis.Plan(q.Ids ?? [], q.Target, q.Offset),
            _ => throw new ArgumentException("Yêu cầu không được hỗ trợ."),
        };
        return JsonSerializer.Serialize(result, JsonSerializerOptions.Web);
    }

    public void Export(string path, int[] ids)
    {
        var group = new LocationGroup("Lựa chọn đã lưu", _analysis.Compare(ids));
        ReportWriter.WriteHtml(_report with { Locations = [group, .. _report.Locations], CsvFile = null, DiskReport = null }, path);
    }
}

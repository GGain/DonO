// SPDX-License-Identifier: GPL-3.0-or-later

using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;
using DonO.Core.Disks;
using DonO.Native;

namespace DonO.Workflows;

/// <summary>
/// The disk health report as one self-contained HTML page (docs/disks/DISK-HEALTH.md §8): an overview of every disk,
/// then each disk in detail, then a glossary. The page draws itself from the data embedded in it and loads nothing else.
/// </summary>
public static class DiskHtmlReport
{
    public const string ResourceName = "disks-report.html";
    private const string DataPlaceholder = "/*REPORT-DATA*/";

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        Converters = { new JsonStringEnumConverter() },

        // Keeps Vietnamese readable. "<" is escaped separately, because the JSON sits inside a script element.
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    public static void Write(DiskHealthReport report, string path) => File.WriteAllText(path, Render(report), new UTF8Encoding(false));

    public static string Render(DiskHealthReport report)
    {
        var json = JsonSerializer.Serialize(Model(report), JsonOptions).Replace("<", "\\u003c", StringComparison.Ordinal);
        return Template().Replace(DataPlaceholder, json, StringComparison.Ordinal);
    }

    public static string Template()
    {
        using var stream = typeof(DiskHtmlReport).Assembly.GetManifestResourceStream(ResourceName)
            ?? throw new InvalidOperationException($"Thiếu tài nguyên {ResourceName}.");
        using var reader = new StreamReader(stream, Encoding.UTF8);
        return reader.ReadToEnd();
    }

    /// <summary>What the page needs: the report, plus the Vietnamese wording of each finding and the glossary entry that explains it.</summary>
    public static object Model(DiskHealthReport report) => new
    {
        report.Now,
        report.Since,
        report.SystemLogStart,
        report.Elevated,

        Selection = report.Selection.IsEmpty ? null : DiskText.Names(report.Selection),
        NotFound = report.NotFound.IsEmpty ? null : DiskText.Names(report.NotFound),

        // The cause only, not the path: the page may be passed to someone else.
        History = new
        {
            ReadProblem = report.HistoryReadProblem is { } read ? FileProblemText.Cause(read) : null,
            WriteProblem = report.HistoryWriteProblem is { } write && write != report.HistoryReadProblem ? FileProblemText.Cause(write) : null,
            Unsaved = report.HistoryWriteProblem is not null,
        },
        Disks =report.Disks.OrderBy(h => h.Disk.Number).Select(h =>
        {
            var disk = h.Disk;
            var (warning, critical) = DiskHealthAnalyzer.TemperatureLimits(disk.Kind);
            var profile = disk.SmartProfile;
            return new
            {
                disk.Number,
                disk.Model,
                disk.Serial,
                disk.Firmware,
                disk.Bus,
                disk.Kind,
                disk.IsRemovable,
                disk.IsDetachable,
                disk.SizeBytes,
                disk.Volumes,
                disk.SmartSource,
                disk.SmartMissing,
                disk.PredictsFailure,
                Smart = disk.Smart is { } smart ? SmartRows(smart, profile) : null,
                SmartFamily = disk.Smart is null ? null : profile.Family,

                // SMART READ THRESHOLDS only goes through ATA pass-through, which needs elevation: without it every threshold is 0.
                SmartThresholdsRead = disk.SmartSource == SmartSource.PassThrough,
                disk.Nvme,
                h.Level,
                h.Latest,
                TemperatureLimits = new { Warning = warning, Critical = critical },
                Findings = h.Findings.Select(Finding),
                h.History,
                h.PowerCycleSteps,
                h.DailyEvents,
            };
        }),
        Pools = report.Pools.Select(p => new
        {
            p.Pool.Name,
            p.Pool.Health,
            p.Pool.Status,
            p.Pool.IsReadOnly,
            p.Pool.ReadOnlyReason,
            p.Pool.SizeBytes,
            p.Pool.AllocatedBytes,
            p.Pool.AlertPercent,
            p.Level,
            Findings = p.Findings.Select(Finding),
            p.Pool.Members,
            Spaces = p.Pool.Spaces.Select(s => new
            {
                s.Name,
                s.DiskNumbers,
                s.Resiliency,
                s.Copies,
                s.Redundancy,
                s.Columns,
                s.IsThin,
                s.Health,
                s.Status,
                s.DetachedReason,
                s.SizeBytes,
                s.FootprintBytes,
                s.AllocatedBytes,
                Protection = DiskText.Protection(s),
            }),
        }),
        Machine = new
        {
            Findings = report.MachineFindings.Select(Finding),
            Daily = report.MachineDailyEvents,
            report.PowerEvents,
        },
        DiskText.Rules,
        SmartCatalog = Catalog(),
    };

    /// <summary>
    /// Each attribute with what it means on this disk, from the dataset by vendor and family, and the counter DonO reads
    /// from it (Role), so the page can mark the row a finding is about.
    /// </summary>
    private static IEnumerable<object> SmartRows(SmartTable smart, SmartProfile profile)
    {
        var loss = profile.PowerLoss(smart);
        var roles = smart.CounterSources(profile);
        return smart.Attributes.Select(a =>
        {
            var info = profile.Describe(a.Id);
            if (loss.SetAside is { } aside && aside.Id == a.Id)
            {
                var value = aside.Raw & 0xFFFFFFFF;
                var other = loss.Reason == PowerLossSetAside.SameAsLoadCycles
                    ? smart.Find(SmartId.LoadCycles)?.Raw & 0xFFFFFFFF
                    : profile.Find(smart, SmartRole.PowerCycles)?.Raw & 0xFFFFFFFF;
                info = info with
                {
                    Name = loss.Reason == PowerLossSetAside.SameAsLoadCycles ? "Số lần thu đầu đọc (trùng C1)" : info.Name + " (không khớp)",
                    Status = SmartInfoStatus.Observed,
                    Note = DiskText.PowerLossSetAside(loss.Reason, value, other),
                };
            }

            return new { a.Id, a.Current, a.Worst, a.Threshold, a.Raw, a.IsFailing, Role = roles.TryGetValue(a.Id, out var role) ? role : (SmartRole?)null, Info = info };
        });
    }

    /// <summary>The whole dataset, for the glossary: common meanings, what differs by kind and by family, and the sources.</summary>
    private static object Catalog()
    {
        var catalog = SmartCatalog.Default;
        return new
        {
            Common = catalog.Common.Values.OrderBy(a => a.Id),
            Kinds = catalog.KindAttributes,
            catalog.Families,
            Sources = catalog.Sources.Values,
        };
    }

    private static object Finding(DiskFinding f) => new
    {
        f.Code,
        f.Severity,
        Title = DiskText.Title(f),
        Term = DiskText.Term(f),
        Text = DiskText.Describe(f),
        f.Detail,
        f.Disk,
        f.Count,
        f.Before,
        f.After,
        f.Expected,
        f.Since,
        f.Until,
        f.Times,
    };
}

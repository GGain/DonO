// SPDX-License-Identifier: GPL-3.0-or-later

using System.Text.Json;
using System.Text.RegularExpressions;
using DonO.Core.Disks;
using DonO.Native;

namespace DonO.Workflows.Tests;

/// <summary>The HTML disk report (docs/disks/DISK-HEALTH.md §8): self-contained, safe with any device text, and every term explained.</summary>
public partial class DiskHtmlReportTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 11, 17, 0, 0, TimeSpan.FromHours(7));

    [Fact]
    public void Report_EmbedsTheData_AndLoadsNothingFromOutside()
    {
        var html = DiskHtmlReport.Render(Report(Disk("W9ALVXSC", "ST1000DM010-2EP1")));

        Assert.DoesNotContain("/*REPORT-DATA*/", html, StringComparison.Ordinal);
        Assert.Contains("default-src 'none'", html, StringComparison.Ordinal);

        // The page itself names no address; the data carries only the sources of the SMART dataset, as links to click.
        Assert.Equal(["http://www.w3.org/2000/svg"], Urls().Matches(DiskHtmlReport.Template()).Select(m => m.Value).Distinct());
        var sources = SmartCatalog.Default.Sources.Values.Select(s => s.Url).OfType<string>().ToHashSet(StringComparer.Ordinal);
        Assert.All(Urls().Matches(Data(html)).Select(m => m.Value).Distinct(), url => Assert.Contains(url, sources));

        using var json = JsonDocument.Parse(Data(html));
        var disk = json.RootElement.GetProperty("disks")[0];
        Assert.Equal("ST1000DM010-2EP1", disk.GetProperty("model").GetString());
        Assert.Equal("Critical", disk.GetProperty("level").GetString());
        var finding = disk.GetProperty("findings")[0];
        Assert.Equal("Mất kết nối", finding.GetProperty("title").GetString());
        Assert.Equal("disconnected", finding.GetProperty("term").GetString());
        Assert.StartsWith("Ổ bị mất kết nối 2 lần", finding.GetProperty("text").GetString(), StringComparison.Ordinal);
    }

    [Fact]
    public void DeviceText_CannotCloseTheScriptElement()
    {
        var html = DiskHtmlReport.Render(Report(Disk("</script><script>alert(1)</script>", "<b>model</b>")));

        var data = Data(html);
        Assert.DoesNotContain("<", data, StringComparison.Ordinal);
        using var json = JsonDocument.Parse(data);
        Assert.Equal("</script><script>alert(1)</script>", json.RootElement.GetProperty("disks")[0].GetProperty("serial").GetString());
    }

    [Fact]
    public void EveryFinding_PointsToAGlossaryEntry()
    {
        var keys = GlossaryKeys();
        var details = Enum.GetNames<SectorKind>().Concat(Enum.GetNames<StorageEventKind>()).Append(null);
        foreach (var code in Enum.GetValues<FindingCode>())
        {
            foreach (var detail in details)
            {
                var term = DiskText.Term(new DiskFinding(code, Severity.Warning) { Detail = detail });
                Assert.True(keys.Contains(term), $"{code}/{detail}: no glossary entry '{term}'.");
                Assert.NotEqual(code.ToString(), DiskText.Title(new DiskFinding(code, Severity.Warning) { Detail = detail }));
            }
        }
    }

    [Fact]
    public void Catalog_ListsEveryCheckOnce_WithAGlossaryEntry()
    {
        var keys = GlossaryKeys();

        Assert.Equal(Enum.GetValues<FindingCode>().Order(), DiskText.Rules.Select(r => r.Code).Order());
        Assert.All(DiskText.Rules, r =>
        {
            Assert.Contains(r.Term, keys);
            Assert.NotEmpty(r.Levels);
            Assert.False(string.IsNullOrWhiteSpace(r.Condition));
        });

        using var json = JsonDocument.Parse(Data(DiskHtmlReport.Render(Report(Disk("W9ALVXSC", "ST1000DM010-2EP1")))));
        Assert.Equal(DiskText.Rules.Count, json.RootElement.GetProperty("rules").GetArrayLength());
    }

    [Fact]
    public void Thresholds_AreMarkedUnread_WithoutPassThrough()
    {
        using var json = JsonDocument.Parse(Data(DiskHtmlReport.Render(Report(Disk("W9ALVXSC", "ST1000DM010-2EP1")))));

        Assert.False(json.RootElement.GetProperty("disks")[0].GetProperty("smartThresholdsRead").GetBoolean());
    }

    [Fact]
    public void Restarts_ReachThePage_ApartFromBoots()
    {
        using var json = JsonDocument.Parse(Data(DiskHtmlReport.Render(Report(Disk("W9ALVXSC", "ST1000DM010-2EP1")))));

        var step = json.RootElement.GetProperty("disks")[0].GetProperty("powerCycleSteps")[0];
        // The disk lost power on its own in this interval, so its restart tells nothing either way.
        Assert.Equal((3, 1, 0L, 21L, false), (step.GetProperty("machineStarts").GetInt32(), step.GetProperty("restarts").GetInt32(),
            step.GetProperty("atRestart").GetInt64(), step.GetProperty("unexplained").GetInt64(), step.GetProperty("tellsRestarts").GetBoolean()));
        Assert.Equal(["Boot", "Restart"], json.RootElement.GetProperty("machine").GetProperty("powerEvents").EnumerateArray()
            .Select(p => p.GetProperty("kind").GetString()));

        // The disk's events inside the interval, to show when it lost power.
        var burst = Assert.Single(step.GetProperty("events").EnumerateArray());
        Assert.Equal(("NotReady", 14), (burst.GetProperty("kind").GetString(), burst.GetProperty("count").GetInt32()));
    }

    [Fact]
    public void HistoryProblem_ReachesThePage_WithoutThePath()
    {
        var problem = new DonO.Core.FileProblem(DonO.Core.FileProblemKind.Other, @"I/O error on C:\Users\Someone\history.jsonl");
        var report = Report(Disk("W9ALVXSC", "ST1000DM010-2EP1")) with
        {
            HistoryPath = @"C:\Users\Someone\history.jsonl",
            HistoryReadProblem = problem,
            HistoryWriteProblem = problem,
        };
        var html = DiskHtmlReport.Render(report);
        using var json = JsonDocument.Parse(Data(html));

        var history = json.RootElement.GetProperty("history");
        Assert.Equal("lỗi khi đọc ghi file", history.GetProperty("readProblem").GetString());
        Assert.False(history.TryGetProperty("writeProblem", out _));
        Assert.True(history.GetProperty("unsaved").GetBoolean());
        Assert.DoesNotContain("Someone", Data(html), StringComparison.Ordinal);
    }

    [Fact]
    public void EveryTermThePageUses_IsInTheGlossary()
    {
        var template = DiskHtmlReport.Template();
        var keys = GlossaryKeys();
        var used = TermCalls().Matches(template).Select(m => m.Groups[1].Value)
            .Concat(TermFields().Matches(template).Select(m => m.Groups[1].Value))
            .Concat(SmartTerms().Matches(template).Select(m => m.Groups[1].Value))
            .Distinct().ToList();

        Assert.True(used.Count > 40, $"Only {used.Count} terms found: the patterns no longer match the template.");
        Assert.All(used, key => Assert.Contains(key, keys));
    }

    private static HashSet<string> GlossaryKeys() => [.. GlossaryEntries().Matches(DiskHtmlReport.Template()).Select(m => m.Groups[1].Value)];

    [Fact]
    public void SmartAttributes_CarryTheirMeaningOnThisDisk()
    {
        var data = new byte[512];
        foreach (var (i, id, raw) in new[] { (0, SmartId.PowerCycles, 900), (1, SmartId.PowerOffRetracts, 500), (2, SmartId.LoadCycles, 500), (3, (byte)0x99, 7) })
        {
            data[2 + i * 12] = id;
            data[2 + i * 12 + 3] = 100;
            BitConverter.GetBytes(raw).CopyTo(data, 2 + i * 12 + 5);
        }

        var disk = Disk("S1", "SOMEVENDOR X1000") with { Smart = SmartTable.Parse(data, []), SmartSource = SmartSource.PassThrough };
        using var json = JsonDocument.Parse(Data(DiskHtmlReport.Render(Report(disk))));
        var rows = json.RootElement.GetProperty("disks")[0].GetProperty("smart").EnumerateArray()
            .ToDictionary(r => r.GetProperty("id").GetInt32(), r => r.GetProperty("info"));

        // C0 equals C1 on a hard disk: not a power-loss counter, whatever its common name.
        Assert.Equal("Số lần thu đầu đọc (trùng C1)", rows[0xC0].GetProperty("name").GetString());
        Assert.Contains("không phải số lần mất điện", rows[0xC0].GetProperty("note").GetString(), StringComparison.Ordinal);
        Assert.Equal("Unknown", rows[0x99].GetProperty("status").GetString());
        Assert.Equal("Common", rows[0x0C].GetProperty("status").GetString());

        // The row each counter is read from, so a finding on the counter marks that row; C0 here counts nothing DonO follows.
        var roles = json.RootElement.GetProperty("disks")[0].GetProperty("smart").EnumerateArray()
            .ToDictionary(r => r.GetProperty("id").GetInt32(), r => r.TryGetProperty("role", out var role) ? role.GetString() : null);
        Assert.Equal("PowerCycles", roles[0x0C]);
        Assert.Null(roles[0xC0]);
        Assert.Null(roles[0x99]);
        Assert.False(json.RootElement.GetProperty("disks")[0].TryGetProperty("smartFamily", out _));
        Assert.NotEmpty(json.RootElement.GetProperty("smartCatalog").GetProperty("families").EnumerateArray());
    }

    private static string Data(string html)
    {
        const string open = "<script type=\"application/json\" id=\"data\">";
        var start = html.IndexOf(open, StringComparison.Ordinal) + open.Length;
        return html[start..html.IndexOf("</script>", start, StringComparison.Ordinal)];
    }

    private static DiskHealthReport Report(DiskReading disk)
    {
        var finding = new DiskFinding(FindingCode.Disconnected, Severity.Critical)
        {
            Count = 2,
            Since = Now.AddDays(-1),
            Until = Now.AddHours(-2),
            Times = [Now.AddDays(-1), Now.AddHours(-2)],
        };
        var health = new DiskHealth(disk, HealthLevel.Critical, [finding], new DiskSnapshot(Now, disk.Serial, DiskSnapshot.DonOSource, disk.Counters!))
        {
            History = [new DiskSnapshot(Now.AddDays(-3), disk.Serial, DiskSnapshot.CrystalDiskInfoSource, new DiskCounters { PowerCycles = 700 })],
            PowerCycleSteps =
            [
                new PowerCycleStep(Now.AddDays(-3), Now, 700, 724, 3, true)
                {
                    Restarts = 1,
                    Events = [new EventBurst(Now.AddHours(-5), Now.AddHours(-5), StorageEventKind.NotReady, 14)],
                },
            ],
            DailyEvents = [new DailyEventCount(DateOnly.FromDateTime(Now.Date), StorageEventKind.SurpriseRemoval, 2)],
        };
        return new DiskHealthReport(Now, Now.AddDays(-30), Now.AddDays(-35), false, [health], [])
        {
            PowerEvents = [new PowerEvent(Now.AddDays(-2), PowerEventKind.Boot), new PowerEvent(Now.AddDays(-1), PowerEventKind.Restart)],
        };
    }

    private static DiskReading Disk(string serial, string model) =>
        new(0, model, serial, "CC43", StorageBus.Sas, DiskKind.HardDisk, false, 1_000_204_886_016,
            [new VolumeReading("J:", "MyHDD", "NTFS", 1_000_186_310_656, 6_456_369_152)],
            null, SmartSource.None, SmartMissingReason.NeedsElevation, null, null,
            new DiskCounters { PowerCycles = 724, PowerOnHours = 38285, TemperatureC = 32 });

    [GeneratedRegex(@"https?://[^\s""'<>)]+")]
    private static partial Regex Urls();

    [GeneratedRegex(@"\{ key: '([a-z0-9-]+)'")]
    private static partial Regex GlossaryEntries();

    [GeneratedRegex(@"\bterm\('([a-z0-9-]+)'")]
    private static partial Regex TermCalls();

    [GeneratedRegex(@"\bterm: '([a-z0-9-]+)'")]
    private static partial Regex TermFields();

    [GeneratedRegex(@", '([a-z0-9-]+)', '(?:count|vendor|temp)'\]")]
    private static partial Regex SmartTerms();
}

// SPDX-License-Identifier: GPL-3.0-or-later

namespace DonO.Cli.Tests;

/// <summary><c>dono-cli disks</c> writes its HTML report on every run, unless told not to or asked for JSON alone.</summary>
public class DisksSettingsTests
{
    [Fact]
    public void Report_IsWrittenByDefault_EvenWithoutHtml() => Assert.True(new DisksSettings().WritesHtml);

    [Fact]
    public void Json_WritesTheReport_OnlyWithHtml()
    {
        Assert.False(new DisksSettings { Json = true }.WritesHtml);
        Assert.True(new DisksSettings { Json = true, Html = "BaoCao" }.WritesHtml);
    }

    [Fact]
    public void Drives_AreLettersOrDiskNumbers_AndNoneMeansEveryDisk()
    {
        Assert.True(new DisksSettings().Selection.IsEmpty);
        var settings = new DisksSettings { Drives = ["j:", "F", "3"] };

        Assert.True(settings.Validate().Successful);
        Assert.Equal(['F', 'J'], settings.Selection.Letters);
        Assert.Equal([3], settings.Selection.Numbers);
        Assert.False(new DisksSettings { Drives = ["JF"] }.Validate().Successful);
    }

    [Fact]
    public void DrivesNotFound_AreNamed_BeforeTheHistoryNotes()
    {
        var now = DateTimeOffset.Now;
        var report = new DonO.Core.Disks.DiskHealthReport(now, now.AddDays(-30), null, false, [], [])
        {
            Selection = new(['J', 'K'], [9]),
            NotFound = new(['K'], [9]),
            HistoryPath = "history.jsonl",
        };

        var notes = DonO.Workflows.DiskCheck.Notes(report, save: true);

        Assert.Equal(2, notes.Count);
        Assert.True(notes[0].Warning);
        Assert.StartsWith("Không thấy K:, ổ số 9 trong máy", notes[0].Text, StringComparison.Ordinal);
        Assert.Equal((false, "Lịch sử ổ: history.jsonl"), notes[1]);
    }

    [Fact]
    public void NoHtml_WritesNothing_AndRefusesHtml()
    {
        Assert.False(new DisksSettings { NoHtml = true }.WritesHtml);
        Assert.True(new DisksSettings { NoHtml = true }.Validate().Successful);
        Assert.False(new DisksSettings { NoHtml = true, Html = "BaoCao" }.Validate().Successful);
    }
}

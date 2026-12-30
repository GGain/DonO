// SPDX-License-Identifier: GPL-3.0-or-later

using System.IO;
using DonO.App.Infrastructure;
using DonO.App.Pages;

namespace DonO.App.Tests;

/// <summary>The screens turn what the user ticked and typed into the same choices as dono-cli, or say why they cannot.</summary>
public sealed class PagesTests
{
    private static DisksPage Disks(params char[] letters) =>
        new(() => [.. letters.Select(l => new DriveChoice(l, "test"))]);

    [Fact]
    public void Navigation_HasEveryScreenOfTheDesign_AndTheDiskTools()
    {
        var shell = new Shell(() => []);

        Assert.Equal(
            ["Tổng quan", "Chi tiết", "Nâng cao", "Xác nhận", "Kết quả", "Ổ đĩa", "Dữ liệu trùng", "Khu cách ly & Lịch sử", "Cài đặt"],
            shell.Sections.Select(s => s.Title));
        Assert.IsType<DisksPage>(shell.Current.Page);
        Assert.All(shell.Sections.Where(s => s.Group == "Dọn dẹp"), s => Assert.IsType<ComingSoonPage>(s.Page));
    }

    [Fact]
    public void IndexLocationFollowsTheSameSelectionInBothViews()
    {
        var shell = new Shell(() => []);
        var dupes = shell.Sections.Select(s => s.Page).OfType<DupesPage>().Single();
        var settings = shell.Sections.Select(s => s.Page).OfType<SettingsPage>().Single();
        dupes.Cache = Path.GetTempPath();
        Assert.Equal(dupes.Cache, settings.Duplicates.EffectiveCache);
        dupes.ReportFolder = "reports";
        Assert.Equal(dupes.Cache, settings.Duplicates.EffectiveCache);
        dupes.ResetCache.Execute(null);
        Assert.Equal(DupesPage.DefaultCache, settings.Duplicates.EffectiveCache);
        dupes.Cache = " ";
        Assert.Equal(DupesPage.DefaultCache, settings.Duplicates.EffectiveCache);
    }

    [Fact]
    public void Disks_EveryDisk_IsAnEmptySelection()
    {
        var (selection, error) = Disks('C', 'J').Choice();

        Assert.Null(error);
        Assert.True(selection!.IsEmpty);
    }

    [Fact]
    public void Disks_TickedLetters_AndTypedNumbers_MakeTheSelection()
    {
        var page = Disks('C', 'F', 'J');
        page.AllDisks = false;
        page.Drives.Single(d => d.Letter == 'J').IsChecked = true;
        page.Drives.Single(d => d.Letter == 'F').IsChecked = true;
        page.Numbers = "3, 5";

        var (selection, error) = page.Choice();

        Assert.Null(error);
        Assert.Equal(['F', 'J'], selection!.Letters);
        Assert.Equal([3, 5], selection.Numbers);
    }

    [Theory]
    [InlineData("")]
    [InlineData("x9")]
    public void Disks_NothingOrSomethingUnknown_IsRefused(string numbers)
    {
        var page = Disks('C');
        page.AllDisks = false;
        page.Numbers = numbers;

        var (selection, error) = page.Choice();

        Assert.Null(selection);
        Assert.NotNull(error);
    }

    [Theory]
    [InlineData("30", 30)]
    [InlineData(" 7 ", 7)]
    [InlineData("0", null)]
    [InlineData("-3", null)]
    [InlineData("3651", null)]
    [InlineData("mười", null)]
    public void Disks_Days_AreAWholeNumberFromOneTo3650(string typed, int? expected)
    {
        var page = Disks();
        page.Days = typed;

        Assert.Equal(expected, page.DayCount());
    }

    [Fact]
    public void Dupes_Sizes_ReadLikeTheCli()
    {
        var page = new DupesPage(lastReport: null) { MinSize = "500KB", MinFolder = "2GB" };
        Assert.Equal((500L * 1024, 2L * 1024 * 1024 * 1024, (string?)null), page.Sizes());

        page.MinSize = "nhiều";
        Assert.NotNull(page.Sizes().Error);
    }

    [Fact]
    public void Dupes_ReadOn_NeedsLetters_AndGitOff()
    {
        var page = new DupesPage(lastReport: null) { ReadOn = "DE" };
        Assert.NotNull(page.ReadOnError());

        page.Git = false;
        Assert.Null(page.ReadOnError());

        page.ReadOn = "D:";
        Assert.NotNull(page.ReadOnError());

        page.ReadOn = string.Empty;
        page.Git = true;
        Assert.Null(page.ReadOnError());
    }

    [Fact]
    public void Dupes_Mode_SwitchesTheRunButton()
    {
        var page = new DupesPage(lastReport: null);
        Assert.Equal("Quét", page.RunText);

        page.IsCompare = true;
        Assert.Equal(DupesMode.Compare, page.Mode);
        Assert.False(page.IsAnalysis);
        Assert.Equal("So sánh", page.RunText);

        page.IsReport = true;
        Assert.True(page.IsAnalysis);
        Assert.Equal("Xuất báo cáo", page.RunText);
    }

    [Fact]
    public void Dupes_EarlierReport_OpensOnTheSuggestions_AndSaysItMayBeOld()
    {
        var path = Path.Combine(Path.GetTempPath(), $"trung-lap_{Guid.NewGuid():N}.html");
        File.WriteAllText(path, "<html></html>");
        try
        {
            var page = new DupesPage(path);
            Assert.True(page.LastReportShown);
            Assert.StartsWith("Lần quét trước: ", page.LastReportText, StringComparison.Ordinal);
            Assert.Null(page.ReportPath);

            page.ShowLastReport.Execute(null);

            Assert.Equal(path, page.ReportPath);
            Assert.Equal("goi-y", page.ReportTab);
            Assert.True(page.ReportKept);
            Assert.False(page.LastReportShown);
            Assert.Contains(page.Notes, n => n.Text.Contains("Quét lại trước khi xoá", StringComparison.Ordinal));
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    public void Dupes_EarlierReport_IsDatedLikeTheReport_WhenTheRunStarted()
    {
        Assert.Equal("00:25 14/12/2026", DupesPage.WrittenAt(@"C:\Bao cao\trung-lap_2026-12-14_00-25-30.html"));
    }

    [Fact]
    public void Dupes_NoEarlierReport_OffersNothing()
    {
        var page = new DupesPage(lastReport: null);

        Assert.False(page.LastReportShown);
        Assert.False(page.ShowLastReport.CanExecute(null));
    }

    [Fact]
    public void LineWriter_HandsOverWholeLines()
    {
        var lines = new List<string>();
        using var writer = new LineWriter(lines.Add);

        writer.Write("[00:00:01] một");
        writer.WriteLine(" phần");
        writer.Write("hai\r\nba\n");

        Assert.Equal(["[00:00:01] một phần", "hai", "ba"], lines);
    }
}

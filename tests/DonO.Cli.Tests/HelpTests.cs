// SPDX-License-Identifier: GPL-3.0-or-later

using Spectre.Console;
using Spectre.Console.Cli;

namespace DonO.Cli.Tests;

/// <summary>The help says what each command must be given, which options are worth using, and which take a value.</summary>
public class HelpTests
{
    [Fact]
    public void DisksHelp_SaysWhatToGive()
    {
        var text = Help("disks", "--help");

        Assert.Contains("CẦN NHẬP GÌ:", text, StringComparison.Ordinal);
        Assert.Contains("[DRIVES]", text, StringComparison.Ordinal);
        Assert.Contains("dono-cli disks J F --history history.jsonl", text, StringComparison.Ordinal);
        foreach (var option in new[] { "--history <FILE>", "--html <PATH>", "--no-html", "--days <N>", "--no-save", "--json" })
        {
            Assert.Contains(option, text, StringComparison.Ordinal);
        }

        Assert.Contains("Nên dùng.", text, StringComparison.Ordinal);
        Assert.Contains(@"Documents\DonO", text, StringComparison.Ordinal);
        Assert.Contains("dono-cli disks --history history.jsonl --html BaoCao", text, StringComparison.Ordinal);
    }

    [Fact]
    public void MainHelp_ListsDisks_AndPointsToItsHelp()
    {
        var text = Help("--help");

        Assert.Contains("disks", text, StringComparison.Ordinal);
        Assert.Contains("dono-cli disks --help", text, StringComparison.Ordinal);
        Assert.DoesNotContain("CẦN NHẬP GÌ:", text, StringComparison.Ordinal);
    }

    [Fact]
    public void DupesScanHelp_SaysWhatToGive_AndThatNothingIsDeleted()
    {
        var text = Help("dupes", "scan", "--help");

        Assert.Contains("CẦN NHẬP GÌ:", text, StringComparison.Ordinal);
        foreach (var option in new[] { "--out <DIR>", "--html <PATH>", "--disk-history <FILE>", "--verify", "--read-failing-disks", "--min-size <SIZE>" })
        {
            Assert.Contains(option, text, StringComparison.Ordinal);
        }

        Assert.DoesNotContain("--read-on", text, StringComparison.Ordinal);
        Assert.Contains(@"dono-cli dupes scan D:\ E:\", text, StringComparison.Ordinal);
        Assert.Contains("mọi ổ cố định", text, StringComparison.Ordinal);
        Assert.Contains("không xoá gì", text, StringComparison.Ordinal);
    }

    [Fact]
    public void DupesReportAndCompareHelp_SayWhatToGive()
    {
        var report = Help("dupes", "report", "--help");
        Assert.Contains("CẦN NHẬP GÌ:", report, StringComparison.Ordinal);
        Assert.Contains("--read-on <DRIVES>", report, StringComparison.Ordinal);

        var compare = Help("help", "dupes", "compare");
        Assert.Contains("CẦN NHẬP GÌ:", compare, StringComparison.Ordinal);
        Assert.Contains("Mã trả về", compare, StringComparison.Ordinal);
        Assert.Contains("--save [PATH]", compare, StringComparison.Ordinal);
    }

    [Fact]
    public void MainHelp_ListsDupes()
    {
        var text = Help("--help");

        Assert.Contains("dupes", text, StringComparison.Ordinal);
        Assert.Contains("dono-cli dupes scan --help", text, StringComparison.Ordinal);
    }

    [Fact]
    public void HelpWord_WorksLikeTheOption()
    {
        Assert.Equal(["disks", "--help"], DonOCli.Arguments(["help", "disks"]));
        Assert.Equal(["--help"], DonOCli.Arguments(["help"]));
        Assert.Equal(["disks", "--html", "help"], DonOCli.Arguments(["disks", "--html", "help"]));
        Assert.Contains("CẦN NHẬP GÌ:", Help("help", "disks"), StringComparison.Ordinal);
    }

    private static string Help(params string[] args)
    {
        using var writer = new StringWriter();
        var console = AnsiConsole.Create(new AnsiConsoleSettings
        {
            Out = new AnsiConsoleOutput(writer),
            Ansi = AnsiSupport.No,
            ColorSystem = ColorSystemSupport.NoColors,
            Interactive = InteractionSupport.No,
        });
        console.Profile.Width = 240;
        var app = new CommandApp();
        app.Configure(config =>
        {
            DonOCli.Configure(config);
            config.ConfigureConsole(console);
        });

        Assert.Equal(0, app.Run(DonOCli.Arguments(args)));
        return writer.ToString();
    }
}

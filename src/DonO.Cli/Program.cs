// SPDX-License-Identifier: GPL-3.0-or-later

using System.Text;
using DonO.Cli;
using DonO.Core;
using Spectre.Console;
using Spectre.Console.Cli;

Console.OutputEncoding = Encoding.UTF8;

var app = new CommandApp();
app.Configure(DonOCli.Configure);

// Ctrl+C stops a long scan cleanly: what was compared so far is kept for the next run.
using var cancellation = new CancellationTokenSource();
Console.CancelKeyPress += (_, e) =>
{
    e.Cancel = true;
    cancellation.Cancel();
};
return app.Run(DonOCli.Arguments(args), cancellation.Token);

/// <summary>The commands of dono-cli and their help, apart from Main so tests can run them.</summary>
internal static class DonOCli
{
    /// <summary>"dono-cli help" and "dono-cli help disks" are how many people ask; the parser only knows --help.</summary>
    public static string[] Arguments(string[] args) => args is ["help", .. var rest] ? [.. rest, "--help"] : args;

    public static void Configure(IConfigurator config)
    {
        config.SetApplicationName("dono-cli");
        config.SetHelpProvider(new DonOHelpProvider(config.Settings));
        config.AddExample(DisksCommand.Name);
        config.AddExample(DisksCommand.Name, "--history", "history.jsonl");
        config.AddExample(DupesCommands.Name, "scan", @"D:\", @"E:\");
        config.AddExample("help", DisksCommand.Name);
        config.AddCommand<VersionCommand>("version").WithDescription("Hiển thị phiên bản.");
        config.AddCommand<DisksCommand>(DisksCommand.Name)
            .WithDescription(
                "Thông tin và tình trạng các ổ đĩa: SMART, lỗi trong nhật ký Windows, ổ mất kết nối hay tự tắt bật. " +
                "Chỉ đọc, không đọc hay ghi dữ liệu trên ổ.")
            .WithExample(DisksCommand.Name)
            .WithExample(DisksCommand.Name, "--history", "history.jsonl")
            .WithExample(DisksCommand.Name, "J", "F", "--history", "history.jsonl")
            .WithExample(DisksCommand.Name, "--history", "history.jsonl", "--html", "BaoCao")
            .WithExample(DisksCommand.Name, "--days", "7", "--no-save")
            .WithExample(DisksCommand.Name, "--json");
        DupesCommands.Configure(config);
    }
}

internal sealed class VersionCommand : Command
{
    public override int Execute(CommandContext context, CancellationToken cancellationToken)
    {
        AnsiConsole.MarkupLine($"[bold]{ProductInfo.DisplayName}[/] {Markup.Escape(ProductInfo.Version)}");
        AnsiConsole.WriteLine(ProductInfo.Copyright);
        AnsiConsole.MarkupLine($"[dim]{Markup.Escape(ProductInfo.LicenseNotice)}[/]");
        return 0;
    }
}

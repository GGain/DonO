// SPDX-License-Identifier: GPL-3.0-or-later

using DonO.Core;
using DonO.Workflows;
using Spectre.Console;

namespace DonO.Cli;

/// <summary>A <see cref="FileProblem"/> on the console: the headline and its cause, then the advice dimmed.</summary>
internal static class ConsoleProblem
{
    public static void Print(string color, string headline, FileProblem problem)
    {
        AnsiConsole.MarkupLine($"[{color}]{Markup.Escape(headline)}:[/] {Markup.Escape(FileProblemText.Reason(problem))}");
        foreach (var line in FileProblemText.Advice(problem))
        {
            AnsiConsole.MarkupLine($"[dim]{Markup.Escape(line)}[/]");
        }
    }
}

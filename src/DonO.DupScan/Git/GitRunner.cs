// SPDX-License-Identifier: GPL-3.0-or-later

using System.Diagnostics;
using System.Text;

namespace DonO.DupScan.Git;

internal sealed class GitException(string message) : Exception(message);

/// <summary>
/// Runs git strictly read-only: no index refresh, no hooks, no fsmonitor, no network.
/// The git directory is passed explicitly, so a broken repository never falls back to its parent.
/// </summary>
internal sealed class GitRunner(string directory, bool bare, TimeSpan timeout)
{
    private static readonly string[] SafeOptions =
    [
        "--no-optional-locks",
        "-c", "core.fsmonitor=false",
        "-c", "core.hooksPath=NUL",
        "-c", "core.quotePath=false",
        "-c", "core.longPaths=true",
        "-c", "core.untrackedCache=false",
        "-c", "gc.auto=0",
        "-c", "log.showSignature=false",
    ];

    public static bool IsAvailable()
    {
        try
        {
            using var process = Process.Start(new ProcessStartInfo("git", "--version")
            {
                RedirectStandardOutput = true, UseShellExecute = false, CreateNoWindow = true,
            });
            process!.WaitForExit();
            return process.ExitCode == 0;
        }
        catch (System.ComponentModel.Win32Exception)
        {
            return false;
        }
    }

    /// <summary>Returns the output lines. Throws <see cref="GitException"/> when git fails or exceeds the time limit.</summary>
    public List<string> Run(params string[] arguments)
    {
        var start = new ProcessStartInfo("git")
        {
            WorkingDirectory = directory,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            RedirectStandardInput = true,
            StandardOutputEncoding = Encoding.UTF8,
            StandardErrorEncoding = Encoding.UTF8,
            UseShellExecute = false,
            CreateNoWindow = true,
        };
        start.Environment["GIT_OPTIONAL_LOCKS"] = "0";
        start.Environment["GIT_TERMINAL_PROMPT"] = "0";
        start.Environment["GIT_ALLOW_PROTOCOL"] = "none";
        start.Environment["LC_ALL"] = "C";
        foreach (var option in SafeOptions)
        {
            start.ArgumentList.Add(option);
        }

        start.ArgumentList.Add("--git-dir=" + (bare ? directory : Path.Combine(directory, ".git")));
        if (!bare)
        {
            start.ArgumentList.Add("--work-tree=" + directory);
        }

        foreach (var argument in arguments)
        {
            start.ArgumentList.Add(argument);
        }

        using var process = Process.Start(start) ?? throw new GitException("Không chạy được git.");
        process.StandardInput.Close();
        var errors = process.StandardError.ReadToEndAsync();
        var output = Task.Run(() =>
        {
            var lines = new List<string>();
            while (process.StandardOutput.ReadLine() is { } line)
            {
                lines.Add(line);
            }

            return lines;
        });
        if (!process.WaitForExit(timeout))
        {
            process.Kill(entireProcessTree: true);
            throw new GitException($"git {arguments[0]} chạy quá {timeout.TotalSeconds:0} giây.");
        }

        return process.ExitCode == 0
            ? output.Result
            : throw new GitException($"git {arguments[0]}: {errors.Result.Trim().Split('\n')[0]}");
    }

    public List<string> TryRun(params string[] arguments)
    {
        try
        {
            return Run(arguments);
        }
        catch (GitException)
        {
            return [];
        }
    }
}

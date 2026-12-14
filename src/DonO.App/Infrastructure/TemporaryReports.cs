// SPDX-License-Identifier: GPL-3.0-or-later

using System.IO;

namespace DonO.App.Infrastructure;

/// <summary>
/// Reports the user chose not to keep: written to the temporary folder only so that the window can show them,
/// and deleted when the window closes.
/// </summary>
public static class TemporaryReports
{
    private static readonly List<string> Files = [];
    private static readonly Lock Gate = new();

    /// <summary>A new file name in %TEMP%\DonO for a report of this <paramref name="kind"/>.</summary>
    public static string NewFile(string kind)
    {
        var folder = Path.Combine(Path.GetTempPath(), "DonO");
        Directory.CreateDirectory(folder);
        var path = Path.Combine(folder, $"{kind}_{Guid.NewGuid():N}.html");
        lock (Gate)
        {
            Files.Add(path);
        }

        return path;
    }

    public static void DeleteAll()
    {
        lock (Gate)
        {
            foreach (var file in Files)
            {
                try
                {
                    File.Delete(file);
                }
                catch (Exception e) when (e is IOException or UnauthorizedAccessException)
                {
                    // Still open somewhere: the temporary folder is cleaned by Windows later.
                }
            }

            Files.Clear();
        }
    }
}

/// <summary>A screen that can be busy with a long run.</summary>
public interface IRunning
{
    bool IsRunning { get; }

    /// <summary>Ends when the current run has stopped.</summary>
    Task Finished { get; }

    void Cancel();
}

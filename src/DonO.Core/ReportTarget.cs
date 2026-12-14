// SPDX-License-Identifier: GPL-3.0-or-later

using System.Globalization;

namespace DonO.Core;

/// <summary>
/// Where a command writes its reports. With no path from the user they go to <see cref="ProductInfo.ReportsDirectory"/>;
/// a folder from the user takes its place; a file from the user is used as it is.
/// In a folder, the name of a report carries the time of the run, so that reports pile up side by side and can be compared.
/// </summary>
public sealed class ReportTarget
{
    private readonly string? _file;
    private readonly string _stamp;

    private ReportTarget(string folder, string? file, DateTimeOffset time)
    {
        Folder = folder;
        _file = file;
        _stamp = Stamp(time);
    }

    /// <summary>The folder every report of the run goes to.</summary>
    public string Folder { get; }

    /// <summary>The user named the file of the main report.</summary>
    public bool IsExactFile => _file is not null;

    /// <summary>
    /// Reads the path the user gave, or null for none. A path is a folder when it exists as one, ends with a separator,
    /// or has no extension; otherwise it is a file. Relative paths start from the current folder.
    /// </summary>
    /// <exception cref="ArgumentException">The path is not valid.</exception>
    /// <exception cref="NotSupportedException">The path is not valid.</exception>
    /// <exception cref="PathTooLongException">The path is too long.</exception>
    public static ReportTarget Resolve(string? requested, DateTimeOffset time)
    {
        if (requested is null)
        {
            return new ReportTarget(ProductInfo.ReportsDirectory, null, time);
        }

        var full = Path.GetFullPath(requested);
        var isFolder = !File.Exists(full)
            && (Directory.Exists(full) || Path.EndsInDirectorySeparator(requested) || Path.GetExtension(full).Length == 0);
        return isFolder
            ? new ReportTarget(Path.TrimEndingDirectorySeparator(full), null, time)
            : new ReportTarget(Path.GetDirectoryName(full)!, full, time);
    }

    /// <summary>The time part of report names, for example 2026-12-13_14-30-05: sorting by name sorts by time.</summary>
    public static string Stamp(DateTimeOffset time) =>
        time.ToLocalTime().ToString("yyyy-MM-dd_HH-mm-ss", CultureInfo.InvariantCulture);

    /// <summary>The main report: the file the user named, or <c>kind_time.extension</c> in <see cref="Folder"/>.</summary>
    public string Main(string kind, string extension) => _file ?? Path.Combine(Folder, $"{kind}_{_stamp}{extension}");

    /// <summary>
    /// Another report of the same run, written beside the main one: <c>kind_time.extension</c>,
    /// or <c>name_kind.extension</c> when the user named the main file.
    /// </summary>
    public string Related(string kind, string extension) => _file is null
        ? Path.Combine(Folder, $"{kind}_{_stamp}{extension}")
        : Path.Combine(Folder, $"{Path.GetFileNameWithoutExtension(_file)}_{kind}{extension}");
}

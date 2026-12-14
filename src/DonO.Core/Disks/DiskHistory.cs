// SPDX-License-Identifier: GPL-3.0-or-later

using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace DonO.Core.Disks;

/// <summary>
/// DonO's own record of disk counters, one JSON object per line in %LOCALAPPDATA%\DonO\disks\history.jsonl.
/// Counters only make sense over time: a power-cycle count of 724 says nothing, a rise of 17 in two days does.
/// </summary>
public sealed class DiskHistoryStore(string path)
{
    /// <summary>A new line is written when a counter changed, or at least this often while the disk is seen.</summary>
    public static readonly TimeSpan KeepAliveInterval = TimeSpan.FromHours(12);

    private static readonly JsonSerializerOptions Json = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    };

    public static string DefaultPath => System.IO.Path.Combine(ProductInfo.UserDataDirectory, "disks", "history.jsonl");

    /// <summary>Full path: a bare file name such as "history.jsonl" is in the current folder.</summary>
    public string Path { get; } = System.IO.Path.GetFullPath(path);

    public IReadOnlyList<DiskSnapshot> Load()
    {
        if (!File.Exists(Path))
        {
            return [];
        }

        var snapshots = new List<DiskSnapshot>();
        foreach (var line in File.ReadLines(Path, Encoding.UTF8))
        {
            if (string.IsNullOrWhiteSpace(line))
            {
                continue;
            }

            try
            {
                if (JsonSerializer.Deserialize<Line>(line, Json) is { Serial.Length: > 0, Counters: not null } entry)
                {
                    snapshots.Add(new DiskSnapshot(entry.Time, entry.Serial, DiskSnapshot.DonOSource, entry.Counters));
                }
            }
            catch (JsonException)
            {
                // A line cut by a power loss: skip it, keep the rest.
            }
        }

        return snapshots;
    }

    /// <summary>Like <see cref="Load"/>, but a file that cannot be read gives an empty history and the reason, so the check still runs.</summary>
    public IReadOnlyList<DiskSnapshot> TryLoad(out FileProblem? problem)
    {
        try
        {
            problem = null;
            return Load();
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            problem = FileProblem.From(e);
            return [];
        }
    }

    /// <summary>Like <see cref="Append"/>, but returns why the lines could not be written instead of throwing. Never writes elsewhere.</summary>
    public FileProblem? TryAppend(IEnumerable<DiskSnapshot> snapshots)
    {
        try
        {
            Append(snapshots);
            return null;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return FileProblem.From(e);
        }
    }

    /// <summary>The readings worth keeping: the first of a disk, a changed counter, or the keep-alive interval passed.</summary>
    public static IReadOnlyList<DiskSnapshot> Worth(IReadOnlyList<DiskSnapshot> history, IEnumerable<DiskSnapshot> readings) =>
        [.. readings.Where(reading =>
            history.Where(s => s.Serial == reading.Serial).MaxBy(s => s.Time) is not { } last
            || !last.Counters.SameCountsAs(reading.Counters)
            || reading.Time - last.Time >= KeepAliveInterval)];

    public void Append(IEnumerable<DiskSnapshot> snapshots)
    {
        var lines = snapshots.Select(s => JsonSerializer.Serialize(new Line(s.Time, s.Serial, s.Counters), Json)).ToList();
        if (lines.Count == 0)
        {
            return;
        }

        Directory.CreateDirectory(System.IO.Path.GetDirectoryName(Path)!);
        using var stream = new FileStream(Path, FileMode.Append, FileAccess.Write, FileShare.Read);
        using var writer = new StreamWriter(stream, new UTF8Encoding(false));
        foreach (var line in lines)
        {
            writer.WriteLine(line);
        }

        writer.Flush();
        stream.Flush(flushToDisk: true);
    }

    private sealed record Line(DateTimeOffset Time, string Serial, DiskCounters? Counters);
}

/// <summary>
/// Reads the history CrystalDiskInfo keeps in its Smart folder, one folder per disk named model + serial.
/// Each CSV holds "yyyy/MM/dd HH:mm:ss,value" lines, written when the value changed at one of its refreshes.
/// CrystalDiskInfo runs elevated, so this is often the only history for disks behind a SAS card.
/// </summary>
public static class CrystalDiskInfoHistory
{
    private static readonly (string File, Func<DiskCounters, long, DiskCounters> Set)[] Counters =
    [
        ("PowerOnCount.csv", (c, v) => c with { PowerCycles = v }),
        ("PowerOnHours.csv", (c, v) => c with { PowerOnHours = v }),
        ("ReallocatedSectorsCount.csv", (c, v) => c with { Reallocated = v }),
        ("CurrentPendingSectorCount.csv", (c, v) => c with { Pending = v }),
        ("UncorrectableSectorCount.csv", (c, v) => c with { OfflineUncorrectable = v }),
        ("Temperature.csv", (c, v) => c with { TemperatureC = (int)v }),
    ];

    /// <summary>The Smart folders of the usual installs.</summary>
    public static IEnumerable<string> DefaultFolders()
    {
        foreach (var programs in new[] { Environment.SpecialFolder.ProgramFiles, Environment.SpecialFolder.ProgramFilesX86 })
        {
            var root = Environment.GetFolderPath(programs);
            if (root.Length == 0 || !Directory.Exists(root))
            {
                continue;
            }

            foreach (var install in Directory.EnumerateDirectories(root, "CrystalDiskInfo*"))
            {
                var smart = System.IO.Path.Combine(install, "Smart");
                if (Directory.Exists(smart))
                {
                    yield return smart;
                }
            }
        }
    }

    /// <summary>Snapshots for the given serials, from every Smart folder found.</summary>
    public static IReadOnlyList<DiskSnapshot> Load(IEnumerable<string> smartFolders, IEnumerable<string> serials)
    {
        var wanted = serials.Where(s => s.Length > 0).Distinct().ToList();
        var snapshots = new List<DiskSnapshot>();
        foreach (var folder in smartFolders)
        {
            foreach (var diskFolder in SafeEnumerate(folder))
            {
                var name = System.IO.Path.GetFileName(diskFolder);
                if (wanted.FirstOrDefault(serial => name.EndsWith(serial, StringComparison.OrdinalIgnoreCase)) is { } serial)
                {
                    snapshots.AddRange(LoadDisk(diskFolder, serial));
                }
            }
        }

        return snapshots;
    }

    /// <summary>
    /// Every time any counter was written becomes a snapshot. The other counters keep their last written value,
    /// because CrystalDiskInfo only writes a value when it changed.
    /// </summary>
    public static IReadOnlyList<DiskSnapshot> LoadDisk(string diskFolder, string serial)
    {
        var series = new List<(int Counter, DateTimeOffset Time, long Value)>();
        for (var i = 0; i < Counters.Length; i++)
        {
            var file = System.IO.Path.Combine(diskFolder, Counters[i].File);
            if (!File.Exists(file))
            {
                continue;
            }

            try
            {
                foreach (var line in File.ReadLines(file))
                {
                    if (ParseLine(line) is { } point)
                    {
                        series.Add((i, point.Time, point.Value));
                    }
                }
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                // Borrowed history is a help, not a need: a file CrystalDiskInfo holds open is left out of this run.
            }
        }

        var snapshots = new List<DiskSnapshot>();
        var current = new DiskCounters();
        foreach (var moment in series.OrderBy(p => p.Time).GroupBy(p => p.Time))
        {
            foreach (var point in moment)
            {
                current = Counters[point.Counter].Set(current, point.Value);
            }

            snapshots.Add(new DiskSnapshot(moment.Key, serial, DiskSnapshot.CrystalDiskInfoSource, current));
        }

        return snapshots;
    }

    internal static (DateTimeOffset Time, long Value)? ParseLine(string line)
    {
        var comma = line.IndexOf(',');
        if (comma < 0
            || !DateTime.TryParseExact(line[..comma], "yyyy/MM/dd HH:mm:ss", CultureInfo.InvariantCulture, DateTimeStyles.AssumeLocal, out var local)
            || !long.TryParse(line.AsSpan(comma + 1).Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var value))
        {
            return null;
        }

        return (new DateTimeOffset(local), value);
    }

    private static IEnumerable<string> SafeEnumerate(string folder)
    {
        try
        {
            return Directory.GetDirectories(folder);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return [];
        }
    }
}

// SPDX-License-Identifier: GPL-3.0-or-later

using DonO.DupScan.Hashing;
using DonO.DupScan.Indexing;

namespace DonO.DupScan.Analysis;

internal enum FileHealth
{
    /// <summary>The format has no signature we know, or the file could not be opened.</summary>
    Unknown,

    /// <summary>The file starts as its format requires. The rest was not checked.</summary>
    GoodStart,

    /// <summary>The file does not start as its format requires: it is damaged.</summary>
    BadStart,
}

/// <param name="Content">Equal numbers mean equal content within one conflict.</param>
internal readonly record struct ConflictCopy(int File, int Content, FileHealth Health);

/// <summary>
/// Copies that agree on name, size and write time, yet differ in content. Editing changes the write time,
/// so one of the copies is probably damaged.
/// </summary>
internal sealed record Conflict(IReadOnlyList<ConflictCopy> Copies);

/// <summary>
/// Equal name, size and time do not prove a common origin: two cameras writing at the same moment produce that too.
/// A conflict therefore also needs a damaged start, or folders that otherwise hold the same files.
/// </summary>
internal sealed class ConflictFinder(FileIndex index, HashCache cache, HashScheduler scheduler, DiskAccess access)
{
    private static readonly Dictionary<string, (int Offset, byte[][] Values)> Signatures = new(StringComparer.OrdinalIgnoreCase)
    {
        [".jpg"] = (0, [[0xFF, 0xD8, 0xFF]]),
        [".jpeg"] = (0, [[0xFF, 0xD8, 0xFF]]),
        [".png"] = (0, [[0x89, 0x50, 0x4E, 0x47]]),
        [".tif"] = (0, ["II*\0"u8.ToArray(), "MM\0*"u8.ToArray()]),
        [".arw"] = (0, ["II*\0"u8.ToArray()]),
        [".nef"] = (0, ["II*\0"u8.ToArray(), "MM\0*"u8.ToArray()]),
        [".bmp"] = (0, ["BM"u8.ToArray()]),
        [".pdf"] = (0, ["%PDF"u8.ToArray()]),
        [".rar"] = (0, ["Rar!"u8.ToArray()]),
        [".7z"] = (0, [[0x37, 0x7A, 0xBC, 0xAF]]),
        [".zip"] = (0, ["PK"u8.ToArray()]),
        [".docx"] = (0, ["PK"u8.ToArray()]),
        [".xlsx"] = (0, ["PK"u8.ToArray()]),
        [".pptx"] = (0, ["PK"u8.ToArray()]),
        [".mp4"] = (4, ["ftyp"u8.ToArray()]),
        [".exe"] = (0, ["MZ"u8.ToArray()]),
        [".dll"] = (0, ["MZ"u8.ToArray()]),
    };

    public List<Conflict> Find(long minHashSize)
    {
        var conflicts = new List<(string Folders, Conflict Conflict)>();
        var balance = new Dictionary<string, int>();
        var candidates = Enumerable.Range(0, index.Files.Count)
            .Where(i => index.Files[i] is { Traits: FileTraits.None, LastWriteTimeUtc: > 0 } f
                && f.Size >= minHashSize
                && (index.Dirs[f.Dir].Zone & Zone.RecycleBin) == 0)
            .GroupBy(i => (index.Files[i].Size, index.Files[i].LastWriteTimeUtc, Name: index.Files[i].Name.ToUpperInvariant()));
        foreach (var group in candidates)
        {
            // A file without a hash could not be read: nothing is known about its content.
            var files = group.Where(i => cache.TryGet(scheduler.KeyOf(i, HashKind.Sample), out _)).ToList();
            if (files.Count < 2)
            {
                continue;
            }

            var kind = files.All(i => cache.TryGet(scheduler.KeyOf(i, HashKind.Full), out _)) ? HashKind.Full : HashKind.Sample;
            var contents = files.Select(i => cache.TryGet(scheduler.KeyOf(i, kind), out var hash) ? hash : default).ToList();
            var distinct = contents.Distinct().ToList();
            var folders = string.Join('|', files.Select(i => index.Files[i].Dir).Order());
            balance[folders] = balance.GetValueOrDefault(folders) + (distinct.Count == 1 ? 1 : -1);
            if (distinct.Count > 1)
            {
                conflicts.Add((folders, new Conflict(
                    files.Select((file, i) => new ConflictCopy(file, distinct.IndexOf(contents[i]), CheckStart(file))).ToList())));
            }
        }

        return conflicts
            .Where(c => balance[c.Folders] > 0 || c.Conflict.Copies.Any(copy => copy.Health == FileHealth.BadStart))
            .Select(c => c.Conflict)
            .ToList();
    }

    private FileHealth CheckStart(int file)
    {
        if (!scheduler.MayRead(file) || !Signatures.TryGetValue(Path.GetExtension(index.Files[file].Name), out var signature))
        {
            return FileHealth.Unknown;
        }

        var path = index.GetFilePath(file);
        try
        {
            var start = FileHasher.ReadStart(path, signature.Offset + signature.Values[0].Length);
            return signature.Values.Any(v => start.AsSpan(signature.Offset).SequenceEqual(v)) ? FileHealth.GoodStart : FileHealth.BadStart;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or System.Security.SecurityException)
        {
            access.CheckDisk(path, e);
            return FileHealth.Unknown;
        }
    }
}

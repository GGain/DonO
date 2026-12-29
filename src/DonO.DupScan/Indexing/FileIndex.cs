// SPDX-License-Identifier: GPL-3.0-or-later

using System.Text;

namespace DonO.DupScan.Indexing;

/// <summary>Places whose files belong to a program. Duplicates there are normal and must not be cleaned by hand.</summary>
[Flags]
internal enum Zone : byte
{
    None = 0,
    GitInternals = 1,
    Dependencies = 2,
    InstalledApp = 4,
    RecycleBin = 8,

    /// <summary>Cache of a build tool or IDE (.vs, ipch, obj beside a project…): everything inside is made again.</summary>
    BuildCache = 16,

    /// <summary>Where a build writes its results (bin, build, Release… beside a project). People keep data there too, so each file is judged.</summary>
    BuildOutput = 32,
}

[Flags]
internal enum FileTraits : byte
{
    None = 0,

    /// <summary>Content lives in the cloud. Never opened, because that would download it.</summary>
    CloudPlaceholder = 1,

    /// <summary>Symbolic link or another reparse point.</summary>
    Link = 2,
}

internal enum RepoKind : byte
{
    Normal,

    /// <summary><c>.git</c> is a file: a linked worktree or a submodule of another repository.</summary>
    LinkedGitFile,
    Bare,
}

internal readonly record struct VolumeRecord(string Root, uint Serial, int DiskNumber, bool HasSeekPenalty, long TotalBytes, long FreeBytes);

/// <summary>A parent always has a smaller ID than its children, so a descending loop visits the tree bottom-up.</summary>
internal readonly record struct DirRecord(int Parent, int Volume, string Name, Zone Zone);

internal readonly record struct FileRecord(
    int Dir, string Name, long Size, long AllocationSize, long LastWriteTimeUtc, long FileId, FileTraits Traits);

internal readonly record struct RepoRecord(int Dir, RepoKind Kind);

public readonly record struct ScanError(string Path, string Message);

/// <summary>Metadata of every scanned file. Saved to disk so that later runs can skip the directory walk.</summary>
internal sealed class FileIndex
{
    private const int FormatVersion = 2;

    public DateTime CreatedUtc { get; set; } = DateTime.UtcNow;
    public List<string> Roots { get; } = [];
    public List<VolumeRecord> Volumes { get; } = [];
    public List<DirRecord> Dirs { get; } = [];
    public List<FileRecord> Files { get; } = [];
    public List<RepoRecord> Repos { get; } = [];
    public List<ScanError> Errors { get; } = [];
    public HashSet<int> FileRoots { get; } = [];
    public HashSet<int> IgnoredMatches { get; } = [];
    public List<RuleHit> Hits { get; } = [];
    public List<string> SkippedLinks { get; } = [];

    public string GetDirPath(int dir)
    {
        var parts = new Stack<string>();
        for (var current = dir; current >= 0; current = Dirs[current].Parent)
        {
            parts.Push(Dirs[current].Name);
        }

        var path = new StringBuilder(parts.Pop());
        foreach (var part in parts)
        {
            if (path[^1] != '\\')
            {
                path.Append('\\');
            }

            path.Append(part);
        }

        return path.ToString();
    }

    public string GetFilePath(int file)
    {
        var directory = GetDirPath(Files[file].Dir);
        if (FileRoots.Contains(Files[file].Dir)) return directory;
        return directory.EndsWith('\\') ? directory + Files[file].Name : directory + '\\' + Files[file].Name;
    }

    /// <summary>True when <paramref name="dir"/> is <paramref name="ancestor"/> or lies below it.</summary>
    public bool IsSameOrBelow(int dir, int ancestor)
    {
        while (dir > ancestor)
        {
            dir = Dirs[dir].Parent;
        }

        return dir == ancestor;
    }

    public void Save(string path)
    {
        var temporary = path + ".tmp";
        using (var writer = new BinaryWriter(new BufferedStream(File.Create(temporary), 1 << 20), Encoding.UTF8))
        {
            writer.Write(FormatVersion);
            writer.Write(CreatedUtc.Ticks);
            WriteAll(writer, Roots, static (w, r) => w.Write(r));
            WriteAll(writer, Volumes, static (w, v) =>
            {
                w.Write(v.Root);
                w.Write(v.Serial);
                w.Write(v.DiskNumber);
                w.Write(v.HasSeekPenalty);
                w.Write(v.TotalBytes);
                w.Write(v.FreeBytes);
            });
            WriteAll(writer, Dirs, static (w, d) =>
            {
                w.Write(d.Parent);
                w.Write(d.Volume);
                w.Write(d.Name);
                w.Write((byte)d.Zone);
            });
            WriteAll(writer, Files, static (w, f) =>
            {
                w.Write(f.Dir);
                w.Write(f.Name);
                w.Write(f.Size);
                w.Write(f.AllocationSize);
                w.Write(f.LastWriteTimeUtc);
                w.Write(f.FileId);
                w.Write((byte)f.Traits);
            });
            WriteAll(writer, Repos, static (w, r) =>
            {
                w.Write(r.Dir);
                w.Write((byte)r.Kind);
            });
            WriteAll(writer, Errors, static (w, e) =>
            {
                w.Write(e.Path);
                w.Write(e.Message);
            });
            WriteAll(writer, FileRoots.ToList(), static (w, id) => w.Write(id));
            WriteAll(writer, Hits, static (w, h) => { w.Write(h.Path); w.Write(h.Rule); w.Write(h.Bytes ?? -1); w.Write(h.File); });
            WriteAll(writer, SkippedLinks, static (w, s) => w.Write(s));
        }

        File.Move(temporary, path, overwrite: true);
    }

    public static FileIndex Load(string path)
    {
        using var reader = new BinaryReader(new BufferedStream(File.OpenRead(path), 1 << 20), Encoding.UTF8);
        var version = reader.ReadInt32();
        if (version is not (1 or FormatVersion))
        {
            throw new InvalidDataException($"Chỉ mục {path} thuộc phiên bản khác. Hãy quét lại.");
        }

        var index = new FileIndex { CreatedUtc = new DateTime(reader.ReadInt64(), DateTimeKind.Utc) };
        ReadAll(reader, index.Roots, static r => r.ReadString());
        ReadAll(reader, index.Volumes, static r => new VolumeRecord(
            r.ReadString(), r.ReadUInt32(), r.ReadInt32(), r.ReadBoolean(), r.ReadInt64(), r.ReadInt64()));
        ReadAll(reader, index.Dirs, static r => new DirRecord(r.ReadInt32(), r.ReadInt32(), r.ReadString(), (Zone)r.ReadByte()));
        ReadAll(reader, index.Files, static r => new FileRecord(
            r.ReadInt32(), r.ReadString(), r.ReadInt64(), r.ReadInt64(), r.ReadInt64(), r.ReadInt64(), (FileTraits)r.ReadByte()));
        ReadAll(reader, index.Repos, static r => new RepoRecord(r.ReadInt32(), (RepoKind)r.ReadByte()));
        ReadAll(reader, index.Errors, static r => new ScanError(r.ReadString(), r.ReadString()));
        if (version >= 2)
        {
            var ids = new List<int>();
            ReadAll(reader, ids, static r => r.ReadInt32());
            index.FileRoots.UnionWith(ids);
            ReadAll(reader, index.Hits, static r => new RuleHit(r.ReadString(), r.ReadString(), r.ReadInt64() is >= 0 and var size ? size : null, r.ReadInt32()));
        }
        ReadAll(reader, index.SkippedLinks, static r => r.ReadString());
        return index;
    }

    private static void WriteAll<T>(BinaryWriter writer, List<T> items, Action<BinaryWriter, T> write)
    {
        writer.Write(items.Count);
        foreach (var item in items)
        {
            write(writer, item);
        }
    }

    private static void ReadAll<T>(BinaryReader reader, List<T> items, Func<BinaryReader, T> read)
    {
        var count = reader.ReadInt32();
        items.Capacity = count;
        for (var i = 0; i < count; i++)
        {
            items.Add(read(reader));
        }
    }
}

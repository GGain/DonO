// SPDX-License-Identifier: GPL-3.0-or-later

using System.Buffers.Binary;

namespace DonO.DupScan.Hashing;

internal enum HashKind : byte
{
    /// <summary>First, middle and last block. Different hashes prove different files; equal hashes only suggest equal files.</summary>
    Sample = 1,

    /// <summary>Every byte.</summary>
    Full = 2,

    /// <summary>Not a hash: the compressed size of the sample. A plain sample is equal in unrelated files.</summary>
    Detail = 3,
}

/// <summary>Identity of a file version. Changing the content changes the size or the write time, so old hashes are not reused.</summary>
internal readonly record struct HashKey(uint VolumeSerial, long FileId, long Size, long LastWriteTimeUtc, HashKind Kind);

/// <summary>
/// Append-only store of computed hashes. Every hash is written as soon as it is known,
/// so an interrupted run continues where it stopped.
/// </summary>
internal sealed class HashCache : IDisposable
{
    private const int RecordSize = 4 + 8 + 8 + 8 + 1 + 16;

    private readonly Dictionary<HashKey, UInt128> _hashes = [];
    private FileStream? _file;
    public int Added { get; private set; }
    public int Loaded { get; }
    public int Removed { get; private set; }
    private readonly byte[] _record = new byte[RecordSize];

    private readonly bool _bulk;

    /// <param name="bulk">Buffer writes only while constructing the replacement cache.</param>
    /// <param name="path">Cache file, or null to keep the hashes in memory only.</param>
    public HashCache(string? path, bool bulk = false)
    {
        _bulk = bulk;
        if (path is null)
        {
            return;
        }

        _file = new FileStream(path, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.Read, 1 << 16);
        while (_file.ReadAtLeast(_record, RecordSize, throwOnEndOfStream: false) == RecordSize)
        {
            var key = new HashKey(
                BinaryPrimitives.ReadUInt32LittleEndian(_record),
                BinaryPrimitives.ReadInt64LittleEndian(_record.AsSpan(4)),
                BinaryPrimitives.ReadInt64LittleEndian(_record.AsSpan(12)),
                BinaryPrimitives.ReadInt64LittleEndian(_record.AsSpan(20)),
                (HashKind)_record[28]);
            _hashes[key] = BinaryPrimitives.ReadUInt128LittleEndian(_record.AsSpan(29));
        }

        // Drop a record cut in half by a crash.
        _file.SetLength(_file.Length / RecordSize * RecordSize);
        _file.Seek(0, SeekOrigin.End);
        Loaded = _hashes.Count;
    }

    public bool TryGet(HashKey key, out UInt128 hash)
    {
        lock (_hashes)
        {
            return _hashes.TryGetValue(key, out hash);
        }
    }

    public void Add(HashKey key, UInt128 hash)
    {
        lock (_hashes)
        {
            Added++;
            _hashes[key] = hash;
            if (_file is null)
            {
                return;
            }

            BinaryPrimitives.WriteUInt32LittleEndian(_record, key.VolumeSerial);
            BinaryPrimitives.WriteInt64LittleEndian(_record.AsSpan(4), key.FileId);
            BinaryPrimitives.WriteInt64LittleEndian(_record.AsSpan(12), key.Size);
            BinaryPrimitives.WriteInt64LittleEndian(_record.AsSpan(20), key.LastWriteTimeUtc);
            _record[28] = (byte)key.Kind;
            BinaryPrimitives.WriteUInt128LittleEndian(_record.AsSpan(29), hash);
            _file.Write(_record);
            if (!_bulk) _file.Flush();
        }
    }

    // Called only after a complete fresh scan. One output directory owns one snapshot.
    public void Compact(Indexing.FileIndex index)
    {
        if (_file is null || Loaded == 0) return;
        var live = new HashSet<HashKey>();
        foreach (var f in index.Files)
        {
            var serial = index.Volumes[index.Dirs[f.Dir].Volume].Serial;
            live.Add(new(serial, f.FileId, f.Size, f.LastWriteTimeUtc, HashKind.Sample));
        }
        var path = _file.Name;
        var temp = path + "." + Guid.NewGuid().ToString("N");
        if (_hashes.Keys.All(k => live.Contains(k with { Kind = HashKind.Sample }))) return;
        try
        {
            using (var clean = new HashCache(temp, bulk: true))
            {
                foreach (var (key, hash) in _hashes)
                {
                    if (live.Contains(key with { Kind = HashKind.Sample })) clean.Add(key, hash);
                    else Removed++;
                }
            }
            _file.Dispose();
            _file = null;
            File.Move(temp, path, overwrite: true);
        }
        finally { File.Delete(temp); }
    }

    public void Flush()
    {
        lock (_hashes)
        {
            _file?.Flush();
        }
    }

    public void Dispose() => _file?.Dispose();
}

// SPDX-License-Identifier: GPL-3.0-or-later

using DonO.DupScan.Indexing;

namespace DonO.DupScan.Hashing;

/// <summary>Hashes files with one work list per physical disk, so that the disks can be read independently.</summary>
internal sealed class HashScheduler(FileIndex index, HashCache cache, DiskAccess access, ProgressLog progress)
{
    /// <summary>Files that could not be read. They are never reported as duplicates.</summary>
    public int Unavailable { get; private set; }
    public int Reused { get; private set; }
    public List<ScanError> Errors { get; } = [];

    public HashKey KeyOf(int file, HashKind kind)
    {
        var record = index.Files[file];
        var serial = index.Volumes[index.Dirs[record.Dir].Volume].Serial;
        return new HashKey(serial, record.FileId, record.Size, record.LastWriteTimeUtc, kind);
    }

    public bool MayRead(int file) => access.MayRead(index.Volumes[index.Dirs[index.Files[file].Dir].Volume].Root);

    public void Run(IReadOnlyCollection<int> files, HashKind kind, CancellationToken cancellationToken)
    {
        var missing = new List<int>();
        foreach (var f in files)
        {
            if (cache.TryGet(KeyOf(f, kind), out _)) Reused++;
            else if (MayRead(f)) missing.Add(f);
            else Unavailable++;
        }
        if (missing.Count == 0)
        {
            return;
        }

        var totalBytes = missing.Sum(f => index.Files[f].Size);
        long doneFiles = 0, doneBytes = 0;
        var label = kind switch
        {
            HashKind.Full => "So toàn bộ nội dung",
            HashKind.Detail => "Kiểm tra mẫu có đủ chi tiết",
            _ => "So mẫu nội dung",
        };
        if (kind == HashKind.Full)
        {
            progress.Write("Cần đọc đủ: " + string.Join(", ", missing
                .GroupBy(f => index.Volumes[index.Dirs[index.Files[f].Dir].Volume].Root)
                .OrderBy(g => g.Key, StringComparer.Ordinal)
                .Select(g => $"{g.Key} {g.Count():N0} file {Format.Bytes(g.Sum(f => index.Files[f].Size))}")));
        }

        string Status() => kind == HashKind.Full
            ? $"{label}: {Interlocked.Read(ref doneFiles):N0}/{missing.Count:N0} file, {Format.Bytes(Interlocked.Read(ref doneBytes))}/{Format.Bytes(totalBytes)}"
            : $"{label}: {Interlocked.Read(ref doneFiles):N0}/{missing.Count:N0} file";

        using (progress.Track(Status))
        {
            access.Run(missing.GroupBy(DiskOf).Select(disk =>
            {
                // MFT order follows creation order, which is close to the order of the data on the platter.
                var work = disk.OrderBy(f => index.Dirs[index.Files[f].Dir].Volume)
                    .ThenBy(f => index.Files[f].FileId & 0xFFFF_FFFF_FFFF)
                    .ToArray();
                var next = -1;
                return new DiskJob(WorkerCount(work[0], kind), () =>
                {
                    int position;
                    while (!cancellationToken.IsCancellationRequested && !access.Stopped
                           && (position = Interlocked.Increment(ref next)) < work.Length)
                    {
                        HashOne(work[position], kind, bytes => Interlocked.Add(ref doneBytes, bytes), cancellationToken);
                        Interlocked.Increment(ref doneFiles);
                    }

                    cache.Flush();
                });
            }));
        }

        cancellationToken.ThrowIfCancellationRequested();
    }

    private int DiskOf(int file)
    {
        var volume = index.Dirs[index.Files[file].Dir].Volume;
        var disk = index.Volumes[volume].DiskNumber;
        return disk >= 0 ? disk : -1 - volume;
    }

    /// <summary>Two sample reads in flight let a hard disk reorder its seeks; two full reads would only make it thrash.</summary>
    private int WorkerCount(int file, HashKind kind) =>
        (index.Volumes[index.Dirs[index.Files[file].Dir].Volume].HasSeekPenalty, kind) switch
        {
            (true, HashKind.Full) => 1,
            (true, _) => 2,
            (false, HashKind.Full) => 4,
            (false, _) => 8,
        };

    private void HashOne(int file, HashKind kind, Action<long> onBytesRead, CancellationToken cancellationToken)
    {
        var path = index.GetFilePath(file);
        try
        {
            var size = index.Files[file].Size;
            var hash = kind switch
            {
                HashKind.Full => FileHasher.HashFull(path, size, onBytesRead, cancellationToken),
                HashKind.Detail => FileHasher.MeasureDetail(path, size),
                _ => FileHasher.HashSample(path, size),
            };
            cache.Add(KeyOf(file, kind), hash);
        }
        catch (OperationCanceledException)
        {
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or System.Security.SecurityException)
        {
            access.CheckDisk(path, e);
            lock (Errors)
            {
                Errors.Add(new ScanError(path, e.Message));
            }
        }
    }
}

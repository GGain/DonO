// SPDX-License-Identifier: GPL-3.0-or-later

using DonO.Native;

namespace DonO.DupScan.Indexing;

/// <summary>Walks the scan roots and records metadata only. No file is opened and no link is followed.</summary>
internal sealed class IndexBuilder(
    ZoneClassifier zones, IReadOnlyCollection<string> excludedPaths, DiskAccess access, ProgressLog progress, ScanRules? rules = null)
{
    private static readonly HashSet<string> SkippedNames =
        new(StringComparer.OrdinalIgnoreCase) { "System Volume Information" };

    private readonly HashSet<string> _excluded = new(excludedPaths, StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<int, string> _ignored = [];
    private readonly FileIndex _index = new();

    /// <summary>Replaced by tests to simulate a disk that stops responding.</summary>
    internal Func<string, List<DirectoryEntry>, int> ListDirectory { get; init; } = DirectoryReader.Read;

    public FileIndex Build(IEnumerable<string> roots, CancellationToken cancellationToken)
    {
        var queues = new Dictionary<int, DiskQueue>();
        foreach (var root in RemoveNestedRoots(roots))
        {
            var single = File.Exists(root);
            if ((single || Directory.Exists(root)) && File.GetAttributes(root).HasFlag(FileAttributes.ReparsePoint))
            {
                _index.SkippedLinks.Add(root);
                continue;
            }
            if (rules?.Match(root, !single, true) is { } excluded)
            {
                _index.Hits.Add(new(root, excluded, null));
                continue;
            }
            var volume = GetOrAddVolume(Path.GetPathRoot(root)!);
            var record = _index.Volumes[volume];
            _index.Roots.Add(root);
            _index.Dirs.Add(new DirRecord(-1, volume, root, ZoneOfPath(root)));

            var rootId = _index.Dirs.Count - 1;
            if (single) _index.FileRoots.Add(rootId);
            if (rules?.Match(root, !single, false) is { } protect) _ignored[rootId] = protect;

            // Partitions on one physical disk share a queue: reading them in parallel only makes a hard disk seek.
            var diskKey = record.DiskNumber >= 0 ? record.DiskNumber : -1 - volume;
            if (!queues.TryGetValue(diskKey, out var queue))
            {
                queues.Add(diskKey, queue = new DiskQueue(record.HasSeekPenalty ? 2 : Math.Min(Environment.ProcessorCount, 8)));
            }

            queue.Pending.Push((_index.Dirs.Count - 1, root));
        }

        using (progress.Track(() => $"Đọc danh mục: {_index.Files.Count:N0} file, {_index.Dirs.Count:N0} thư mục"))
        {
            access.Run(queues.Values.Select(q => new DiskJob(q.Workers, () => Work(q, cancellationToken))));
        }

        cancellationToken.ThrowIfCancellationRequested();
        return _index;
    }

    private static List<string> RemoveNestedRoots(IEnumerable<string> roots)
    {
        var result = new List<string>();
        foreach (var root in roots.Select(Path.GetFullPath)
                     .Select(p => p.Length > 3 ? p.TrimEnd('\\') : p)
                     .Distinct(StringComparer.OrdinalIgnoreCase)
                     .OrderBy(p => p.Length))
        {
            if (!result.Any(r => root.StartsWith(r.TrimEnd('\\') + '\\', StringComparison.OrdinalIgnoreCase)))
            {
                result.Add(root);
            }
        }

        return result;
    }

    private int GetOrAddVolume(string volumeRoot)
    {
        var existing = _index.Volumes.FindIndex(v => v.Root.Equals(volumeRoot, StringComparison.OrdinalIgnoreCase));
        if (existing >= 0)
        {
            return existing;
        }

        var traits = VolumeProbe.Probe(volumeRoot);
        var drive = new DriveInfo(volumeRoot);
        _index.Volumes.Add(new VolumeRecord(
            volumeRoot, traits.Serial, traits.DiskNumber, traits.HasSeekPenalty, drive.TotalSize, drive.TotalFreeSpace));
        return _index.Volumes.Count - 1;
    }

    private Zone ZoneOfPath(string root)
    {
        var zone = Zone.None;
        var current = Path.GetPathRoot(root)!;
        foreach (var part in root[current.Length..].Split('\\', StringSplitOptions.RemoveEmptyEntries))
        {
            current = Path.Combine(current, part);
            zone = zones.Classify(zone, part, current);
        }

        return zone;
    }

    private void Work(DiskQueue queue, CancellationToken cancellationToken)
    {
        var entries = new List<DirectoryEntry>(1024);
        var children = new List<(int Dir, string Path)>();
        while (queue.TryTake(out var item))
        {
            children.Clear();
            try
            {
                if (!cancellationToken.IsCancellationRequested && !access.Stopped)
                {
                    ReadDirectory(item.Dir, item.Path, entries, children);
                }
            }
            finally
            {
                queue.Complete(children);
            }
        }
    }

    private void ReadDirectory(int dir, string path, List<DirectoryEntry> entries, List<(int Dir, string Path)> children)
    {
        entries.Clear();
        var single = _index.FileRoots.Contains(dir);
        var error = ListDirectory(single ? Path.GetDirectoryName(path)! : path, entries);
        if (single)
        {
            entries.RemoveAll(e => e.IsDirectory || !e.Name.Equals(Path.GetFileName(path), StringComparison.OrdinalIgnoreCase));
            if (entries.Count != 1) error = 2;
        }
        if (error != 0)
        {
            access.CheckDisk(path, error, DirectoryReader.DescribeError(error));
        }

        var prefix = path.EndsWith('\\') ? path : path + '\\';

        // One lock per directory keeps the index consistent; the slow part (the disk) is outside of it.
        lock (_index)
        {
            if (error != 0)
            {
                _index.Errors.Add(new ScanError(path, DirectoryReader.DescribeError(error)));
            }

            var parent = _index.Dirs[dir];
            foreach (var entry in entries)
            {
                var full = single ? path : entry.IsDirectory || rules != null ? prefix + entry.Name : string.Empty;
                if (rules?.Match(full, entry.IsDirectory, true) is { } skip)
                {
                    _index.Hits.Add(new(full, skip, entry.IsDirectory ? null : entry.Size));
                    continue;
                }
                var ignore = _ignored.GetValueOrDefault(dir) ?? rules?.Match(full, entry.IsDirectory, false);
                if (entry.IsDirectory)
                {
                    var next = _index.Dirs.Count;
                    AddDirectory(dir, parent, full, entry, children);
                    if (_index.Dirs.Count > next && ignore != null) _ignored[next] = ignore;
                }
                else
                {
                    if (ignore != null) _index.Hits.Add(new(full, ignore, entry.Size, _index.Files.Count));
                    var traits = (entry.IsCloudPlaceholder ? FileTraits.CloudPlaceholder : 0) | (entry.IsLink ? FileTraits.Link : 0);
                    _index.Files.Add(new FileRecord(
                        dir, entry.Name, entry.Size, entry.AllocationSize, entry.LastWriteTimeUtc, entry.FileId, traits));
                }
            }

            if ((parent.Zone & (Zone.GitInternals | Zone.RecycleBin)) == 0 && DetectRepo(entries) is { } kind)
            {
                _index.Repos.Add(new RepoRecord(dir, kind));
            }
        }
    }

    private void AddDirectory(
        int parentId, DirRecord parent, string fullPath, DirectoryEntry entry, List<(int Dir, string Path)> children)
    {
        if (entry.IsLink)
        {
            _index.SkippedLinks.Add(fullPath);
            return;
        }

        if (SkippedNames.Contains(entry.Name) || _excluded.Contains(fullPath))
        {
            return;
        }

        _index.Dirs.Add(new DirRecord(parentId, parent.Volume, entry.Name, zones.Classify(parent.Zone, entry.Name, fullPath)));
        children.Add((_index.Dirs.Count - 1, fullPath));
    }

    private static RepoKind? DetectRepo(List<DirectoryEntry> entries)
    {
        bool head = false, objects = false, refs = false;
        foreach (var entry in entries)
        {
            switch (entry.Name)
            {
                case ".git":
                    return entry.IsDirectory ? RepoKind.Normal : RepoKind.LinkedGitFile;
                case "HEAD" when !entry.IsDirectory:
                    head = true;
                    break;
                case "objects" when entry.IsDirectory:
                    objects = true;
                    break;
                case "refs" when entry.IsDirectory:
                    refs = true;
                    break;
            }
        }

        return head && objects && refs ? RepoKind.Bare : null;
    }

    /// <summary>Depth-first work list of one physical disk: neighbouring folders are read one after another.</summary>
    private sealed class DiskQueue(int workers)
    {
        private int _active;

        public int Workers { get; } = workers;
        public Stack<(int Dir, string Path)> Pending { get; } = new();

        public bool TryTake(out (int Dir, string Path) item)
        {
            lock (Pending)
            {
                while (!Pending.TryPop(out item))
                {
                    if (_active == 0)
                    {
                        return false;
                    }

                    Monitor.Wait(Pending);
                }

                _active++;
                return true;
            }
        }

        public void Complete(List<(int Dir, string Path)> children)
        {
            lock (Pending)
            {
                for (var i = children.Count - 1; i >= 0; i--)
                {
                    Pending.Push(children[i]);
                }

                _active--;
                Monitor.PulseAll(Pending);
            }
        }
    }
}

// SPDX-License-Identifier: GPL-3.0-or-later

using DonO.DupScan.Indexing;

namespace DonO.DupScan.Analysis;

/// <summary>Recursive totals and fast subtree enumeration over a finished index.</summary>
internal sealed class FolderTree
{
    private readonly FileIndex _index;
    private readonly int[] _childStart;
    private readonly int[] _children;
    private readonly int[] _fileStart;
    private readonly int[] _files;

    public FolderTree(FileIndex index)
    {
        _index = index;
        var dirCount = index.Dirs.Count;
        TotalBytes = new long[dirCount];
        TotalFiles = new int[dirCount];
        foreach (var file in index.Files)
        {
            TotalBytes[file.Dir] += file.Size;
            TotalFiles[file.Dir]++;
        }

        for (var dir = dirCount - 1; dir >= 0; dir--)
        {
            if (index.Dirs[dir].Parent is >= 0 and var parent)
            {
                TotalBytes[parent] += TotalBytes[dir];
                TotalFiles[parent] += TotalFiles[dir];
            }
        }

        (_childStart, _children) = BuildBuckets(dirCount, dirCount, d => index.Dirs[d].Parent);
        (_fileStart, _files) = BuildBuckets(dirCount, index.Files.Count, f => index.Files[f].Dir);
    }

    public long[] TotalBytes { get; }

    public int[] TotalFiles { get; }

    public ReadOnlySpan<int> ChildrenOf(int dir) => _children.AsSpan(_childStart[dir].._childStart[dir + 1]);

    public ReadOnlySpan<int> FilesIn(int dir) => _files.AsSpan(_fileStart[dir].._fileStart[dir + 1]);

    /// <summary>All files below <paramref name="dir"/>, leaving out the subtree <paramref name="except"/> (-1 for none).</summary>
    public IEnumerable<int> FilesBelow(int dir, int except = -1)
    {
        var pending = new Stack<int>([dir]);
        while (pending.TryPop(out var current))
        {
            if (current == except)
            {
                continue;
            }

            for (var i = _fileStart[current]; i < _fileStart[current + 1]; i++)
            {
                yield return _files[i];
            }

            for (var i = _childStart[current]; i < _childStart[current + 1]; i++)
            {
                pending.Push(_children[i]);
            }
        }
    }

    /// <summary>The direct child of <paramref name="ancestor"/> that contains <paramref name="dir"/>, or -1 when they are equal.</summary>
    public int ChildTowards(int ancestor, int dir)
    {
        var child = -1;
        while (dir != ancestor)
        {
            child = dir;
            dir = _index.Dirs[dir].Parent;
        }

        return child;
    }

    private static (int[] Start, int[] Items) BuildBuckets(int bucketCount, int itemCount, Func<int, int> bucketOf)
    {
        var start = new int[bucketCount + 1];
        var total = 0;
        for (var i = 0; i < itemCount; i++)
        {
            if (bucketOf(i) is >= 0 and var bucket)
            {
                start[bucket + 1]++;
                total++;
            }
        }

        for (var i = 1; i <= bucketCount; i++)
        {
            start[i] += start[i - 1];
        }

        var items = new int[total];
        var next = start.ToArray();
        for (var i = 0; i < itemCount; i++)
        {
            if (bucketOf(i) is >= 0 and var bucket)
            {
                items[next[bucket]++] = i;
            }
        }

        return (start, items);
    }
}

// SPDX-License-Identifier: GPL-3.0-or-later

using DonO.DupScan.Hashing;
using DonO.DupScan.Indexing;

namespace DonO.DupScan.Analysis;

public sealed record ComparedSide(string Path, int Files, long Bytes, List<string> OnlyHere);

public sealed record Comparison(ComparedSide A, ComparedSide B, List<ScanError> Errors);

/// <summary>
/// Compares two folders by the content of every file, small ones included. This is the check to run before removing a copy.
/// A file counts as present on the other side when the same bytes exist anywhere in it, whatever the name.
/// </summary>
internal static class FolderComparer
{
    public static Comparison Compare(
        string a, string b, HashCache cache, DiskAccess access, ProgressLog progress, CancellationToken cancellationToken)
    {
        var index = new IndexBuilder(new ZoneClassifier([]), [], access, progress).Build([a, b], cancellationToken);
        if (index.Roots.Count != 2)
        {
            throw new ArgumentException("Hai thư mục trùng nhau hoặc nằm trong nhau.");
        }

        var finder = new DuplicateFinder(index, cache, access, progress);
        var duplicates = finder.Find(minHashSize: 1, verify: true, cancellationToken);
        var tree = new FolderTree(index);
        var rootA = FindRoot(index, a);
        var rootB = FindRoot(index, b);
        return new Comparison(
            Measure(index, tree, duplicates, rootA, rootB),
            Measure(index, tree, duplicates, rootB, rootA),
            [.. index.Errors, .. finder.Errors]);
    }

    private static int FindRoot(FileIndex index, string path)
    {
        var full = Path.TrimEndingDirectorySeparator(Path.GetFullPath(path));
        return index.Dirs.FindIndex(d => d.Parent < 0 && d.Name.Equals(full, StringComparison.OrdinalIgnoreCase));
    }

    private static ComparedSide Measure(FileIndex index, FolderTree tree, Duplicates duplicates, int root, int other)
    {
        var elsewhere = tree.FilesBelow(other).Select(f => duplicates.ClassOf[f]).Where(c => c >= 0).ToHashSet();
        var onlyHere = new List<string>();
        foreach (var file in tree.FilesBelow(root))
        {
            // Cloud files and links were not read, so they count as existing only here.
            var empty = index.Files[file] is { Size: 0, Traits: FileTraits.None };
            if (!empty && !elsewhere.Contains(duplicates.ClassOf[file]))
            {
                onlyHere.Add(index.GetFilePath(file));
            }
        }

        onlyHere.Sort(StringComparer.OrdinalIgnoreCase);
        return new ComparedSide(index.GetDirPath(root), tree.TotalFiles[root], tree.TotalBytes[root], onlyHere);
    }
}

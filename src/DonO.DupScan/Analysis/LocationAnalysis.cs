// SPDX-License-Identifier: GPL-3.0-or-later
using DonO.DupScan.Indexing;
using DonO.DupScan.Reporting;

namespace DonO.DupScan.Analysis;

internal record Location(int Id, string Path, long Bytes, long Unique, long Shared, long Internal, long Needed, int Missing);
internal record Distribution(int[] Members, long Bytes, int Contents);
internal record LocationSummary(Location[] Locations, long[][] Common, int[][] Counts, Distribution[] Sets,
    long Unique, long Within, long Across, long Outside, int Unverified, int Skipped, int SetCount);
internal record LocationGroup(string Name, LocationSummary Summary);
internal record LocationItem(int Id, string Path, long Bytes, bool File, bool HasChildren);

/// <summary>Immutable after indexing. The WebView can request only IDs, never arbitrary paths.</summary>
internal sealed class LocationAnalysis(FileIndex index, FolderTree tree, Duplicates duplicates, FileOrigin[] origins)
{
    private readonly HashSet<int> _ignored = index.Hits.Where(h => h.File >= 0).Select(h => h.File).ToHashSet();
    private readonly int[] _roots = Enumerable.Range(0, index.Dirs.Count).Where(i => index.Dirs[i].Parent < 0).ToArray();

    internal IEnumerable<LocationItem> Browse(int parent, string? query)
    {
        if (parent < -1 || parent >= index.Dirs.Count) throw new ArgumentException("Thư mục không hợp lệ.");
        var search = !string.IsNullOrWhiteSpace(query);
        var ids = search ? Enumerable.Range(0, index.Dirs.Count) : parent < 0 ? _roots : tree.ChildrenOf(parent).ToArray();
        return ids.Where(i => !search || index.Dirs[i].Name.Contains(query!, StringComparison.OrdinalIgnoreCase))
            .Select(i => new LocationItem(i, index.GetDirPath(i), tree.TotalBytes[i], index.FileRoots.Contains(i), tree.ChildrenOf(i).Length > 0));
    }

    public List<LocationGroup> Defaults(List<FolderPair> pairs)
    {
        var result = new List<LocationGroup>();
        if (_roots.Length is > 0 and <= 64) result.Add(new("Nguồn đã quét", Compare(_roots)));
        if (index.Volumes.Count is > 1 and <= 64 && _roots.Length != index.Volumes.Count)
            result.Add(new("Theo ổ", Compare(Enumerable.Range(0, index.Volumes.Count).ToArray(), true)));

        // A star around a common folder avoids connecting unrelated folders transitively.
        var edges = pairs.Where(p => !p.IsMostlyUnread)
            .SelectMany(p => new[] { (Id: p.A.Dir, Other: p.B.Dir, p.SharedBytes), (Id: p.B.Dir, Other: p.A.Dir, p.SharedBytes) })
            .GroupBy(e => e.Id).OrderByDescending(g => g.Sum(e => e.SharedBytes));
        var seen = new HashSet<int>();
        long budget = Math.Max(index.Files.Count * 3L, 100_000);
        foreach (var edge in edges)
        {
            if (seen.Contains(edge.Key) || result.Count >= 12 || budget <= 0) continue;
            var ids = new List<int> { edge.Key };
            foreach (var e in edge.OrderByDescending(e => e.SharedBytes))
            {
                if (ids.Count >= 12) break;
                if (!ids.Any(i => Overlap(i, e.Other))) ids.Add(e.Other);
            }
            if (ids.Count < 2) continue;
            seen.UnionWith(ids);
            budget -= ids.Sum(i => (long)tree.TotalFiles[i]);
            result.Add(new(index.Dirs[edge.Key].Name, Compare(ids.ToArray())));
        }
        return result;
    }

    private bool Overlap(int i, int j) => index.IsSameOrBelow(i, j) || index.IsSameOrBelow(j, i);

    public object Contents(int[] ids, int[] members, int offset)
    {
        Validate(ids, false);
        if (members.Length == 0 || members.Any(i => i < 0 || i >= ids.Length))
            throw new ArgumentException("Chọn một tổ hợp trong bảng phân bố.");
        var wanted = members.Aggregate(0UL, (bits, i) => bits | (1UL << i));
        var masks = new Dictionary<int, ulong>();
        var candidates = new List<(int File, int Key)>();
        var physical = new HashSet<(int, long)>();
        for (int i = 0; i < ids.Length; i++)
        foreach (var f in tree.FilesBelow(ids[i]))
        {
            var file = index.Files[f];
            if (!Eligible(f) || !physical.Add((index.Dirs[file.Dir].Volume, file.FileId))) continue;
            var key = ContentKey(f);
            if (key >= 0) masks[key] = masks.GetValueOrDefault(key) | (1UL << i);
            if ((wanted & (1UL << i)) != 0 && (key >= 0 || wanted == (1UL << i))) candidates.Add((f, key));
        }
        return candidates.Where(t => t.Key < 0 || masks[t.Key] == wanted).Skip(offset).Take(101)
            .Select(t => new { Path = index.GetFilePath(t.File), index.Files[t.File].Size }).ToArray();
    }

    private bool Eligible(int f) => !_ignored.Contains(f) && index.Files[f].Traits == FileTraits.None &&
        origins[f] == FileOrigin.User && !ReportBuilder.IsManaged(index, index.Files[f].Dir);

    private int ContentKey(int f)
    {
        int c = duplicates.ClassOf[f];
        return c >= 0 && duplicates.Classes[c].Confidence != Confidence.NameAndSize ? c : ~f;
    }

    public object Plan(int[] ids, int target, int offset)
    {
        Validate(ids, false);
        if (!ids.Contains(target) || index.FileRoots.Contains(target))
            throw new ArgumentException("Đích phải là thư mục trong nhóm.");
        var seen = new HashSet<int>();
        var visited = new HashSet<(int, long)>();
        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var proposed = new List<object>();
        int count = 0, collisions = 0;
        foreach (var dir in ids.OrderByDescending(id => id == target))
        foreach (var f in tree.FilesBelow(dir))
        {
            var file = index.Files[f];
            var relative = index.FileRoots.Contains(dir) ? file.Name : Path.GetRelativePath(index.GetDirPath(dir), index.GetFilePath(f));
            if (dir == target) names.Add(relative);
            if (!Eligible(f) || !visited.Add((index.Dirs[file.Dir].Volume, file.FileId)) || !seen.Add(ContentKey(f))) continue;
            if (dir == target) continue;
            bool collision = !names.Add(relative);
            if (collision) collisions++;
            if (count >= offset && proposed.Count < 100)
                proposed.Add(new { Source = index.GetFilePath(f), Relative = relative, file.Size, Collision = collision });
            count++;
        }
        return new { Count = count, Collisions = collisions, Items = proposed };
    }

    private void Validate(int[] ids, bool volumes)
    {
        var n = ids.Length;
        if (n is < 1 or > 64 || ids.Any(id => id < 0 || id >= (volumes ? index.Volumes.Count : index.Dirs.Count)))
            throw new ArgumentException("Chọn từ 1 đến 64 vị trí hợp lệ.");
        for (int i = 0; i < n; i++)
            for (int j = 0; j < i; j++)
                if (volumes ? ids[i] == ids[j] : Overlap(ids[i], ids[j]))
                    throw new ArgumentException("Không chọn đồng thời thư mục cha và con hoặc cùng một vị trí.");

    }

    public LocationSummary Compare(int[] ids, bool volumes = false)
    {
        Validate(ids, volumes);
        int n = ids.Length;
        var total = new long[n];
        var distinct = new long[n];
        var shared = new long[n];
        var contents = new int[n];
        var matrix = ids.Select(_ => new long[n]).ToArray();
        var counts = ids.Select(_ => new int[n]).ToArray();
        var sets = new Dictionary<ulong, (long Bytes, int Count)>();
        var groups = new Dictionary<int, (ulong Mask, int Copies)>();
        var physical = new HashSet<(int, long)>();
        long union = 0, outside = 0;
        int unionCount = 0, skipped = 0, uncertain = 0;

        void Add(ulong mask, long size)
        {
            union += size;
            unionCount++;
            var set = sets.GetValueOrDefault(mask);
            sets[mask] = (set.Bytes + size, set.Count + 1);
            for (ulong bits = mask; bits != 0; bits &= bits - 1)
            {
                int i = System.Numerics.BitOperations.TrailingZeroCount(bits);
                distinct[i] += size;
                contents[i]++;
                if ((mask & (mask - 1)) != 0) shared[i] += size;
                for (ulong others = bits & (bits - 1); others != 0; others &= others - 1)
                {
                    int j = System.Numerics.BitOperations.TrailingZeroCount(others);
                    matrix[i][j] += size;
                    matrix[j][i] += size;
                    counts[i][j]++;
                    counts[j][i]++;
                }
            }
        }

        for (int i = 0; i < n; i++)
        {
            var dirs = volumes ? _roots.Where(d => index.Dirs[d].Volume == ids[i]) : [ids[i]];
            foreach (var dir in dirs)
            foreach (int f in tree.FilesBelow(dir))
            {
                var file = index.Files[f];
                if (!Eligible(f) || !physical.Add((index.Dirs[file.Dir].Volume, file.FileId)))
                {
                    skipped++;
                    continue;
                }
                total[i] += file.Size;
                int c = duplicates.ClassOf[f];
                ulong bit = 1UL << i;
                if (c < 0 || duplicates.Classes[c].Confidence == Confidence.NameAndSize)
                {
                    if (c >= 0) uncertain++;
                    Add(bit, file.Size);
                    continue;
                }
                if (duplicates.Classes[c].Confidence != Confidence.Verified) uncertain++;
                var g = groups.GetValueOrDefault(c);
                if ((g.Mask & bit) != 0) counts[i][i]++;
                groups[c] = (g.Mask | bit, g.Copies + 1);
            }
        }
        foreach (var (c, group) in groups)
        {
            var content = duplicates.Classes[c];
            if (content.Members.Length > group.Copies) outside += content.Size;
            Add(group.Mask, content.Size);
        }
        var locations = ids.Select((id, i) => new Location(volumes ? -id - 1 : id,
            volumes ? index.Volumes[id].Root : index.GetDirPath(id), total[i], distinct[i], shared[i],
            matrix[i][i] = total[i] - distinct[i], union - distinct[i], unionCount - contents[i])).ToArray();
        var distribution = sets.OrderByDescending(s => s.Value.Bytes).Take(100).Select(s => new Distribution(
            Enumerable.Range(0, n).Where(i => (s.Key & (1UL << i)) != 0).ToArray(), s.Value.Bytes, s.Value.Count)).ToArray();
        return new(locations, matrix, counts, distribution, union, total.Sum() - distinct.Sum(),
            distinct.Sum() - union, outside, uncertain, skipped, sets.Count);
    }
}

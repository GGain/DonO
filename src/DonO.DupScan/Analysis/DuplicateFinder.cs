// SPDX-License-Identifier: GPL-3.0-or-later

using DonO.DupScan.Hashing;
using DonO.DupScan.Indexing;

namespace DonO.DupScan.Analysis;

internal enum Confidence : byte
{
    /// <summary>Same name and size; content not read. Only used to compare folders.</summary>
    NameAndSize,

    /// <summary>Same size, and the first, middle and last blocks are equal.</summary>
    Sampled,

    /// <summary>Every byte was compared through a full hash.</summary>
    Verified,
}

/// <param name="Members">One file per physical copy. Extra hard links to the same data are in <see cref="Duplicates.ClassOf"/> only.</param>
internal sealed record DuplicateClass(long Size, Confidence Confidence, int[] Members)
{
    /// <summary>Upper bound of what keeping a single copy would free.</summary>
    public long WastedBytes => Size * (Members.Length - 1);
}

/// <param name="ClassOf">Class of every file in the index, or -1 when the file has no duplicate.</param>
internal sealed record Duplicates(IReadOnlyList<DuplicateClass> Classes, int[] ClassOf);

/// <summary>
/// Groups files by content in stages: size (free), then a sample, then every byte.
/// The last stage is optional, except for samples too plain to tell files apart.
/// </summary>
internal sealed class DuplicateFinder(FileIndex index, HashCache cache, DiskAccess access, ProgressLog progress)
{
    private readonly HashScheduler _scheduler = new(index, cache, access, progress);

    public IReadOnlyList<ScanError> Errors => _scheduler.Errors;

    public HashScheduler Scheduler => _scheduler;

    /// <param name="minHashSize">Smaller files are matched by name and size only: reading millions of them takes hours and frees little.</param>
    public Duplicates Find(long minHashSize, bool verify, CancellationToken cancellationToken)
    {
        var sizeGroups = GroupBySize();
        var toSample = sizeGroups.Where(g => g.Size >= minHashSize).SelectMany(g => g.Members).ToList();
        _scheduler.Run(toSample, HashKind.Sample, cancellationToken);

        var alike = sizeGroups
            .Where(g => g.Size >= minHashSize && g.Size > FileHasher.SampleCoversWholeFile)
            .SelectMany(g => SplitByHash(g.Members, HashKind.Sample))
            .ToList();

        // Equal samples are equally plain, so one file speaks for its group.
        _scheduler.Run(
            alike.Where(members => !HasDetail(members, out _)).Select(members => members.FirstOrDefault(_scheduler.MayRead, members[0])).ToList(),
            HashKind.Detail, cancellationToken);
        _scheduler.Run(alike.Where(members => verify || IsPlain(members)).SelectMany(m => m).ToList(), HashKind.Full, cancellationToken);

        var classes = new List<DuplicateClass>();
        foreach (var group in sizeGroups)
        {
            classes.AddRange(group.Size >= minHashSize ? ClassifyByContent(group) : ClassifyByName(group));
        }

        var ignored = index.Hits.Where(h => h.File >= 0).Select(h => h.File).ToHashSet();
        if (ignored.Count > 0)
        {
            foreach (var c in classes.Where(c => c.Confidence != Confidence.NameAndSize))
                foreach (var f in c.Members.Where(ignored.Contains)) index.IgnoredMatches.Add(f);
            classes = classes.Select(c => c with { Members = c.Members.Where(m => !ignored.Contains(m)).ToArray() })
                .Where(c => c.Members.Length > 1).ToList();
        }
        var map = MapFilesToClasses(classes);
        foreach (var f in ignored) map[f] = -1;
        return new Duplicates(classes, map);
    }

    private IEnumerable<DuplicateClass> ClassifyByContent(SizeGroup group)
    {
        foreach (var members in SplitByHash(group.Members, HashKind.Sample))
        {
            if (group.Size <= FileHasher.SampleCoversWholeFile)
            {
                yield return new DuplicateClass(group.Size, Confidence.Verified, members);
            }
            else if (IsPlain(members) || members.All(m => cache.TryGet(_scheduler.KeyOf(m, HashKind.Full), out _)))
            {
                foreach (var verified in SplitByHash(members, HashKind.Full))
                {
                    yield return new DuplicateClass(group.Size, Confidence.Verified, verified);
                }
            }
            else
            {
                yield return new DuplicateClass(group.Size, Confidence.Sampled, members);
            }
        }
    }

    /// <summary>A sample that could not be checked counts as plain, unless its drives were left out on purpose.</summary>
    private bool IsPlain(int[] members) =>
        HasDetail(members, out var detail) ? detail < FileHasher.MinDetail : members.Any(_scheduler.MayRead);

    private bool HasDetail(int[] members, out UInt128 detail)
    {
        foreach (var member in members)
        {
            if (cache.TryGet(_scheduler.KeyOf(member, HashKind.Detail), out detail))
            {
                return true;
            }
        }

        detail = 0;
        return false;
    }

    private IEnumerable<DuplicateClass> ClassifyByName(SizeGroup group) =>
        group.Members
            .GroupBy(m => index.Files[m].Name, StringComparer.OrdinalIgnoreCase)
            .Where(g => g.Skip(1).Any())
            .Select(g => new DuplicateClass(group.Size, Confidence.NameAndSize, g.ToArray()));

    /// <summary>Files without a hash (unreadable) are dropped: an unreadable file is never called a duplicate.</summary>
    private IEnumerable<int[]> SplitByHash(int[] members, HashKind kind)
    {
        var byHash = new Dictionary<UInt128, List<int>>();
        foreach (var member in members)
        {
            if (cache.TryGet(_scheduler.KeyOf(member, kind), out var hash))
            {
                (System.Runtime.InteropServices.CollectionsMarshal.GetValueRefOrAddDefault(byHash, hash, out _) ??= []).Add(member);
            }
        }

        return byHash.Values.Where(v => v.Count > 1).Select(v => v.ToArray());
    }

    private readonly record struct SizeGroup(long Size, int[] Members);

    /// <summary>Groups of two or more physical files of equal size. Hard links to the same data count once.</summary>
    private List<SizeGroup> GroupBySize()
    {
        var eligible = new List<int>();
        for (var i = 0; i < index.Files.Count; i++)
        {
            if (index.Files[i] is { Size: > 0, Traits: FileTraits.None } file
                && (index.Dirs[file.Dir].Zone & Zone.RecycleBin) == 0)
            {
                eligible.Add(i);
            }
        }

        eligible.Sort((a, b) =>
        {
            var bySize = index.Files[a].Size.CompareTo(index.Files[b].Size);
            return bySize != 0 ? bySize : ComparePhysicalIdentity(a, b);
        });

        var groups = new List<SizeGroup>();
        var members = new List<int>();
        for (var i = 0; i < eligible.Count; i++)
        {
            var file = eligible[i];
            if (members.Count > 0 && index.Files[members[0]].Size != index.Files[file].Size)
            {
                Close();
            }

            if (members.Count == 0 || ComparePhysicalIdentity(members[^1], file) != 0)
            {
                members.Add(file);
            }
        }

        Close();
        return groups;

        void Close()
        {
            if (members.Count > 1)
            {
                groups.Add(new SizeGroup(index.Files[members[0]].Size, members.ToArray()));
            }

            members.Clear();
        }
    }

    private int ComparePhysicalIdentity(int a, int b)
    {
        var byVolume = VolumeOf(a).CompareTo(VolumeOf(b));
        return byVolume != 0 ? byVolume : index.Files[a].FileId.CompareTo(index.Files[b].FileId);
    }

    private int VolumeOf(int file) => index.Dirs[index.Files[file].Dir].Volume;

    private int[] MapFilesToClasses(List<DuplicateClass> classes)
    {
        var classOf = new int[index.Files.Count];
        Array.Fill(classOf, -1);
        var byIdentity = new Dictionary<(int Volume, long FileId), int>();
        for (var c = 0; c < classes.Count; c++)
        {
            foreach (var member in classes[c].Members)
            {
                classOf[member] = c;
                byIdentity[(VolumeOf(member), index.Files[member].FileId)] = c;
            }
        }

        // Extra hard links have the same content as the link that represents them.
        for (var i = 0; i < classOf.Length; i++)
        {
            if (classOf[i] < 0 && index.Files[i] is { Size: > 0, Traits: FileTraits.None } file
                && (index.Dirs[file.Dir].Zone & Zone.RecycleBin) == 0
                && byIdentity.TryGetValue((VolumeOf(i), file.FileId), out var c))
            {
                classOf[i] = c;
            }
        }

        return classOf;
    }
}

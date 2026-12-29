// SPDX-License-Identifier: GPL-3.0-or-later

using System.Runtime.InteropServices;
using DonO.DupScan.Indexing;

namespace DonO.DupScan.Analysis;

internal enum FolderRelation : byte
{
    /// <summary>Every file of each side exists on the other side.</summary>
    Identical,

    /// <summary>Every file of A exists in B; B holds more.</summary>
    AInsideB,

    /// <summary>Every file of B exists in A; A holds more.</summary>
    BInsideA,

    /// <summary>Both sides hold files that the other side lacks.</summary>
    Partial,
}

/// <param name="Files">Files on this side.</param>
/// <param name="FilesElsewhere">How many of them also exist on the other side.</param>
/// <param name="NewestWriteUtc">FILETIME of the most recently changed file.</param>
/// <param name="GeneratedFiles">Files that a build makes again. They never make the two sides different.</param>
internal readonly record struct FolderSide(
    int Dir, long Bytes, int Files, long BytesElsewhere, int FilesElsewhere, long NewestWriteUtc, int GeneratedFiles, long GeneratedBytes)
{
    public int FilesOnlyHere => Files - FilesElsewhere - GeneratedFiles;
    public long BytesOnlyHere => Bytes - BytesElsewhere - GeneratedBytes;
}

/// <summary>How the matches of a folder pair were established. Matches checked in full are not listed.</summary>
/// <param name="NamedFiles">Same name and size only: the content was never read.</param>
/// <param name="SampledFiles">Three blocks of the content were compared.</param>
internal readonly record struct MatchEvidence(int NamedFiles, long NamedBytes, int SampledFiles);

internal sealed record FolderPair(FolderSide A, FolderSide B, FolderRelation Relation, MatchEvidence Evidence)
{
    /// <summary>Larger shares of unread content say nothing: cameras write files of equal name and size into every folder.</summary>
    private const double MaxNamedShare = 0.05;

    public long SharedBytes { get; init; }

    public bool IsMostlyUnread => Evidence.NamedBytes > MaxNamedShare * SharedBytes;
}

/// <summary>
/// Finds folders that hold the same content, even when the folder itself was renamed or only partly copied.
/// Each pair of duplicate files votes for the highest pair of folders that still has the same relative path below it.
/// Files that a build makes do not vote: otherwise bin\Debug and bin\Release of every project would be reported as copies.
/// </summary>
internal sealed class FolderAnalyzer(FileIndex index, FolderTree tree, Duplicates duplicates, FileOrigin[] origins)
{
    /// <summary>A file copied to dozens of places (licenses, textures) says nothing about which folders are copies.</summary>
    private const int MaxCopiesToVote = 12;
    private const int MaxNamedCopiesToVote = 4;

    /// <summary>Below this share of the smaller folder, the subfolders are reported instead of the folder.</summary>
    private const double MinOverlap = 0.5;
    private const int MaxPairs = 3000;

    public List<FolderPair> Analyze(long minSharedBytes)
    {
        var candidates = new List<(int A, int B, long Shared)>();
        foreach (var ((a, b), votes) in CollectVotes())
        {
            DrillDown(a, b, votes, minSharedBytes, candidates);
        }

        var accepted = new List<FolderPair>();
        foreach (var (a, b, _) in candidates.OrderByDescending(c => c.Shared).Take(MaxPairs))
        {
            if (!accepted.Any(p => Covers(p, a, b)))
            {
                var pair = Measure(a, b);
                if (pair.SharedBytes >= minSharedBytes)
                {
                    accepted.Add(pair);
                }
            }
        }

        return accepted.OrderByDescending(p => p.SharedBytes).ToList();
    }

    /// <summary>Exact comparison of two folders by content, wherever the files are inside them.</summary>
    public FolderPair Measure(int a, int b)
    {
        // When one folder contains the other, compare the inner one with the rest of the outer one.
        var exceptInA = index.IsSameOrBelow(b, a) ? b : -1;
        var exceptInB = index.IsSameOrBelow(a, b) ? a : -1;
        var classesInA = ClassesBelow(a, exceptInA);
        var classesInB = ClassesBelow(b, exceptInB);
        var (sideA, evidenceA) = MeasureSide(a, exceptInA, classesInB);
        var (sideB, evidenceB) = MeasureSide(b, exceptInB, classesInA);
        var relation = (sideA.FilesOnlyHere, sideB.FilesOnlyHere) switch
        {
            (0, 0) => FolderRelation.Identical,
            (0, _) => FolderRelation.AInsideB,
            (_, 0) => FolderRelation.BInsideA,
            _ => FolderRelation.Partial,
        };
        classesInA.IntersectWith(classesInB);
        var evidence = evidenceA.NamedBytes > evidenceB.NamedBytes ? evidenceA : evidenceB;
        var named = classesInA.Where(c => duplicates.Classes[c].Confidence == Confidence.NameAndSize).Sum(c => duplicates.Classes[c].Size);
        return new FolderPair(sideA, sideB, relation, evidence with { NamedBytes = named })
        {
            SharedBytes = classesInA.Sum(c => duplicates.Classes[c].Size),
        };
    }

    private Dictionary<(int A, int B), List<(int A, int B)>> CollectVotes()
    {
        var votes = new Dictionary<(int, int), List<(int, int)>>();
        foreach (var duplicate in duplicates.Classes)
        {
            var members = Array.FindAll(duplicate.Members, m => origins[m] == FileOrigin.User);
            if (members.Length > (duplicate.Confidence == Confidence.NameAndSize ? MaxNamedCopiesToVote : MaxCopiesToVote))
            {
                continue;
            }

            for (var i = 0; i < members.Length; i++)
            {
                for (var j = i + 1; j < members.Length; j++)
                {
                    var (fileA, fileB) = (members[i], members[j]);
                    if (index.Files[fileA].Dir == index.Files[fileB].Dir)
                    {
                        continue;
                    }

                    var (a, b) = FindMirrorRoots(fileA, fileB);
                    if (a > b)
                    {
                        (a, b, fileA, fileB) = (b, a, fileB, fileA);
                    }

                    (CollectionsMarshal.GetValueRefOrAddDefault(votes, (a, b), out _) ??= []).Add((fileA, fileB));
                }
            }
        }

        return votes;
    }

    private (int A, int B) FindMirrorRoots(int fileA, int fileB)
    {
        var (a, b) = (index.Files[fileA].Dir, index.Files[fileB].Dir);
        if (!SameName(index.Files[fileA].Name, index.Files[fileB].Name))
        {
            return (a, b);
        }

        while (SameName(index.Dirs[a].Name, index.Dirs[b].Name))
        {
            var (parentA, parentB) = (index.Dirs[a].Parent, index.Dirs[b].Parent);
            if (parentA < 0 || parentB < 0 || index.IsSameOrBelow(parentA, parentB) || index.IsSameOrBelow(parentB, parentA))
            {
                break;
            }

            (a, b) = (parentA, parentB);
        }

        return (a, b);
    }

    /// <summary>Reports the pair when it overlaps enough, otherwise splits the votes by subfolder and tries again.</summary>
    private void DrillDown(
        int a, int b, List<(int A, int B)> votes, long minSharedBytes, List<(int A, int B, long Shared)> result)
    {
        var shared = SharedBytes(votes);
        if (shared < minSharedBytes)
        {
            return;
        }

        // Build files stay in these totals on purpose (docs/dupscan/BUILD-FOLDERS.md §7).
        if (shared >= MinOverlap * Math.Min(tree.TotalBytes[a], tree.TotalBytes[b]))
        {
            result.Add((a, b, shared));
            return;
        }

        foreach (var group in votes.GroupBy(v =>
                     (A: tree.ChildTowards(a, index.Files[v.A].Dir), B: tree.ChildTowards(b, index.Files[v.B].Dir))))
        {
            var part = group.ToList();
            if (group.Key is { A: >= 0, B: >= 0 })
            {
                DrillDown(group.Key.A, group.Key.B, part, minSharedBytes, result);
            }
            else if (SharedBytes(part) is var direct && direct >= minSharedBytes)
            {
                result.Add((a, b, direct));
            }
        }
    }

    private long SharedBytes(List<(int A, int B)> votes) =>
        votes.Select(v => duplicates.ClassOf[v.A]).Distinct().Sum(c => duplicates.Classes[c].Size);

    private bool Covers(FolderPair pair, int a, int b) =>
        (index.IsSameOrBelow(a, pair.A.Dir) && index.IsSameOrBelow(b, pair.B.Dir))
        || (index.IsSameOrBelow(a, pair.B.Dir) && index.IsSameOrBelow(b, pair.A.Dir));

    /// <summary>A copy in a build output is not a backup: the next clean of the project deletes it.</summary>
    private HashSet<int> ClassesBelow(int dir, int except)
    {
        var result = new HashSet<int>();
        foreach (var file in tree.FilesBelow(dir, except))
        {
            if (duplicates.ClassOf[file] is >= 0 and var c && origins[file] == FileOrigin.User)
            {
                result.Add(c);
            }
        }

        return result;
    }

    private (FolderSide Side, MatchEvidence Evidence) MeasureSide(int dir, int except, HashSet<int> otherClasses)
    {
        long bytes = 0, elsewhereBytes = 0, newest = 0, namedBytes = 0, generatedBytes = 0;
        int files = 0, elsewhereFiles = 0, namedFiles = 0, sampledFiles = 0, generatedFiles = 0;
        foreach (var id in tree.FilesBelow(dir, except))
        {
            var file = index.Files[id];
            files++;
            bytes += file.Size;
            newest = Math.Max(newest, file.LastWriteTimeUtc);
            if (origins[id] != FileOrigin.User)
            {
                generatedFiles++;
                generatedBytes += file.Size;
                continue;
            }

            var c = duplicates.ClassOf[id];

            // Empty files carry no content, so they never make a folder "different".
            if (file.Size == 0 || (c >= 0 && otherClasses.Contains(c)))
            {
                elsewhereFiles++;
                elsewhereBytes += file.Size;
                switch (c >= 0 ? duplicates.Classes[c].Confidence : Confidence.Verified)
                {
                    case Confidence.NameAndSize:
                        namedFiles++;
                        namedBytes += file.Size;
                        break;
                    case Confidence.Sampled:
                        sampledFiles++;
                        break;
                }
            }
        }

        return (
            new FolderSide(dir, bytes, files, elsewhereBytes, elsewhereFiles, newest, generatedFiles, generatedBytes),
            new MatchEvidence(namedFiles, namedBytes, sampledFiles));
    }

    private static bool SameName(string a, string b) => a.Equals(b, StringComparison.OrdinalIgnoreCase);
}

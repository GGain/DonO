// SPDX-License-Identifier: GPL-3.0-or-later

namespace DonO.Core.Disks;

/// <summary>
/// The disks the user named: by drive letter (any disk holding that letter) or by Windows disk number.
/// <see cref="None"/> names nothing; as the disks to check, that means every disk.
/// </summary>
/// <param name="Letters">Upper-case drive letters, each once.</param>
/// <param name="Numbers">Disk numbers, each once: \\.\PhysicalDriveN, the "Số" column of <c>dono-cli disks</c>.</param>
public sealed record DiskSelection(IReadOnlyList<char> Letters, IReadOnlyList<int> Numbers)
{
    public static DiskSelection None { get; } = new([], []);

    public bool IsEmpty => Letters.Count == 0 && Numbers.Count == 0;

    /// <summary>Reads "J", "j:", "J:\" as drive letters and "3" as a disk number.</summary>
    /// <param name="invalid">The first item that is neither, or null.</param>
    public static bool TryParse(IEnumerable<string> items, out DiskSelection selection, out string? invalid)
    {
        var letters = new List<char>();
        var numbers = new List<int>();
        foreach (var raw in items)
        {
            var item = raw.Trim();
            if (item.Length > 0 && item.All(char.IsAsciiDigit) && int.TryParse(item, out var number) && number < 1000)
            {
                numbers.Add(number);
            }
            else if (item.Length is >= 1 and <= 3 && char.IsAsciiLetter(item[0])
                && (item.Length == 1 || item[1] == ':') && (item.Length < 3 || item[2] is '\\' or '/'))
            {
                letters.Add(char.ToUpperInvariant(item[0]));
            }
            else
            {
                (selection, invalid) = (None, raw);
                return false;
            }
        }

        (selection, invalid) = (new DiskSelection([.. letters.Distinct().Order()], [.. numbers.Distinct().Order()]), null);
        return true;
    }

    /// <summary>The drive letters, upper-case, of the folders given: what <c>dupes</c> reads.</summary>
    public static DiskSelection OfPaths(IEnumerable<string> paths) =>
        new([.. paths.Select(p => char.ToUpperInvariant(Path.GetFullPath(p)[0])).Where(char.IsAsciiLetter).Distinct().Order()], []);

    /// <summary>The disk holds one of <see cref="Letters"/> or has one of <see cref="Numbers"/>. Always true when nothing is named.</summary>
    public bool Includes(int number, IEnumerable<string> volumeLetters) =>
        IsEmpty || Numbers.Contains(number) || volumeLetters.Any(v => v is [var letter, ..] && Letters.Contains(char.ToUpperInvariant(letter)));

    public bool Includes(DiskReading disk) => Includes(disk.Number, disk.Volumes.Select(v => v.Letter));

    /// <summary>What was named but is on none of <paramref name="disks"/>: a letter not in use, a disk that is not there.</summary>
    public DiskSelection Missing(IReadOnlyCollection<DiskReading> disks)
    {
        var letters = disks.SelectMany(d => d.Volumes).Select(v => v.Letter).Where(l => l.Length > 0).Select(l => char.ToUpperInvariant(l[0])).ToHashSet();
        var numbers = disks.Select(d => d.Number).ToHashSet();
        return new([.. Letters.Where(l => !letters.Contains(l))], [.. Numbers.Where(n => !numbers.Contains(n))]);
    }
}

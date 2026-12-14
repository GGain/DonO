// SPDX-License-Identifier: GPL-3.0-or-later

using DonO.Core.Disks;
using DonO.Native;

namespace DonO.Core.Tests.Disks;

/// <summary>The disks the user names for <c>dono-cli disks</c>: by drive letter or by disk number; none named means every disk.</summary>
public class DiskSelectionTests
{
    [Fact]
    public void LettersAndNumbers_AreRead_InAnyCommonSpelling()
    {
        Assert.True(DiskSelection.TryParse(["j", "F:", @"e:\", "E", "3", " 12 ", "3"], out var selection, out var invalid));

        Assert.Null(invalid);
        Assert.Equal(['E', 'F', 'J'], selection.Letters);
        Assert.Equal([3, 12], selection.Numbers);
        Assert.False(selection.IsEmpty);
    }

    [Theory]
    [InlineData("JF")]
    [InlineData("J:F")]
    [InlineData(@"J:\Anh")]
    [InlineData("-1")]
    [InlineData("1000")]
    [InlineData("")]
    [InlineData("Ổ")]
    public void AnythingElse_IsRefused_AndNamed(string item)
    {
        Assert.False(DiskSelection.TryParse(["J", item], out var selection, out var invalid));

        Assert.Equal(item, invalid);
        Assert.True(selection.IsEmpty);
    }

    [Fact]
    public void NothingNamed_IncludesEveryDisk()
    {
        Assert.True(DiskSelection.TryParse([], out var selection, out _));

        Assert.True(selection.IsEmpty);
        Assert.True(selection.Includes(Disk(5)));
    }

    [Fact]
    public void Disk_IsIncluded_ByAnyOfItsLetters_OrItsNumber()
    {
        var selection = new DiskSelection(['F'], [2]);

        Assert.True(selection.Includes(Disk(0, "J:", "F:")));
        Assert.True(selection.Includes(Disk(2)));
        Assert.False(selection.Includes(Disk(1, "J:")));
        Assert.False(selection.Includes(Disk(3)));
    }

    [Fact]
    public void Missing_IsWhatNoDiskHas()
    {
        var missing = new DiskSelection(['F', 'K'], [2, 9]).Missing([Disk(0, "J:", "F:"), Disk(2)]);

        Assert.Equal(['K'], missing.Letters);
        Assert.Equal([9], missing.Numbers);
        Assert.True(new DiskSelection(['F'], []).Missing([Disk(0, "F:")]).IsEmpty);
    }

    [Fact]
    public void OfPaths_TakesTheDriveLetters()
    {
        var selection = DiskSelection.OfPaths([@"d:\Anh", @"E:\", @"D:\Nhac"]);

        Assert.Equal(['D', 'E'], selection.Letters);
        Assert.Empty(selection.Numbers);
    }

    private static DiskReading Disk(int number, params string[] letters) =>
        new(number, "Model", $"SERIAL{number}", "FW", StorageBus.Sata, DiskKind.HardDisk, false, 1_000_000_000_000,
            [.. letters.Select(l => new VolumeReading(l, "", "NTFS", 1, 1))],
            null, SmartSource.None, SmartMissingReason.NotRead, null, null, null);
}

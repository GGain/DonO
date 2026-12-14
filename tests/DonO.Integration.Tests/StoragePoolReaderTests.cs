// SPDX-License-Identifier: GPL-3.0-or-later

using DonO.Native;

namespace DonO.Integration.Tests;

/// <summary>
/// The Storage Management API as the real machine answers it, without elevation. Every machine has a primordial pool
/// holding its disks, so reading it goes through the same calls as a pool made by the user.
/// </summary>
public class StoragePoolReaderTests
{
    [Fact]
    public void ThePrimordialPool_IsReadLikeAPoolOfTheUser()
    {
        var pools = StoragePoolReader.Read(primordial: true);

        Assert.NotNull(pools);
        var pool = Assert.Single(pools);
        Assert.NotEmpty(pool.Disks);
        Assert.All(pool.Disks, disk =>
        {
            Assert.True(int.TryParse(disk.DeviceId, out _), $"DeviceId \"{disk.DeviceId}\" is not a disk number");
            Assert.True(disk.SizeBytes > 0);
            Assert.Contains(disk.Health, new[] { 0, 1, 2, 5 });
        });
    }

    [Fact]
    public void ThePoolsOfTheUser_AreRead_EvenWhenThereIsNone()
    {
        var pools = StoragePoolReader.ReadAll();

        Assert.NotNull(pools);
        Assert.All(pools!, pool => Assert.All(pool.Spaces, space => Assert.NotEmpty(space.Resiliency)));
    }
}

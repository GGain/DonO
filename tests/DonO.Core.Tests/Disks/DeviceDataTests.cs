// SPDX-License-Identifier: GPL-3.0-or-later

using DonO.Core.Disks;
using DonO.Native;

namespace DonO.Core.Tests.Disks;

public class DeviceDataTests
{
    [Fact]
    public void Smart_OfARealSeagate_GivesItsCounters()
    {
        var table = SmartTable.Parse(DeviceFixtures.SeagateSmart, []);

        Assert.NotNull(table);
        var counters = table.ToCounters(SmartCatalog.Default.Resolve("ST2000DM008-2UB102", DiskKind.HardDisk));
        Assert.Equal(50, counters.PowerCycles);
        Assert.Equal(8796, counters.PowerOnHours); // the upper raw bytes hold milliseconds
        Assert.Equal(38, counters.TemperatureC);   // the upper raw bytes hold minimum and maximum
        Assert.Equal(20, counters.PowerOffRetracts);
        Assert.Equal(0, counters.Reallocated);
        Assert.Equal(0, counters.Pending);
        Assert.Equal(0, counters.CrcErrors);
        Assert.Equal((byte)200, table.Find(SmartId.CrcErrors)?.Current);
    }

    [Fact]
    public void Smart_EmptyBlock_IsNoTable() =>
        // What a SAS card answers without elevation: the call succeeds but the table is empty.
        Assert.Null(SmartTable.Parse(new byte[512], []));

    [Fact]
    public void Smart_AtOrBelowTheVendorThreshold_IsFailing()
    {
        var data = new byte[512];
        data[2] = SmartId.Reallocated;
        data[5] = 30;  // current
        data[6] = 30;  // worst
        data[7] = 200; // raw
        var thresholds = new byte[512];
        thresholds[2] = SmartId.Reallocated;
        thresholds[3] = 36;

        var failing = SmartTable.Parse(data, thresholds)!.Find(SmartId.Reallocated)!.Value;
        var unknown = SmartTable.Parse(data, [])!.Find(SmartId.Reallocated)!.Value;

        Assert.True(failing.IsFailing);
        Assert.Equal(200, failing.Raw);
        Assert.False(unknown.IsFailing);
    }

    [Fact]
    public void NvmeHealth_OfARealAdata_GivesItsCounters()
    {
        var health = NvmeHealth.Parse(DeviceFixtures.AdataHealthLog);

        Assert.NotNull(health);
        Assert.Equal(0, health.CriticalWarning);
        Assert.Equal(40, health.TemperatureC);
        Assert.Equal(100, health.AvailableSpare);
        Assert.Equal(32, health.SpareThreshold);
        Assert.Equal(9, health.PercentageUsed);
        Assert.Equal(2887, health.PowerCycles);
        Assert.Equal(10927, health.PowerOnHours);
        Assert.Equal(105, health.UnsafeShutdowns);
        Assert.Equal(292, health.MediaErrors);
        Assert.Equal(1759, health.ErrorLogEntries);
    }

    [Fact]
    public void NvmeHealth_ShortBlock_IsNull() => Assert.Null(NvmeHealth.Parse(new byte[100]));

    [Fact]
    public void AtaStatistics_OfARealSsd_GiveResetsAndHours()
    {
        var counters = AtaGeneralStatistics.Parse(DeviceFixtures.TeamStatistics);

        Assert.Equal(1192, counters?.PowerCycles);
        Assert.Equal(41227, counters?.PowerOnHours);
    }

    [Fact]
    public void AtaStatistics_NotMarkedValid_AreIgnored() => Assert.Null(AtaGeneralStatistics.Parse(new byte[512]));

    [Fact]
    public void SataHardDisk_IsReadFromItsSmart()
    {
        var reading = DiskInventory.FromNative(
            Native(StorageBus.Sata, seekPenalty: true, smart: DeviceFixtures.SeagateSmart, statistics: DeviceFixtures.SeagateStatistics),
            [new VolumeReading("D:", "Data", "NTFS", 2_000_000_000_000, 1_000_000_000_000)]);

        Assert.Equal(DiskKind.HardDisk, reading.Kind);
        Assert.NotNull(reading.Smart);
        Assert.Equal(50, reading.Counters?.PowerCycles);
        Assert.Equal("D:", Assert.Single(reading.Volumes).Letter);
        Assert.False(reading.IsDetachable);
    }

    [Fact]
    public void DiskBehindASasCard_HasNoCountersWithoutElevation()
    {
        var reading = DiskInventory.FromNative(Native(StorageBus.Sas, seekPenalty: true, missing: SmartMissingReason.NeedsElevation), []);

        Assert.Null(reading.Smart);
        Assert.Null(reading.Counters);
        Assert.Equal(SmartMissingReason.NeedsElevation, reading.SmartMissing);
    }

    [Fact]
    public void NvmeDisk_IsReadFromItsHealthLog()
    {
        var reading = DiskInventory.FromNative(Native(StorageBus.Nvme, seekPenalty: false, nvme: DeviceFixtures.AdataHealthLog), []);

        Assert.Equal(DiskKind.Nvme, reading.Kind);
        Assert.Equal(2887, reading.Counters?.PowerCycles);
        Assert.Equal(105, reading.Counters?.PowerOffRetracts);
        Assert.Equal(292, reading.Counters?.MediaErrors);
    }

    [Fact]
    public void MissingSmartCounters_ComeFromTheDeviceStatistics()
    {
        var smart = new byte[512];
        smart[2] = SmartId.CrcErrors;
        smart[5] = 200;

        var reading = DiskInventory.FromNative(
            Native(StorageBus.Sata, seekPenalty: false, smart: smart, statistics: DeviceFixtures.TeamStatistics), []);

        Assert.Equal(DiskKind.Ssd, reading.Kind);
        Assert.Equal(1192, reading.Counters?.PowerCycles);
        Assert.Equal(41227, reading.Counters?.PowerOnHours);
        Assert.Equal(0, reading.Counters?.CrcErrors);
    }

    [Theory]
    [InlineData(StorageBus.Usb)]
    [InlineData(StorageBus.FileBackedVirtual)]
    public void PluggableDisks_AreDetachable(StorageBus bus) =>
        Assert.True(DiskInventory.FromNative(Native(bus, seekPenalty: false), []).IsDetachable);

    [Theory]
    [InlineData(@"\Device\Harddisk0\DR8", 0)]
    [InlineData(@"\Device\Harddisk12\DR3", 12)]
    [InlineData(@"\Device\HarddiskVolume5", null)]
    [InlineData("0x32e916e8", null)]
    public void DiskNumber_IsTakenFromTheDevicePath(string value, int? expected) =>
        Assert.Equal(expected, DiskEventLog.DiskNumberIn([value]));

    [Theory]
    [InlineData(@"J:\Works\Private\DonO\index.bin", "J:")]
    [InlineData("k:", "K:")]
    [InlineData(@"\Device\HarddiskVolume23\Works\index.bin", @"\Device\HarddiskVolume23")]
    [InlineData("J:abc", null)]
    [InlineData("", null)]
    public void Volume_IsTakenFromALetterOrAVolumeDevice(string value, string? expected) =>
        Assert.Equal(expected, DiskEventLog.VolumeIn([value]));

    private static PhysicalDiskData Native(
        StorageBus bus,
        bool seekPenalty,
        byte[]? smart = null,
        byte[]? statistics = null,
        byte[]? nvme = null,
        SmartMissingReason missing = SmartMissingReason.None) =>
        new(4, "Model", "SERIAL", "FW", bus, false, 1_000_000_000_000, seekPenalty,
            smart, null, smart is null ? SmartSource.None : SmartSource.Windows, missing, smart is null ? null : false, statistics, nvme);
}

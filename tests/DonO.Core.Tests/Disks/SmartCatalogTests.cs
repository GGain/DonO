// SPDX-License-Identifier: GPL-3.0-or-later

using DonO.Core.Disks;

namespace DonO.Core.Tests.Disks;

/// <summary>The dataset of attribute meanings (docs/disks/SMART-ATTRIBUTES.md), and the counters read through it.</summary>
public class SmartCatalogTests
{
    private static readonly SmartCatalog Catalog = SmartCatalog.Default;

    [Fact]
    public void EmbeddedDataset_LoadsAndEveryEntrySaysHowSureItIs()
    {
        Assert.NotEmpty(Catalog.Common);
        Assert.NotEmpty(Catalog.Families);
        var entries = Catalog.Common.Values.Concat(Catalog.KindAttributes.Values.SelectMany(a => a)).Concat(Catalog.Families.SelectMany(f => f.Attributes));
        foreach (var entry in entries)
        {
            Assert.NotEqual(SmartInfoStatus.Unknown, entry.Status);
            Assert.False(string.IsNullOrWhiteSpace(entry.Name), $"{entry.Id:X2} has no name");
            Assert.Contains(entry.Format, SmartCatalog.Formats);
            Assert.All(entry.Sources, s => Assert.True(Catalog.Sources.ContainsKey(s), s));
        }
    }

    [Fact]
    public void Dataset_WithAnEntryOfNoSource_IsRefused()
    {
        const string json = """
            { "sources": {}, "generic": { "attributes": { "C0": { "name": "x", "format": "count", "status": "common" } } } }
            """;

        Assert.Throws<InvalidDataException>(() => SmartCatalog.Parse(json));
    }

    [Fact]
    public void Dataset_WithAnUnknownLayout_IsRefused()
    {
        const string json = """
            { "sources": { "s": { "title": "t", "kind": "reference" } },
              "generic": { "attributes": { "C0": { "name": "x", "format": "bcd", "status": "common", "sources": ["s"] } } } }
            """;

        Assert.Throws<InvalidDataException>(() => SmartCatalog.Parse(json));
    }

    [Theory]
    [InlineData("HGST HUS728T8TALE6L4", "hgst-ultrastar")]
    [InlineData("WUH721818ALE6L4", "hgst-ultrastar")]
    [InlineData("WDC  WUH721414ALE6L4", "hgst-ultrastar")]
    [InlineData("TOSHIBA DT01ACA1", "toshiba-dt01")] // cut to 16 characters behind a SAS card
    [InlineData("ST2000DM008-2UB102", "seagate-barracuda")]
    [InlineData("ST1000LM035-1RK1", "seagate-mobile")]
    [InlineData("ST9500325AS", "seagate-hdd")]
    [InlineData("WDC WD40EFRX-68N32N0", "wd-hdd")]
    public void HardDiskModels_FindTheirFamily(string model, string family) =>
        Assert.Equal(family, Catalog.Resolve(model, DiskKind.HardDisk).Family?.Id);

    [Theory]
    [InlineData("CT500MX500SSD1", "crucial-micron")]
    [InlineData("Samsung SSD 860 EVO 500GB", "samsung-ssd")]
    [InlineData("KINGSTON SA400S37240G", "phison")]
    [InlineData("KINGSTON SV300S37A120G", "kingston-sandforce")]
    [InlineData("KINGSTON SKC600512G", "silicon-motion")]
    [InlineData("TEAM T253LE120G", "team-t253le")]
    [InlineData("TS256GSSD230S", "silicon-motion")]
    public void SsdModels_FindTheirFamily(string model, string family) =>
        Assert.Equal(family, Catalog.Resolve(model, DiskKind.Ssd).Family?.Id);

    [Fact]
    public void FamilyOfAnotherKind_DoesNotMatch()
    {
        // A Samsung NVMe shares the name, not the ATA attributes.
        Assert.Null(Catalog.Resolve("Samsung SSD 970 EVO Plus 250GB", DiskKind.Nvme).Family);
        Assert.Null(Catalog.Resolve("ST2000DM008-2UB102", DiskKind.Ssd).Family);
    }

    [Fact]
    public void AttributeMissingFromTheDataset_IsUnknown()
    {
        var info = Catalog.Resolve("Model", DiskKind.HardDisk).Describe(0x99);

        Assert.Equal(SmartInfoStatus.Unknown, info.Status);
        Assert.Equal("vendor", info.Format);
    }

    [Fact]
    public void Ultrastar_C0IsNotPowerLoss()
    {
        var profile = Catalog.Resolve("HGST HUS728T8TALE6L4", DiskKind.HardDisk);
        var table = Table((SmartId.PowerCycles, 58), (SmartId.PowerOffRetracts, 71_739), (SmartId.LoadCycles, 71_739));

        Assert.Null(table.ToCounters(profile).PowerOffRetracts);
        Assert.False(profile.Has(SmartRole.PowerLoss));
        Assert.Equal(SmartInfoStatus.Observed, profile.Describe(SmartId.PowerOffRetracts).Status);
    }

    [Fact]
    public void Seagate_C0IsPowerLoss_AndReadErrorsArePacked()
    {
        var profile = Catalog.Resolve("ST1000LM035-1RK1", DiskKind.HardDisk);
        var table = Table((SmartId.PowerCycles, 6_166), (SmartId.PowerOffRetracts, 1_922), (SmartId.LoadCycles, 163_661));

        Assert.Equal(1_922, table.ToCounters(profile).PowerOffRetracts);
        Assert.Equal("errorsAndOps", profile.Describe(0x01).Format);
        Assert.Equal("hours", profile.Describe(0xF0).Format);
        Assert.Equal("Giờ đầu đọc làm việc", profile.Describe(0xF0).Name);
    }

    [Fact]
    public void UnknownHardDisk_WhoseC0EqualsC1_IsSetAside()
    {
        var profile = Catalog.Resolve("SOMEVENDOR X1000", DiskKind.HardDisk);
        var table = Table((SmartId.PowerCycles, 900), (SmartId.PowerOffRetracts, 500), (SmartId.LoadCycles, 500));

        var loss = profile.PowerLoss(table);

        Assert.Null(loss.Counter);
        Assert.Equal(PowerLossSetAside.SameAsLoadCycles, loss.Reason);
        Assert.Null(table.ToCounters(profile).PowerOffRetracts);
    }

    [Fact]
    public void PowerLossAbovePowerCycles_IsSetAside()
    {
        var profile = Catalog.Resolve("SOMEVENDOR X1000", DiskKind.HardDisk);
        var table = Table((SmartId.PowerCycles, 50), (SmartId.PowerOffRetracts, 70));

        Assert.Equal(PowerLossSetAside.MoreThanPowerCycles, profile.PowerLoss(table).Reason);
    }

    [Fact]
    public void Ssd_WhoseC1CountsUnfinishedWrites_KeepsC0()
    {
        // On Phison C1 is not head loads, and may equal C0.
        var profile = Catalog.Resolve("KINGSTON SA400S37240G", DiskKind.Ssd);
        var table = Table((SmartId.PowerCycles, 300), (SmartId.PowerOffRetracts, 5), (SmartId.LoadCycles, 5));

        Assert.Equal(5, table.ToCounters(profile).PowerOffRetracts);
    }

    [Fact]
    public void Crucial_ReadsPowerLossFromAE()
    {
        var profile = Catalog.Resolve("CT500MX500SSD1", DiskKind.Ssd);
        var table = Table((SmartId.PowerCycles, 300), (0xAE, 12));

        Assert.Equal(12, table.ToCounters(profile).PowerOffRetracts);
        Assert.Equal("percentUsed", profile.Describe(0xCA).Format);
    }

    [Fact]
    public void Samsung_ReadsPowerLossFromEB_WhenThereIsNoAE()
    {
        var profile = Catalog.Resolve("Samsung SSD 860 EVO 500GB", DiskKind.Ssd);

        Assert.Equal(7, Table((SmartId.PowerCycles, 300), (0xEB, 7)).ToCounters(profile).PowerOffRetracts);
    }

    [Fact]
    public void TeamT253le_ReadsCrcErrorsFromDA()
    {
        var profile = Catalog.Resolve("TEAM T253LE120G", DiskKind.Ssd);
        var counters = Table((SmartId.PowerCycles, 1_193), (SmartId.PowerOffRetracts, 62), (0xDA, 3)).ToCounters(profile);

        Assert.Equal(3, counters.CrcErrors);
        Assert.Equal(62, counters.PowerOffRetracts);
        Assert.Equal(SmartInfoStatus.Unverified, profile.Family?.Status);
    }

    [Fact]
    public void CounterSources_NameTheAttributeEachCounterIsReadFrom()
    {
        var seagate = Catalog.Resolve("ST1000LM035-1RK1", DiskKind.HardDisk);
        var table = Table((SmartId.PowerCycles, 6_166), (SmartId.PowerOffRetracts, 1_922), (SmartId.LoadCycles, 163_665),
            (0x05, 0), (0xC7, 127), (0xC2, 32), (0x01, 233_669_797));

        Assert.Equal(new Dictionary<byte, SmartRole>
        {
            [SmartId.PowerCycles] = SmartRole.PowerCycles, [SmartId.PowerOffRetracts] = SmartRole.PowerLoss,
            [0x05] = SmartRole.Reallocated, [0xC7] = SmartRole.CrcErrors, [0xC2] = SmartRole.Temperature,
        }, table.CounterSources(seagate));

        // Where C0 only repeats C1, and on the TEAM, whose CRC errors are in DA.
        var ultrastar = Catalog.Resolve("HGST HUS728T8TALE6L4", DiskKind.HardDisk);
        Assert.DoesNotContain(SmartId.PowerOffRetracts, Table((SmartId.PowerCycles, 58), (SmartId.PowerOffRetracts, 71_739), (SmartId.LoadCycles, 71_739)).CounterSources(ultrastar).Keys);
        var team = Catalog.Resolve("TEAM T253LE120G", DiskKind.Ssd);
        Assert.Equal(SmartRole.CrcErrors, Table((SmartId.PowerCycles, 1_193), (0xDA, 3)).CounterSources(team)[0xDA]);
    }

    [Fact]
    public void DiskCountingMinutes_GivesHours()
    {
        var profile = Catalog.Resolve("TOSHIBA MK3261GSYN", DiskKind.HardDisk);

        Assert.Equal(100, Table((SmartId.PowerOnHours, 6_000)).ToCounters(profile).PowerOnHours);
    }

    [Fact]
    public void DiskOfUnknownKind_TakesTheKindOfItsFamily()
    {
        var profile = Catalog.Resolve("CT500MX500SSD1", DiskKind.Unknown);

        Assert.Equal(DiskKind.Ssd, profile.Kind);
        Assert.Equal("crucial-micron", profile.Family?.Id);
    }

    private static SmartTable Table(params (byte Id, long Raw)[] attributes)
    {
        var data = new byte[512];
        for (var i = 0; i < attributes.Length; i++)
        {
            var at = 2 + i * 12;
            data[at] = attributes[i].Id;
            data[at + 3] = 100;
            data[at + 4] = 100;
            BitConverter.GetBytes(attributes[i].Raw).AsSpan(0, 6).CopyTo(data.AsSpan(at + 5));
        }

        return SmartTable.Parse(data, []) ?? throw new InvalidOperationException("empty table");
    }
}

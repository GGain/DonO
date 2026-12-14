// SPDX-License-Identifier: GPL-3.0-or-later

using DonO.Core.Disks;

namespace DonO.Core.Tests.Disks;

public sealed class DiskHistoryTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "dono-disks-" + Guid.NewGuid().ToString("N"));

    public DiskHistoryTests() => Directory.CreateDirectory(_root);

    public void Dispose() => Directory.Delete(_root, recursive: true);

    [Fact]
    public void OwnHistory_RoundTrips_AndSurvivesACutLine()
    {
        var store = new DiskHistoryStore(Path.Combine(_root, "disks", "history.jsonl"));
        var time = new DateTimeOffset(2026, 12, 11, 17, 35, 0, TimeSpan.FromHours(7));
        store.Append([new DiskSnapshot(time, "WK20CDDW", DiskSnapshot.DonOSource, new DiskCounters { PowerCycles = 50, TemperatureC = 38 })]);
        File.AppendAllText(store.Path, "{\"time\":\"2026-12-11T18:00:00+07:00\",\"serial\":\"WK2");

        var loaded = Assert.Single(store.Load());

        Assert.Equal(time, loaded.Time);
        Assert.Equal("WK20CDDW", loaded.Serial);
        Assert.Equal(50, loaded.Counters.PowerCycles);
        Assert.Equal(38, loaded.Counters.TemperatureC);
        Assert.Null(loaded.Counters.Reallocated);
    }

    [Fact]
    public void FileName_WithoutAFolder_IsInTheCurrentFolder()
    {
        // "dono-cli disks --history history.jsonl" failed with "The value cannot be an empty string": no folder to create.
        var store = new DiskHistoryStore("history.jsonl");

        Assert.Equal(Path.Combine(Environment.CurrentDirectory, "history.jsonl"), store.Path);
        Assert.False(string.IsNullOrEmpty(Path.GetDirectoryName(store.Path)));
    }

    [Fact]
    public void Reading_IsKept_OnlyWhenItSaysSomethingNew()
    {
        var start = new DateTimeOffset(2026, 12, 11, 8, 0, 0, TimeSpan.Zero);
        var counters = new DiskCounters { PowerCycles = 50, Reallocated = 0, TemperatureC = 36 };
        List<DiskSnapshot> history = [new(start, "A", DiskSnapshot.DonOSource, counters)];

        DiskSnapshot At(TimeSpan later, DiskCounters c, string serial = "A") => new(start + later, serial, DiskSnapshot.DonOSource, c);

        Assert.Empty(DiskHistoryStore.Worth(history, [At(TimeSpan.FromHours(1), counters with { TemperatureC = 41 })]));
        Assert.Single(DiskHistoryStore.Worth(history, [At(TimeSpan.FromHours(1), counters with { PowerCycles = 51 })]));
        Assert.Single(DiskHistoryStore.Worth(history, [At(TimeSpan.FromHours(13), counters)]));
        Assert.Single(DiskHistoryStore.Worth(history, [At(TimeSpan.FromHours(1), counters, "B")]));
    }

    [Fact]
    public void CrystalDiskInfo_History_CarriesUnchangedCountersForward()
    {
        var disk = Directory.CreateDirectory(Path.Combine(_root, "ST1000DM010-2EP102W9ALVXSC")).FullName;
        File.WriteAllLines(Path.Combine(disk, "PowerOnCount.csv"),
            ["2026/12/08 20:25:35,704", "2026/12/10 20:39:19,721", "2026/12/10 23:37:48,723", "2026/12/11 14:34:18,724"]);
        File.WriteAllLines(Path.Combine(disk, "ReallocatedSectorsCount.csv"), ["2026/12/07 18:13:10,0"]);
        File.WriteAllLines(Path.Combine(disk, "PowerOnHours.csv"), ["2026/12/10 23:40:00,38279", "not a line"]);

        var snapshots = CrystalDiskInfoHistory.LoadDisk(disk, "W9ALVXSC");

        Assert.Equal(6, snapshots.Count);
        Assert.All(snapshots, s => Assert.Equal(DiskSnapshot.CrystalDiskInfoSource, s.Source));
        Assert.Null(snapshots[0].Counters.PowerCycles);
        Assert.Equal(0, snapshots[0].Counters.Reallocated);
        var afterHours = snapshots.Single(s => s.Time.Hour == 23 && s.Time.Minute == 40);
        Assert.Equal(723, afterHours.Counters.PowerCycles);
        Assert.Equal(38279, afterHours.Counters.PowerOnHours);
        Assert.Equal(724, snapshots[^1].Counters.PowerCycles);
        Assert.Equal(0, snapshots[^1].Counters.Reallocated);
    }

    [Fact]
    public void CrystalDiskInfo_Folders_AreMatchedByTheSerialAtTheEnd()
    {
        foreach (var name in new[] { "ST1000DM010-2EP102W9ALVXSC", "ST1000DM010-2EP102W9A7SVNW", "Kingmax SSD 120GBBA1B07011E6C00729484" })
        {
            var folder = Directory.CreateDirectory(Path.Combine(_root, name)).FullName;
            File.WriteAllLines(Path.Combine(folder, "PowerOnCount.csv"), ["2026/12/11 14:34:18,1"]);
        }

        var snapshots = CrystalDiskInfoHistory.Load([_root, Path.Combine(_root, "missing")], ["W9ALVXSC", ""]);

        Assert.Equal("W9ALVXSC", Assert.Single(snapshots).Serial);
    }

    [Fact]
    public void HistoryHeldOpen_GivesItsReason_InsteadOfStoppingTheCheck()
    {
        var store = new DiskHistoryStore(Path.Combine(_root, "history.jsonl"));
        var time = new DateTimeOffset(2026, 12, 13, 9, 0, 0, TimeSpan.FromHours(7));
        store.Append([new DiskSnapshot(time, "A", DiskSnapshot.DonOSource, new DiskCounters { PowerCycles = 1 })]);
        var before = File.ReadAllBytes(store.Path);

        using (new FileStream(store.Path, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
        {
            Assert.Empty(store.TryLoad(out var readProblem));
            Assert.Equal(FileProblemKind.InUse, readProblem?.Kind);
            var writeProblem = store.TryAppend([new DiskSnapshot(time.AddDays(1), "A", DiskSnapshot.DonOSource, new DiskCounters { PowerCycles = 2 })]);
            Assert.Equal(FileProblemKind.InUse, writeProblem?.Kind);
        }

        Assert.Equal(before, File.ReadAllBytes(store.Path));
        Assert.Single(store.TryLoad(out var none));
        Assert.Null(none);
    }

    [Fact]
    public void HistoryThatCannotBeWritten_IsNotReplacedByAnotherFile()
    {
        // A folder where the file should be: Windows refuses to open it as a file.
        var folder = Directory.CreateDirectory(Path.Combine(_root, "history.jsonl")).FullName;
        var store = new DiskHistoryStore(folder);

        Assert.Empty(store.TryLoad(out var readProblem));
        Assert.Null(readProblem);
        var problem = store.TryAppend([new DiskSnapshot(DateTimeOffset.Now, "A", DiskSnapshot.DonOSource, new DiskCounters { PowerCycles = 1 })]);

        Assert.Equal(FileProblemKind.NoAccess, problem?.Kind);
        Assert.Empty(Directory.GetFiles(_root, "*", SearchOption.AllDirectories));
    }

    [Fact]
    public void CrystalDiskInfo_FileHeldOpen_IsLeftOut()
    {
        var disk = Directory.CreateDirectory(Path.Combine(_root, "ST1000DM010-2EP102W9ALVXSC")).FullName;
        File.WriteAllLines(Path.Combine(disk, "PowerOnCount.csv"), ["2026/12/11 14:34:18,724"]);
        File.WriteAllLines(Path.Combine(disk, "Temperature.csv"), ["2026/12/11 14:34:18,33"]);

        using var held = new FileStream(Path.Combine(disk, "Temperature.csv"), FileMode.Open, FileAccess.ReadWrite, FileShare.None);
        var snapshot = Assert.Single(CrystalDiskInfoHistory.LoadDisk(disk, "W9ALVXSC"));

        Assert.Equal(724, snapshot.Counters.PowerCycles);
        Assert.Null(snapshot.Counters.TemperatureC);
    }
}

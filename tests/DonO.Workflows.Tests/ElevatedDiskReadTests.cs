// SPDX-License-Identifier: GPL-3.0-or-later

using System.Diagnostics;
using DonO.Core.Disks;
using DonO.Native;

namespace DonO.Workflows.Tests;

/// <summary>
/// The elevated helper reads SMART and hands the raw answers back through a pipe (DESIGN §B9). Both ends run here in one
/// process, with a made-up disk: no UAC prompt, no device query.
/// </summary>
public sealed class ElevatedDiskReadTests
{
    private static readonly PhysicalDiskData Disk = new(
        2, "TOSHIBA DT01ACA100", "X1", "FW", StorageBus.Sas, false, 1_000_204_886_016, true,
        [.. Enumerable.Range(0, 512).Select(i => (byte)i)], null, SmartSource.PassThrough, SmartMissingReason.None, false, null, null);

    [Fact]
    public void Arguments_CarryTheChosenDisks() =>
        Assert.Equal(
            [ElevatedDiskRead.WorkerFlag, ElevatedDiskRead.ReadDisks, "--pipe", "DonO-test", "H:", "J:", "3"],
            ElevatedDiskRead.Arguments("DonO-test", new DiskSelection(['H', 'J'], [3])));

    [Theory]
    [InlineData("read-disks", "--pipe")]
    [InlineData("delete", "--pipe", "DonO-x")]
    [InlineData("read-disks", "--pipe", "SomeoneElse")]
    [InlineData("read-disks", "--pipe", "DonO-x", "JF")]
    public void Helper_RefusesArgumentsItDoesNotKnow(params string[] args) =>
        Assert.Equal(2, ElevatedDiskRead.Worker(args, _ => throw new InvalidOperationException("must not read")));

    [Fact]
    public async Task Answer_CrossesThePipe_Unchanged()
    {
        var pipe = "DonO-" + Guid.NewGuid().ToString("N");
        using var server = ElevatedDiskRead.CreateServer(pipe);
        DiskSelection? asked = null;
        var arguments = ElevatedDiskRead.Arguments(pipe, new DiskSelection(['H'], [3]));
        var helper = Task.Run(() => ElevatedDiskRead.Worker([.. arguments.Skip(1)], s =>
        {
            asked = s;
            return [Disk];
        }));

        var read = await ElevatedDiskRead.ReceiveAsync(server, Environment.ProcessId, Task.Delay(Timeout.Infinite, TestContext.Current.CancellationToken), TestContext.Current.CancellationToken);

        Assert.Equal(0, await helper);
        Assert.Null(read.Problem);
        Assert.False(read.Declined);
        var disk = Assert.Single(read.Devices!);
        Assert.Equal(Disk with { SmartData = null }, disk with { SmartData = null });
        Assert.Equal(Disk.SmartData, disk.SmartData);
        Assert.Equal(['H'], asked!.Letters);
        Assert.Equal([3], asked.Numbers);
    }

    [Fact]
    public async Task AnotherProgram_OnThePipe_IsNotListenedTo()
    {
        var pipe = "DonO-" + Guid.NewGuid().ToString("N");
        using var server = ElevatedDiskRead.CreateServer(pipe);
        var helper = Task.Run(() => ElevatedDiskRead.Worker([ElevatedDiskRead.ReadDisks, "--pipe", pipe], _ => [Disk]));

        // This process connects, but the helper that was started has another id.
        var read = await ElevatedDiskRead.ReceiveAsync(server, Environment.ProcessId + 1, Task.Delay(Timeout.Infinite, TestContext.Current.CancellationToken), TestContext.Current.CancellationToken);

        Assert.Null(read.Devices);
        Assert.Contains("chương trình khác", read.Problem, StringComparison.Ordinal);
        server.Disconnect();
        await helper;
    }

    [Fact]
    public async Task Helper_ThatEndsWithoutAnswering_IsNotWaitedFor()
    {
        using var server = ElevatedDiskRead.CreateServer("DonO-" + Guid.NewGuid().ToString("N"));
        var clock = Stopwatch.StartNew();

        var read = await ElevatedDiskRead.ReceiveAsync(server, 1, Task.CompletedTask, TestContext.Current.CancellationToken);

        Assert.Null(read.Devices);
        Assert.Contains("dừng trước khi trả lời", read.Problem, StringComparison.Ordinal);
        Assert.True(clock.Elapsed < TimeSpan.FromSeconds(10));
    }
}

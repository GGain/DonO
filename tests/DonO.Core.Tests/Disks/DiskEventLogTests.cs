// SPDX-License-Identifier: GPL-3.0-or-later

using System.Globalization;
using DonO.Core.Disks;

namespace DonO.Core.Tests.Disks;

/// <summary>Telling restarts from boots after a shutdown (docs/disks/DISK-HEALTH.md §5.3), on the System log of 12 December 2026.</summary>
public class DiskEventLogTests
{
    private const int Shutdown = 4;
    private const int Reboot = DiskEventLog.RebootAction;
    private const int PowerOff = 6;

    [Fact]
    public void Boot_AfterARebootTransition_IsARestart()
    {
        // Restart from the Start menu at 00:23, then shut down at 00:25 until 09:17.
        var power = new[]
        {
            Event("2026-12-12 00:23:44", PowerEventKind.Shutdown), Event("2026-12-12 00:24:19", PowerEventKind.Boot),
            Event("2026-12-12 00:25:08", PowerEventKind.Shutdown), Event("2026-12-12 09:17:16", PowerEventKind.Boot),
        };
        var transitions = new[] { Transition("2026-12-12 00:23:34", Reboot), Transition("2026-12-12 00:25:06", Shutdown) };

        Assert.Equal(
            [PowerEventKind.Shutdown, PowerEventKind.Restart, PowerEventKind.Shutdown, PowerEventKind.Boot],
            DiskEventLog.MarkRestarts(power, transitions).Select(p => p.Kind));
    }

    [Fact]
    public void Boot_AfterAPowerOff_StaysABoot()
    {
        var power = new[] { Event("2026-12-11 00:33:40", PowerEventKind.Shutdown), Event("2026-12-11 08:52:17", PowerEventKind.Boot) };

        Assert.Equal(PowerEventKind.Boot, DiskEventLog.MarkRestarts(power, [Transition("2026-12-11 00:33:33", PowerOff)])[1].Kind);
    }

    [Fact]
    public void Restart_ThatEndedWithoutAShutdown_StaysABoot()
    {
        // The restart hung and the machine was switched off: Windows says so a little after the next boot.
        var power = new[] { Event("2026-12-10 19:10:10", PowerEventKind.Boot), Event("2026-12-10 19:10:40", PowerEventKind.UnexpectedShutdown) };

        Assert.Equal(PowerEventKind.Boot, DiskEventLog.MarkRestarts(power, [Transition("2026-12-10 19:09:26", Reboot)])[0].Kind);
    }

    [Fact]
    public void Reboot_CountsOnlyForTheNextStart()
    {
        // A restart, a sleep and a wake, then a boot with no transition logged before it: not a restart.
        var power = new[]
        {
            Event("2026-12-10 02:32:01", PowerEventKind.Boot), Event("2026-12-10 03:00:00", PowerEventKind.Sleep),
            Event("2026-12-10 09:00:00", PowerEventKind.Resume), Event("2026-12-10 19:05:14", PowerEventKind.Boot),
        };

        var marked = DiskEventLog.MarkRestarts(power, [Transition("2026-12-10 02:31:38", Reboot)]);

        Assert.Equal([PowerEventKind.Restart, PowerEventKind.Sleep, PowerEventKind.Resume, PowerEventKind.Boot], marked.Select(p => p.Kind));
    }

    [Fact]
    public void LastTransition_BeforeTheBoot_Decides()
    {
        // A restart was asked for, then replaced by a shut down: the machine was switched off.
        var power = new[] { Event("2026-12-05 09:41:42", PowerEventKind.Boot) };
        var transitions = new[] { Transition("2026-12-05 00:44:00", Reboot), Transition("2026-12-05 00:45:43", PowerOff) };

        Assert.Equal(PowerEventKind.Boot, DiskEventLog.MarkRestarts(power, transitions)[0].Kind);
    }

    private static PowerEvent Event(string time, PowerEventKind kind) => new(T(time), kind);

    private static DiskEventLog.ShutdownTransition Transition(string time, int action) => new(T(time), action);

    private static DateTimeOffset T(string time) =>
        DateTimeOffset.ParseExact(time + " +07:00", "yyyy-MM-dd HH:mm:ss zzz", CultureInfo.InvariantCulture);
}

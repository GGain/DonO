// SPDX-License-Identifier: GPL-3.0-or-later

using System.Buffers.Binary;

namespace DonO.Core.Disks;

/// <summary>The NVMe SMART / Health Information log page (log identifier 02h).</summary>
/// <param name="CriticalWarning">Bit field: spare below threshold, temperature, reliability degraded, read-only, backup device failed.</param>
public sealed record NvmeHealth(
    byte CriticalWarning,
    int TemperatureC,
    int AvailableSpare,
    int SpareThreshold,
    int PercentageUsed,
    long PowerCycles,
    long PowerOnHours,
    long UnsafeShutdowns,
    long MediaErrors,
    long ErrorLogEntries)
{
    private const int KelvinOffset = 273;

    /// <returns>Null when the block is too short to be a health log.</returns>
    public static NvmeHealth? Parse(ReadOnlySpan<byte> log)
    {
        if (log.Length < 192)
        {
            return null;
        }

        return new NvmeHealth(
            log[0],
            BinaryPrimitives.ReadUInt16LittleEndian(log[1..]) - KelvinOffset,
            log[3],
            log[4],
            log[5],
            Counter(log, 112),
            Counter(log, 128),
            Counter(log, 144),
            Counter(log, 160),
            Counter(log, 176));
    }

    /// <summary>128-bit counters; the low 64 bits are more than enough.</summary>
    private static long Counter(ReadOnlySpan<byte> log, int offset) =>
        (long)Math.Min(BinaryPrimitives.ReadUInt64LittleEndian(log[offset..]), long.MaxValue);

    public DiskCounters ToCounters() => new()
    {
        PowerCycles = PowerCycles,
        PowerOnHours = PowerOnHours,
        PowerOffRetracts = UnsafeShutdowns,
        MediaErrors = MediaErrors,
        PercentageUsed = PercentageUsed,
        TemperatureC = TemperatureC is > -40 and < 150 ? TemperatureC : null,
    };
}

/// <summary>Page 1 (General Statistics) of the ATA Device Statistics log (log address 04h).</summary>
public static class AtaGeneralStatistics
{
    /// <summary>Each statistic is a quadword: bit 63 = supported, bit 62 = valid, low 48 bits = value.</summary>
    public static DiskCounters? Parse(ReadOnlySpan<byte> page)
    {
        if (page.Length < 24)
        {
            return null;
        }

        var counters = new DiskCounters { PowerCycles = Statistic(page, 8), PowerOnHours = Statistic(page, 16) };
        return counters.PowerCycles is null && counters.PowerOnHours is null ? null : counters;
    }

    private static long? Statistic(ReadOnlySpan<byte> page, int offset)
    {
        const ulong SupportedAndValid = 0xC000_0000_0000_0000;
        var quad = BinaryPrimitives.ReadUInt64LittleEndian(page[offset..]);
        return (quad & SupportedAndValid) == SupportedAndValid ? (long)(quad & 0xFFFF_FFFF_FFFF) : null;
    }
}

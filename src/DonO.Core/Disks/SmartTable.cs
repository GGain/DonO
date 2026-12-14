// SPDX-License-Identifier: GPL-3.0-or-later

using System.Buffers.Binary;

namespace DonO.Core.Disks;

/// <summary>One SMART attribute. <see cref="Current"/> and <see cref="Worst"/> are normalized by the vendor (higher is better).</summary>
/// <param name="Threshold">Vendor failure threshold, 0 when unknown.</param>
public readonly record struct SmartAttribute(byte Id, byte Current, byte Worst, long Raw, byte Threshold)
{
    /// <summary>The normalized value has reached the vendor threshold: the vendor itself counts this as failed.</summary>
    public bool IsFailing => Threshold is > 0 and < 0xFE && Current <= Threshold;
}

/// <summary>
/// Well-known SMART attribute IDs. Vendors mostly agree on these; where a family differs, the dataset says so
/// (<see cref="SmartCatalog"/>) and the counters follow it.
/// </summary>
public static class SmartId
{
    public const byte Reallocated = 0x05;
    public const byte PowerOnHours = 0x09;
    public const byte PowerCycles = 0x0C;
    public const byte ReportedUncorrectable = 0xBB;
    public const byte AirflowTemperature = 0xBE;

    /// <summary>
    /// Hard disks: emergency head retracts, counted when power is lost without warning. SSDs: unsafe shutdowns.
    /// HGST/WD Ultrastar and Toshiba DT01 keep the load/unload count here instead.
    /// </summary>
    public const byte PowerOffRetracts = 0xC0;

    /// <summary>Hard disks: heads unloaded to the ramp and loaded back.</summary>
    public const byte LoadCycles = 0xC1;

    public const byte Temperature = 0xC2;
    public const byte Pending = 0xC5;
    public const byte OfflineUncorrectable = 0xC6;

    /// <summary>Transfer errors between the disk and the controller: cable, connector or port.</summary>
    public const byte CrcErrors = 0xC7;
}

/// <summary>The attribute table of a SMART READ DATA block.</summary>
public sealed class SmartTable
{
    private const int FirstEntry = 2;
    private const int EntrySize = 12;
    private const int MaxEntries = 30;

    private SmartTable(IReadOnlyList<SmartAttribute> attributes) => Attributes = attributes;

    public IReadOnlyList<SmartAttribute> Attributes { get; }

    /// <param name="data">512-byte SMART READ DATA block.</param>
    /// <param name="thresholds">512-byte SMART READ THRESHOLDS block, or empty.</param>
    /// <returns>Null when the block holds no attribute.</returns>
    public static SmartTable? Parse(ReadOnlySpan<byte> data, ReadOnlySpan<byte> thresholds)
    {
        var limits = new Dictionary<byte, byte>();
        for (var i = 0; i < MaxEntries && FirstEntry + (i + 1) * EntrySize <= thresholds.Length; i++)
        {
            var entry = thresholds.Slice(FirstEntry + i * EntrySize, EntrySize);
            if (entry[0] != 0)
            {
                limits[entry[0]] = entry[1];
            }
        }

        var attributes = new List<SmartAttribute>();
        for (var i = 0; i < MaxEntries && FirstEntry + (i + 1) * EntrySize <= data.Length; i++)
        {
            // ID, flags (2 bytes), current, worst, raw value (6 bytes, little-endian), reserved.
            var entry = data.Slice(FirstEntry + i * EntrySize, EntrySize);
            if (entry[0] == 0)
            {
                continue;
            }

            var raw = BinaryPrimitives.ReadUInt32LittleEndian(entry[5..]) | (long)BinaryPrimitives.ReadUInt16LittleEndian(entry[9..]) << 32;
            attributes.Add(new SmartAttribute(entry[0], entry[3], entry[4], raw, limits.GetValueOrDefault(entry[0])));
        }

        return attributes.Count == 0 ? null : new SmartTable(attributes);
    }

    public SmartAttribute? Find(byte id)
    {
        foreach (var attribute in Attributes)
        {
            if (attribute.Id == id)
            {
                return attribute;
            }
        }

        return null;
    }

    /// <summary>
    /// The counters DonO follows, each from the attribute the disk's family uses for it. Several vendors pack extra data
    /// into the upper raw bytes (Seagate keeps milliseconds in the hours attribute, minimum and maximum beside the
    /// temperature), so only the low part is used.
    /// </summary>
    public DiskCounters ToCounters(SmartProfile profile)
    {
        long? Value(SmartRole role) => profile.Find(this, role) is { } attribute ? Low32(attribute) : null;

        var hours = profile.Find(this, SmartRole.PowerOnHours);
        int? temperature = null;
        foreach (var id in profile.IdsFor(SmartRole.Temperature))
        {
            temperature ??= TemperatureOf(Find(id));
        }

        return new()
        {
            PowerCycles = Value(SmartRole.PowerCycles),
            PowerOnHours = hours is not { } h ? null : profile.Describe(h.Id).Format == "minutes" ? Low32(h) / 60 : Low32(h),
            Reallocated = Value(SmartRole.Reallocated),
            Pending = Value(SmartRole.Pending),
            OfflineUncorrectable = Value(SmartRole.OfflineUncorrectable),
            ReportedUncorrectable = Value(SmartRole.ReportedUncorrectable),
            CrcErrors = Value(SmartRole.CrcErrors),
            PowerOffRetracts = profile.PowerLoss(this).Counter is { } loss ? Low32(loss) : null,
            TemperatureC = temperature,
        };
    }

    /// <summary>
    /// The attribute each counter of <see cref="ToCounters"/> is read from, keyed by attribute ID: what DonO finds about a
    /// counter is about that row of the table.
    /// </summary>
    public IReadOnlyDictionary<byte, SmartRole> CounterSources(SmartProfile profile)
    {
        var sources = new Dictionary<byte, SmartRole>();
        foreach (var role in Enum.GetValues<SmartRole>())
        {
            var attribute = role switch
            {
                SmartRole.PowerLoss => profile.PowerLoss(this).Counter,
                SmartRole.Temperature => profile.IdsFor(role).Select(Find).FirstOrDefault(a => TemperatureOf(a) is not null),
                _ => profile.Find(this, role),
            };
            if (attribute is { } a)
            {
                sources.TryAdd(a.Id, role);
            }
        }

        return sources;
    }

    internal static long Low32(SmartAttribute attribute) => attribute.Raw & 0xFFFFFFFF;

    private static int? TemperatureOf(SmartAttribute? attribute) =>
        attribute is { Raw: var raw } && (raw & 0xFF) is > 0 and < 120 ? (int)(raw & 0xFF) : null;
}

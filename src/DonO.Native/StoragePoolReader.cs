// SPDX-License-Identifier: GPL-3.0-or-later

using System.Globalization;
using System.Runtime.InteropServices;

namespace DonO.Native;

/// <summary>A disk of a Storage Spaces pool, as MSFT_PhysicalDisk reports it. Codes are left raw; DonO.Core names them.</summary>
/// <param name="DeviceId">The Windows disk number as text, or empty when Windows has lost the disk.</param>
/// <param name="Usage">MSFT_PhysicalDisk.Usage: 1 Auto-Select, 2 Manual-Select, 3 Hot Spare, 4 Retired, 5 Journal.</param>
/// <param name="Health">HealthStatus: 0 Healthy, 1 Warning, 2 Unhealthy, 5 Unknown.</param>
/// <param name="Status">OperationalStatus values.</param>
public sealed record PoolDiskData(
    string DeviceId,
    string Name,
    string Serial,
    int Usage,
    int Health,
    IReadOnlyList<int> Status,
    long SizeBytes,
    long AllocatedBytes);

/// <summary>A virtual disk (storage space) made from a pool, as MSFT_VirtualDisk reports it.</summary>
/// <param name="Resiliency">ResiliencySettingName: Simple, Mirror, Parity.</param>
/// <param name="Copies">NumberOfDataCopies.</param>
/// <param name="Redundancy">PhysicalDiskRedundancy: how many disks can fail without losing data.</param>
/// <param name="Provisioning">ProvisioningType: 1 Thin, 2 Fixed.</param>
/// <param name="DetachedReason">Why it is detached: 1 None, 2 By Policy, 3 Majority Disks Unhealthy, 4 Incomplete.</param>
/// <param name="DiskNumbers">The Windows disk numbers it shows up as (MSFT_VirtualDiskToDisk); none when detached.</param>
public sealed record SpaceData(
    string Name,
    string Resiliency,
    int Copies,
    int Redundancy,
    int Columns,
    int Provisioning,
    int Health,
    IReadOnlyList<int> Status,
    int DetachedReason,
    long SizeBytes,
    long FootprintBytes,
    long AllocatedBytes,
    IReadOnlyList<int> DiskNumbers);

/// <summary>A Storage Spaces pool made by the user, with its disks and the virtual disks made from it (MSFT_StoragePool).</summary>
/// <param name="ReadOnlyReason">Why it is read-only: 1 None, 2 By Policy, 3 Majority Disks Unhealthy.</param>
/// <param name="AlertThresholds">ThinProvisioningAlertThresholds, in percent of the pool.</param>
public sealed record StoragePoolData(
    string Name,
    int Health,
    IReadOnlyList<int> Status,
    bool IsReadOnly,
    int ReadOnlyReason,
    long SizeBytes,
    long AllocatedBytes,
    IReadOnlyList<int> AlertThresholds,
    IReadOnlyList<PoolDiskData> Disks,
    IReadOnlyList<SpaceData> Spaces);

/// <summary>
/// Reads the Storage Spaces pools through the Storage Management API (WMI namespace root\Microsoft\Windows\Storage).
/// Works without elevation. Only the pools' own records are read: nothing is sent to the disks beyond what Windows
/// already keeps about them.
/// </summary>
/// <remarks>
/// WMI is reached through its scripting object (WbemScripting.SWbemLocator), which every Windows has, so DonO needs no
/// extra library. Its numbers of 64 bits come back as text; <see cref="Long"/> reads both.
/// </remarks>
public static class StoragePoolReader
{
    private const string Namespace = @"root\Microsoft\Windows\Storage";

    /// <summary>
    /// Every concrete pool, never the primordial one (the disks that could join a pool). Empty when there is none;
    /// null when Windows could not be asked, so that a virtual disk of Storage Spaces is not taken for one without a pool.
    /// </summary>
    public static IReadOnlyList<StoragePoolData>? ReadAll() => Read(primordial: false);

    /// <param name="primordial">Read the primordial pool instead: every machine has one, so tests can read it anywhere.</param>
    internal static IReadOnlyList<StoragePoolData>? Read(bool primordial)
    {
        var type = Type.GetTypeFromProgID("WbemScripting.SWbemLocator", throwOnError: false);
        if (type is null)
        {
            return null;
        }

        object? locator = null;
        try
        {
            locator = Activator.CreateInstance(type);
            dynamic services = ((dynamic)locator!).ConnectServer(".", Namespace);
            var pools = new List<StoragePoolData>();
            foreach (var pool in Items((object)services.ExecQuery($"SELECT * FROM MSFT_StoragePool WHERE IsPrimordial = {(primordial ? "TRUE" : "FALSE")}")))
            {
                pools.Add(new StoragePoolData(
                    Text(pool, "FriendlyName"),
                    Int(pool, "HealthStatus", 5),
                    Ints(pool, "OperationalStatus"),
                    Get(pool, "IsReadOnly") is true,
                    Int(pool, "ReadOnlyReason", 0),
                    Long(pool, "Size"),
                    Long(pool, "AllocatedSize"),
                    Ints(pool, "ThinProvisioningAlertThresholds"),
                    [.. Associated(pool, "MSFT_StoragePoolToPhysicalDisk", "MSFT_PhysicalDisk").Select(PoolDisk)],
                    [.. Associated(pool, "MSFT_StoragePoolToVirtualDisk", "MSFT_VirtualDisk").Select(Space)]));
            }

            return pools;
        }
        catch (Exception e) when (e is COMException or UnauthorizedAccessException or InvalidCastException or FormatException
            or OverflowException or Microsoft.CSharp.RuntimeBinder.RuntimeBinderException)
        {
            return null;
        }
        finally
        {
            if (locator is not null && Marshal.IsComObject(locator))
            {
                Marshal.FinalReleaseComObject(locator);
            }
        }
    }

    private static PoolDiskData PoolDisk(object disk) => new(
        Text(disk, "DeviceId"),
        Text(disk, "FriendlyName"),
        Text(disk, "SerialNumber").Trim(),
        Int(disk, "Usage", 0),
        Int(disk, "HealthStatus", 5),
        Ints(disk, "OperationalStatus"),
        Long(disk, "Size"),
        Long(disk, "AllocatedSize"));

    private static SpaceData Space(object space) => new(
        Text(space, "FriendlyName"),
        Text(space, "ResiliencySettingName"),
        Int(space, "NumberOfDataCopies", 0),
        Int(space, "PhysicalDiskRedundancy", 0),
        Int(space, "NumberOfColumns", 0),
        Int(space, "ProvisioningType", 0),
        Int(space, "HealthStatus", 5),
        Ints(space, "OperationalStatus"),
        Int(space, "DetachedReason", 0),
        Long(space, "Size"),
        Long(space, "FootprintOnPool"),
        Long(space, "AllocatedSize"),
        [.. Associated(space, "MSFT_VirtualDiskToDisk", "MSFT_Disk").Select(disk => Int(disk, "Number", -1)).Where(n => n >= 0)]);

    /// <summary>The objects linked to <paramref name="item"/> through the association class.</summary>
    private static List<object> Associated(object item, string association, string result) =>
        Items((object)((dynamic)item).Associators_(association, result));

    /// <summary>The objects of an SWbemObjectSet, by index: no COM enumerator needed.</summary>
    private static List<object> Items(object set)
    {
        dynamic objects = set;
        var items = new List<object>();
        int count = objects.Count;
        for (var i = 0; i < count; i++)
        {
            items.Add((object)objects.ItemIndex(i));
        }

        return items;
    }

    /// <summary>A property's value, or null when it is empty or the class has no such property.</summary>
    private static object? Get(object item, string name)
    {
        try
        {
            object? value = ((dynamic)item).Properties_.Item(name).Value;
            return value is DBNull ? null : value;
        }
        catch (COMException)
        {
            return null;
        }
    }

    private static string Text(object item, string name) => Get(item, name) is { } value ? Convert.ToString(value, CultureInfo.InvariantCulture) ?? string.Empty : string.Empty;

    private static int Int(object item, string name, int missing) =>
        Get(item, name) is { } value ? Convert.ToInt32(value, CultureInfo.InvariantCulture) : missing;

    /// <summary>uint64 values come back as text from the scripting object.</summary>
    private static long Long(object item, string name) => Get(item, name) switch
    {
        null => 0,
        string text => ulong.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out var value) ? (long)Math.Min(value, long.MaxValue) : 0,
        var value => Convert.ToInt64(value, CultureInfo.InvariantCulture),
    };

    private static List<int> Ints(object item, string name) =>
        Get(item, name) is Array values ? [.. values.Cast<object?>().Where(v => v is not null and not DBNull).Select(v => Convert.ToInt32(v, CultureInfo.InvariantCulture))] : [];
}

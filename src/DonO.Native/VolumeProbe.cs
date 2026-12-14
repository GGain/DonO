// SPDX-License-Identifier: GPL-3.0-or-later

using Microsoft.Win32.SafeHandles;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.Storage.FileSystem;
using Windows.Win32.System.Ioctl;

namespace DonO.Native;

/// <summary>What the scheduler needs to know about a volume. No administrator rights needed.</summary>
/// <param name="Serial">Volume serial number; together with a file ID it identifies a file.</param>
/// <param name="DiskNumber">Physical disk, or -1 when unknown (RAID, network...).</param>
/// <param name="HasSeekPenalty">True for hard disks. Unknown counts as true: fewer threads is the safe choice.</param>
public readonly record struct VolumeTraits(uint Serial, int DiskNumber, bool HasSeekPenalty);

public static class VolumeProbe
{
    /// <param name="volumeRoot">Drive root such as <c>D:\</c>.</param>
    public static VolumeTraits Probe(string volumeRoot)
    {
        PInvoke.GetVolumeInformation(volumeRoot, default, out var serial, out _, out _, default);

        // Access 0 is enough for these two queries and does not require elevation.
        using var volume = PInvoke.CreateFile(
            @"\\.\" + volumeRoot.TrimEnd('\\'),
            0,
            FILE_SHARE_MODE.FILE_SHARE_READ | FILE_SHARE_MODE.FILE_SHARE_WRITE,
            null,
            FILE_CREATION_DISPOSITION.OPEN_EXISTING,
            0,
            null);
        return volume.IsInvalid
            ? new VolumeTraits(serial, -1, true)
            : new VolumeTraits(serial, QueryDiskNumber(volume), QuerySeekPenalty(volume));
    }

    private static unsafe int QueryDiskNumber(SafeFileHandle volume)
    {
        STORAGE_DEVICE_NUMBER number;
        uint returned;
        return PInvoke.DeviceIoControl(
            (HANDLE)volume.DangerousGetHandle(), PInvoke.IOCTL_STORAGE_GET_DEVICE_NUMBER,
            null, 0, &number, (uint)sizeof(STORAGE_DEVICE_NUMBER), &returned, null)
            ? (int)number.DeviceNumber
            : -1;
    }

    private static unsafe bool QuerySeekPenalty(SafeFileHandle volume)
    {
        var query = new STORAGE_PROPERTY_QUERY
        {
            PropertyId = STORAGE_PROPERTY_ID.StorageDeviceSeekPenaltyProperty,
            QueryType = STORAGE_QUERY_TYPE.PropertyStandardQuery,
        };
        DEVICE_SEEK_PENALTY_DESCRIPTOR descriptor;
        uint returned;
        var ok = PInvoke.DeviceIoControl(
            (HANDLE)volume.DangerousGetHandle(), PInvoke.IOCTL_STORAGE_QUERY_PROPERTY,
            &query, (uint)sizeof(STORAGE_PROPERTY_QUERY),
            &descriptor, (uint)sizeof(DEVICE_SEEK_PENALTY_DESCRIPTOR), &returned, null);
        return !ok || descriptor.IncursSeekPenalty;
    }
}

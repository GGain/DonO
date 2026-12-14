// SPDX-License-Identifier: GPL-3.0-or-later

using System.Buffers.Binary;
using System.Runtime.InteropServices;
using System.Text;
using Microsoft.Win32.SafeHandles;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.Storage.FileSystem;
using Windows.Win32.Storage.IscsiDisc;

namespace DonO.Native;

/// <summary>How the disk is attached (STORAGE_BUS_TYPE).</summary>
public enum StorageBus
{
    Unknown = 0,
    Scsi = 1,
    Atapi = 2,
    Ata = 3,
    Ieee1394 = 4,
    Ssa = 5,
    Fibre = 6,
    Usb = 7,
    Raid = 8,
    Iscsi = 9,
    Sas = 10,
    Sata = 11,
    Sd = 12,
    Mmc = 13,
    Virtual = 14,
    FileBackedVirtual = 15,
    Spaces = 16,
    Nvme = 17,
    Scm = 18,
    Ufs = 19,
}

/// <summary>Where the SMART attribute table came from.</summary>
public enum SmartSource
{
    None,

    /// <summary>IOCTL_STORAGE_PREDICT_FAILURE: the disk driver asks the disk. Works without elevation on AHCI ports.</summary>
    Windows,

    /// <summary>ATA PASS-THROUGH(16) sent through the SCSI stack. Needs elevation; works behind SAS cards and most USB bridges.</summary>
    PassThrough,
}

/// <summary>Why there is no SMART attribute table.</summary>
public enum SmartMissingReason
{
    None,

    /// <summary>The driver does not answer without elevation (SAS/RAID cards, USB bridges).</summary>
    NeedsElevation,

    /// <summary>The disk or its controller does not report SMART attributes (NVMe has its own health log instead).</summary>
    NotSupported,

    /// <summary>Not asked for: the disk was not among those the user chose, so only its identity was read.</summary>
    NotRead,
}

/// <summary>Everything read from one physical disk. Byte blocks are raw device answers, parsed by DonO.Core.</summary>
/// <param name="Number">Windows disk number (\\.\PhysicalDriveN). It can change between boots.</param>
/// <param name="SmartData">512-byte SMART READ DATA block, or null.</param>
/// <param name="SmartThresholds">512-byte SMART READ THRESHOLDS block, or null (only read through pass-through).</param>
/// <param name="PredictsFailure">The drive's own failure prediction, when the driver reports it.</param>
/// <param name="AtaGeneralStatistics">Page 1 of the ATA Device Statistics log (power-on resets, hours), or null.</param>
/// <param name="NvmeHealthLog">512-byte NVMe SMART / Health Information log, or null.</param>
public sealed record PhysicalDiskData(
    int Number,
    string Model,
    string Serial,
    string Firmware,
    StorageBus Bus,
    bool IsRemovableMedia,
    long SizeBytes,
    bool? HasSeekPenalty,
    byte[]? SmartData,
    byte[]? SmartThresholds,
    SmartSource SmartSource,
    SmartMissingReason SmartMissing,
    bool? PredictsFailure,
    byte[]? AtaGeneralStatistics,
    byte[]? NvmeHealthLog);

/// <summary>
/// Reads identity and health data of every physical disk. Only device queries are sent; no sector is read or written.
/// Without elevation the disk is opened with access 0, which allows the descriptor, size, failure prediction,
/// ATA statistics and NVMe health queries. With elevation SMART can also be read through ATA pass-through.
/// </summary>
public static class PhysicalDiskReader
{
    private const int MaxDisks = 64;
    private const int BlockSize = 512;
    private const uint GenericReadWrite = 0x80000000 | 0x40000000;

    private const int StorageDeviceProperty = 0;
    private const int StorageDeviceSeekPenaltyProperty = 7;
    private const int StorageDeviceProtocolSpecificProperty = 50;
    private const int ProtocolTypeAta = 2;
    private const int ProtocolTypeNvme = 3;
    private const int DataTypeLogPage = 2;
    private const int AtaDeviceStatisticsLog = 0x04;
    private const int NvmeHealthLogPage = 0x02;

    private const byte SmartReadData = 0xD0;
    private const byte SmartReadThresholds = 0xD1;

    /// <param name="usePassThrough">Try ATA pass-through first. Only useful when the process is elevated.</param>
    /// <param name="readHealth">
    /// The disk numbers whose SMART, statistics and NVMe log are read, or null for all. The others get their identity only
    /// (model, serial, bus, size): answers Windows keeps, so the disk itself is not asked anything.
    /// </param>
    public static IReadOnlyList<PhysicalDiskData> ReadAll(bool usePassThrough, Func<int, bool>? readHealth = null)
    {
        var disks = new List<PhysicalDiskData>();
        for (var number = 0; number < MaxDisks; number++)
        {
            using var device = Open(number, 0);
            if (!device.IsInvalid)
            {
                disks.Add(Read(number, device, usePassThrough, readHealth?.Invoke(number) ?? true));
            }
        }

        return disks;
    }

    private static SafeFileHandle Open(int number, uint access) => PInvoke.CreateFile(
        $@"\\.\PhysicalDrive{number}",
        access,
        FILE_SHARE_MODE.FILE_SHARE_READ | FILE_SHARE_MODE.FILE_SHARE_WRITE,
        null,
        FILE_CREATION_DISPOSITION.OPEN_EXISTING,
        0,
        null);

    private static PhysicalDiskData Read(int number, SafeFileHandle device, bool usePassThrough, bool readHealth)
    {
        var descriptor = QueryProperty(device, StorageDeviceProperty, 1024);
        var (model, serial, firmware, bus, removable) = ParseDescriptor(descriptor);
        var size = Control(device, PInvoke.IOCTL_DISK_GET_DRIVE_GEOMETRY_EX, [], 256) is { Length: >= 32 } geometry
            ? BinaryPrimitives.ReadInt64LittleEndian(geometry.AsSpan(24))
            : 0;
        bool? seekPenalty = QueryProperty(device, StorageDeviceSeekPenaltyProperty, 12) is { Length: >= 9 } penalty
            ? penalty[8] != 0
            : null;

        if (!readHealth)
        {
            return new PhysicalDiskData(number, model, serial, firmware, bus, removable, size, seekPenalty,
                null, null, SmartSource.None, SmartMissingReason.NotRead, null, null, null);
        }

        if (bus == StorageBus.Nvme)
        {
            var health = QueryProtocolData(device, ProtocolTypeNvme, NvmeHealthLogPage, 0);
            return new PhysicalDiskData(number, model, serial, firmware, bus, removable, size, seekPenalty,
                null, null, SmartSource.None, SmartMissingReason.NotSupported, null, null, health);
        }

        byte[]? data = null, thresholds = null;
        bool? predicts = null;
        var source = SmartSource.None;
        if (usePassThrough && !IsVirtual(bus))
        {
            using var readWrite = Open(number, GenericReadWrite);
            if (!readWrite.IsInvalid && AtaPassThroughSmart(readWrite, SmartReadData) is { } passData && HasAttributes(passData))
            {
                data = passData;
                thresholds = AtaPassThroughSmart(readWrite, SmartReadThresholds);
                source = SmartSource.PassThrough;
            }
        }

        if (data is null && Control(device, PInvoke.IOCTL_STORAGE_PREDICT_FAILURE, [], 4 + BlockSize) is { Length: 4 + BlockSize } prediction
            && HasAttributes(prediction.AsSpan(4)))
        {
            data = prediction[4..];
            predicts = BinaryPrimitives.ReadInt32LittleEndian(prediction) != 0;
            source = SmartSource.Windows;
        }

        var missing = data is not null ? SmartMissingReason.None
            : IsVirtual(bus) || usePassThrough ? SmartMissingReason.NotSupported
            : SmartMissingReason.NeedsElevation;
        var statistics = IsVirtual(bus) ? null : QueryProtocolData(device, ProtocolTypeAta, AtaDeviceStatisticsLog, 1);
        return new PhysicalDiskData(number, model, serial, firmware, bus, removable, size, seekPenalty,
            data, thresholds, source, missing, predicts, statistics, null);
    }

    private static bool IsVirtual(StorageBus bus) =>
        bus is StorageBus.Virtual or StorageBus.FileBackedVirtual or StorageBus.Spaces or StorageBus.Iscsi;

    /// <summary>A SMART block holds up to 30 attributes of 12 bytes from offset 2; an attribute ID of 0 marks an empty slot.</summary>
    private static bool HasAttributes(ReadOnlySpan<byte> block)
    {
        for (var offset = 2; offset + 12 <= Math.Min(block.Length, 362); offset += 12)
        {
            if (block[offset] != 0)
            {
                return true;
            }
        }

        return false;
    }

    private static (string Model, string Serial, string Firmware, StorageBus Bus, bool Removable) ParseDescriptor(byte[]? descriptor)
    {
        if (descriptor is null || descriptor.Length < 32)
        {
            return (string.Empty, string.Empty, string.Empty, StorageBus.Unknown, false);
        }

        // STORAGE_DEVICE_DESCRIPTOR: offsets of the vendor, product, revision and serial strings, then the bus type.
        var vendor = AsciiAt(descriptor, 12);
        var product = AsciiAt(descriptor, 16);
        var model = vendor.Length == 0 || vendor.Equals("ATA", StringComparison.OrdinalIgnoreCase) ? product : $"{vendor} {product}";
        return (model, AsciiAt(descriptor, 24), AsciiAt(descriptor, 20),
            (StorageBus)BinaryPrimitives.ReadInt32LittleEndian(descriptor.AsSpan(28)), descriptor[10] != 0);
    }

    private static string AsciiAt(byte[] buffer, int offsetField)
    {
        var offset = BinaryPrimitives.ReadInt32LittleEndian(buffer.AsSpan(offsetField));
        if (offset <= 0 || offset >= buffer.Length)
        {
            return string.Empty;
        }

        var end = Array.IndexOf(buffer, (byte)0, offset);
        return Encoding.ASCII.GetString(buffer, offset, (end < 0 ? buffer.Length : end) - offset).Trim();
    }

    private static byte[]? QueryProperty(SafeFileHandle device, int propertyId, int outputSize)
    {
        Span<byte> query = stackalloc byte[12]; // STORAGE_PROPERTY_QUERY, PropertyStandardQuery
        query.Clear();
        BinaryPrimitives.WriteInt32LittleEndian(query, propertyId);
        return Control(device, PInvoke.IOCTL_STORAGE_QUERY_PROPERTY, query, outputSize);
    }

    /// <summary>A log page through IOCTL_STORAGE_QUERY_PROPERTY: allowed with access 0 on drivers that support it.</summary>
    private static byte[]? QueryProtocolData(SafeFileHandle device, int protocol, int logPage, int subValue)
    {
        // STORAGE_PROPERTY_QUERY header (8 bytes) followed by STORAGE_PROTOCOL_SPECIFIC_DATA (40 bytes) and room for the data.
        const int SpecificDataSize = 40;
        var input = new byte[8 + SpecificDataSize + BlockSize];
        BinaryPrimitives.WriteInt32LittleEndian(input.AsSpan(0), StorageDeviceProtocolSpecificProperty);
        BinaryPrimitives.WriteInt32LittleEndian(input.AsSpan(8), protocol);
        BinaryPrimitives.WriteInt32LittleEndian(input.AsSpan(12), DataTypeLogPage);
        BinaryPrimitives.WriteInt32LittleEndian(input.AsSpan(16), logPage);
        BinaryPrimitives.WriteInt32LittleEndian(input.AsSpan(20), subValue);
        BinaryPrimitives.WriteInt32LittleEndian(input.AsSpan(24), SpecificDataSize);
        BinaryPrimitives.WriteInt32LittleEndian(input.AsSpan(28), BlockSize);
        if (Control(device, PInvoke.IOCTL_STORAGE_QUERY_PROPERTY, input, input.Length) is not { Length: >= 8 + SpecificDataSize } output)
        {
            return null;
        }

        // STORAGE_PROTOCOL_DATA_DESCRIPTOR: Version, Size, then the same STORAGE_PROTOCOL_SPECIFIC_DATA with the data offset filled in.
        var offset = 8 + BinaryPrimitives.ReadInt32LittleEndian(output.AsSpan(8 + 16));
        var length = Math.Min(BinaryPrimitives.ReadInt32LittleEndian(output.AsSpan(8 + 20)), output.Length - offset);
        return length >= BlockSize ? output.AsSpan(offset, BlockSize).ToArray() : null;
    }

    /// <summary>SMART READ DATA or READ THRESHOLDS as an ATA PASS-THROUGH(16) command (SAT), PIO data-in, one block.</summary>
    private static unsafe byte[]? AtaPassThroughSmart(SafeFileHandle device, byte feature)
    {
        const int SenseSize = 32;
        var headerSize = sizeof(SCSI_PASS_THROUGH);
        var senseOffset = headerSize;
        var dataOffset = (headerSize + SenseSize + 7) & ~7;
        var buffer = new byte[dataOffset + BlockSize];

        BinaryPrimitives.WriteUInt16LittleEndian(buffer.AsSpan(Offset(nameof(SCSI_PASS_THROUGH.Length))), (ushort)headerSize);
        buffer[Offset(nameof(SCSI_PASS_THROUGH.CdbLength))] = 16;
        buffer[Offset(nameof(SCSI_PASS_THROUGH.SenseInfoLength))] = SenseSize;
        buffer[Offset(nameof(SCSI_PASS_THROUGH.DataIn))] = 1; // SCSI_IOCTL_DATA_IN
        BinaryPrimitives.WriteUInt32LittleEndian(buffer.AsSpan(Offset(nameof(SCSI_PASS_THROUGH.DataTransferLength))), BlockSize);
        BinaryPrimitives.WriteUInt32LittleEndian(buffer.AsSpan(Offset(nameof(SCSI_PASS_THROUGH.TimeOutValue))), 10);
        var dataBufferOffset = buffer.AsSpan(Offset(nameof(SCSI_PASS_THROUGH.DataBufferOffset)));
        if (IntPtr.Size == 8)
        {
            BinaryPrimitives.WriteUInt64LittleEndian(dataBufferOffset, (ulong)dataOffset);
        }
        else
        {
            BinaryPrimitives.WriteUInt32LittleEndian(dataBufferOffset, (uint)dataOffset);
        }

        BinaryPrimitives.WriteUInt32LittleEndian(buffer.AsSpan(Offset(nameof(SCSI_PASS_THROUGH.SenseInfoOffset))), (uint)senseOffset);

        var cdb = buffer.AsSpan(Offset(nameof(SCSI_PASS_THROUGH.Cdb)), 16);
        cdb[0] = 0x85;    // ATA PASS-THROUGH(16)
        cdb[1] = 4 << 1;  // protocol: PIO data-in
        cdb[2] = 0x0E;    // T_DIR = from device, BYT_BLOK = blocks, T_LENGTH = in the sector count field
        cdb[4] = feature;
        cdb[6] = 1;       // one block
        cdb[10] = 0x4F;   // LBA mid and high: the SMART signature
        cdb[12] = 0xC2;
        cdb[14] = 0xB0;   // SMART

        if (!ControlInPlace(device, PInvoke.IOCTL_SCSI_PASS_THROUGH, buffer) || buffer[Offset(nameof(SCSI_PASS_THROUGH.ScsiStatus))] != 0)
        {
            return null;
        }

        return buffer.AsSpan(dataOffset, BlockSize).ToArray();
    }

    private static int Offset(string field) => (int)Marshal.OffsetOf<SCSI_PASS_THROUGH>(field);

    private static unsafe byte[]? Control(SafeFileHandle device, uint code, ReadOnlySpan<byte> input, int outputSize)
    {
        var output = new byte[outputSize];
        uint returned;
        bool ok;
        fixed (byte* inputPointer = input)
        fixed (byte* outputPointer = output)
        {
            ok = PInvoke.DeviceIoControl((HANDLE)device.DangerousGetHandle(), code,
                input.IsEmpty ? null : inputPointer, (uint)input.Length, outputPointer, (uint)output.Length, &returned, null);
        }

        return ok ? output.AsSpan(0, (int)returned).ToArray() : null;
    }

    private static unsafe bool ControlInPlace(SafeFileHandle device, uint code, byte[] buffer)
    {
        uint returned;
        fixed (byte* pointer = buffer)
        {
            return PInvoke.DeviceIoControl((HANDLE)device.DangerousGetHandle(), code,
                pointer, (uint)buffer.Length, pointer, (uint)buffer.Length, &returned, null);
        }
    }
}

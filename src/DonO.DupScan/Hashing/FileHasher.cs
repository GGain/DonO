// SPDX-License-Identifier: GPL-3.0-or-later

using System.Buffers.Binary;
using System.IO.Compression;
using System.Security.Cryptography;
using DonO.Native;

namespace DonO.DupScan.Hashing;

/// <summary>SHA-256 truncated to 128 bits: still collision-resistant, and faster than any hard disk.</summary>
internal static class FileHasher
{
    private const int BlockSize = 64 * 1024;
    private const int SequentialBufferSize = 4 * 1024 * 1024;

    /// <summary>Up to this size the three blocks cover the whole file, so the sample hash is a full hash.</summary>
    public const long SampleCoversWholeFile = 3 * BlockSize;

    /// <summary>
    /// Samples that compress below this size prove nothing. Seen on real data: X-ray images of different parts
    /// share empty margins that compress to 1 KB, while samples of true duplicates stayed above 9 KB.
    /// </summary>
    public const int MinDetail = 16 * 1024;

    [ThreadStatic]
    private static byte[]? _sampleBuffer;

    [ThreadStatic]
    private static byte[]? _sequentialBuffer;

    public static UInt128 HashSample(string path, long expectedSize) =>
        Truncate(SHA256.HashData(ReadSample(path, expectedSize)));

    /// <returns>Compressed size of the sample, in bytes.</returns>
    public static UInt128 MeasureDetail(string path, long expectedSize)
    {
        using var compressed = new MemoryStream();
        using (var deflate = new DeflateStream(compressed, CompressionLevel.Fastest, leaveOpen: true))
        {
            deflate.Write(ReadSample(path, expectedSize));
        }

        return (UInt128)compressed.Length;
    }

    public static byte[] ReadStart(string path, int length)
    {
        using var handle = Open(path, FileOptions.None);
        var start = new byte[length];
        ReadExactly(handle, start, 0, path);
        return start;
    }

    private static ReadOnlySpan<byte> ReadSample(string path, long expectedSize)
    {
        using var handle = Open(path, FileOptions.None);
        EnsureSize(RandomAccess.GetLength(handle), expectedSize, path);
        var buffer = _sampleBuffer ??= new byte[SampleCoversWholeFile];
        int length;
        if (expectedSize <= SampleCoversWholeFile)
        {
            length = (int)expectedSize;
            ReadExactly(handle, buffer.AsSpan(0, length), 0, path);
        }
        else
        {
            length = buffer.Length;
            ReadExactly(handle, buffer.AsSpan(0, BlockSize), 0, path);
            ReadExactly(handle, buffer.AsSpan(BlockSize, BlockSize), (expectedSize / 2) & ~4095L, path);
            ReadExactly(handle, buffer.AsSpan(2 * BlockSize, BlockSize), expectedSize - BlockSize, path);
        }

        return buffer.AsSpan(0, length);
    }

    public static UInt128 HashFull(string path, long expectedSize, Action<long>? onBytesRead, CancellationToken cancellationToken)
    {
        using var handle = Open(path, FileOptions.SequentialScan);
        EnsureSize(RandomAccess.GetLength(handle), expectedSize, path);
        using var sha = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        var buffer = _sequentialBuffer ??= new byte[SequentialBufferSize];
        long offset = 0;
        while (offset < expectedSize)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var read = RandomAccess.Read(handle, buffer.AsSpan(0, (int)Math.Min(buffer.Length, expectedSize - offset)), offset);
            if (read == 0)
            {
                throw new IOException($"File đã thay đổi khi đang đọc: {path}");
            }

            sha.AppendData(buffer, 0, read);
            offset += read;
            onBytesRead?.Invoke(read);
        }

        return Truncate(sha.GetHashAndReset());
    }

    private static Microsoft.Win32.SafeHandles.SafeFileHandle Open(string path, FileOptions options) =>
        File.OpenHandle(
            DirectoryReader.ToExtendedPath(path), FileMode.Open, FileAccess.Read,
            FileShare.ReadWrite | FileShare.Delete, options);

    private static void EnsureSize(long actual, long expected, string path)
    {
        if (actual != expected)
        {
            throw new IOException($"File đã thay đổi kể từ lúc quét: {path}");
        }
    }

    private static void ReadExactly(Microsoft.Win32.SafeHandles.SafeFileHandle handle, Span<byte> buffer, long offset, string path)
    {
        while (buffer.Length > 0)
        {
            var read = RandomAccess.Read(handle, buffer, offset);
            if (read == 0)
            {
                throw new IOException($"File đã thay đổi khi đang đọc: {path}");
            }

            buffer = buffer[read..];
            offset += read;
        }
    }

    private static UInt128 Truncate(byte[] hash) => BinaryPrimitives.ReadUInt128LittleEndian(hash);
}

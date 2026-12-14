// SPDX-License-Identifier: GPL-3.0-or-later

using System.ComponentModel;
using System.Runtime.InteropServices;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.Storage.FileSystem;

namespace DonO.Native;

/// <summary>One entry of a directory listing. Everything comes from the directory itself; the file is never opened.</summary>
public readonly record struct DirectoryEntry(
    string Name,
    long Size,
    long AllocationSize,
    long LastWriteTimeUtc,
    long FileId,
    uint Attributes,
    uint ReparseTag)
{
    private const uint DirectoryAttribute = 0x10;
    private const uint ReparsePointAttribute = 0x400;

    /// <summary>FILE_ATTRIBUTE_OFFLINE | RECALL_ON_OPEN | RECALL_ON_DATA_ACCESS.</summary>
    private const uint RecallAttributes = 0x1000 | 0x40000 | 0x400000;

    /// <summary>IO_REPARSE_TAG_CLOUD with the per-provider nibble masked out.</summary>
    private const uint CloudTag = 0x9000001A;
    private const uint CloudTagMask = 0xFFFF0FFF;

    public bool IsDirectory => (Attributes & DirectoryAttribute) != 0;

    /// <summary>The content lives on a server: opening the file would download it.</summary>
    public bool IsCloudPlaceholder => (Attributes & RecallAttributes) != 0;

    /// <summary>
    /// The entry points somewhere else (junction, symlink, mount point, app alias...).
    /// Folders synced by OneDrive carry a cloud tag but hold real local files, so they are not links.
    /// </summary>
    public bool IsLink => (Attributes & ReparsePointAttribute) != 0 && (ReparseTag & CloudTagMask) != CloudTag;
}

/// <summary>Lists a directory in large batches with GetFileInformationByHandleEx(FileIdBothDirectoryInfo).</summary>
public static class DirectoryReader
{
    private const int BufferSize = 256 * 1024;
    private const uint FileListDirectory = 0x0001;

    [ThreadStatic]
    private static byte[]? _buffer;

    /// <summary>
    /// Appends the entries of <paramref name="directory"/> to <paramref name="entries"/>, without "." and "..".
    /// Returns 0, or the Win32 error that stopped the listing (entries read before the error are kept).
    /// </summary>
    public static unsafe int Read(string directory, List<DirectoryEntry> entries)
    {
        using var handle = PInvoke.CreateFile(
            ToExtendedPath(directory),
            FileListDirectory,
            FILE_SHARE_MODE.FILE_SHARE_READ | FILE_SHARE_MODE.FILE_SHARE_WRITE | FILE_SHARE_MODE.FILE_SHARE_DELETE,
            null,
            FILE_CREATION_DISPOSITION.OPEN_EXISTING,
            FILE_FLAGS_AND_ATTRIBUTES.FILE_FLAG_BACKUP_SEMANTICS,
            null);
        if (handle.IsInvalid)
        {
            return Marshal.GetLastPInvokeError();
        }

        var buffer = _buffer ??= GC.AllocateArray<byte>(BufferSize, pinned: true);
        fixed (byte* start = buffer)
        {
            while (true)
            {
                if (!PInvoke.GetFileInformationByHandleEx(
                        (HANDLE)handle.DangerousGetHandle(), FILE_INFO_BY_HANDLE_CLASS.FileIdBothDirectoryInfo, start, BufferSize))
                {
                    var error = Marshal.GetLastPInvokeError();
                    return error == (int)WIN32_ERROR.ERROR_NO_MORE_FILES ? 0 : error;
                }

                var current = start;
                while (true)
                {
                    var info = (FILE_ID_BOTH_DIR_INFO*)current;
                    var name = new ReadOnlySpan<char>(&info->FileName, (int)info->FileNameLength / sizeof(char));
                    if (name is not "." and not "..")
                    {
                        // For reparse points the file system returns the reparse tag in EaSize.
                        entries.Add(new DirectoryEntry(
                            name.ToString(),
                            info->EndOfFile,
                            info->AllocationSize,
                            info->LastWriteTime,
                            info->FileId,
                            info->FileAttributes,
                            info->EaSize));
                    }

                    if (info->NextEntryOffset == 0)
                    {
                        break;
                    }

                    current += info->NextEntryOffset;
                }
            }
        }
    }

    /// <summary>Adds the \\?\ prefix: no MAX_PATH limit, and names ending in a dot or a space stay intact.</summary>
    public static string ToExtendedPath(string path) =>
        path.StartsWith(@"\\", StringComparison.Ordinal) ? path : @"\\?\" + path;

    /// <summary>System message of a Win32 error code.</summary>
    public static string DescribeError(int error) => new Win32Exception(error).Message;
}

// SPDX-License-Identifier: GPL-3.0-or-later

namespace DonO.Core;

/// <summary>Why a file could not be read or written, sorted into the causes a user can act on.</summary>
public enum FileProblemKind
{
    /// <summary>Windows refused: permissions, a read-only file, or Controlled folder access of Windows Security.</summary>
    NoAccess,

    /// <summary>The drive or the folder is not there, or the drive is not ready: an unplugged disk, for example.</summary>
    NotFound,

    /// <summary>No space left on the drive.</summary>
    DiskFull,

    /// <summary>Another program holds the file open.</summary>
    InUse,

    /// <summary>Any other error; <see cref="FileProblem.Message"/> tells more.</summary>
    Other,
}

/// <param name="Message">The message of the system, for the details.</param>
public sealed record FileProblem(FileProblemKind Kind, string Message)
{
    private const int ErrorNotReady = 21;
    private const int ErrorSharingViolation = 32;
    private const int ErrorLockViolation = 33;
    private const int ErrorHandleDiskFull = 39;
    private const int ErrorDiskFull = 112;

    public static FileProblem From(Exception e) => new(KindOf(e), e.Message);

    private static FileProblemKind KindOf(Exception e) => e switch
    {
        UnauthorizedAccessException => FileProblemKind.NoAccess,
        DirectoryNotFoundException or DriveNotFoundException or FileNotFoundException => FileProblemKind.NotFound,

        // A Win32 error carried as an HRESULT: 0x8007xxxx.
        IOException { HResult: var hr } when unchecked((uint)hr) >> 16 == 0x8007 => (hr & 0xFFFF) switch
        {
            ErrorNotReady => FileProblemKind.NotFound,
            ErrorSharingViolation or ErrorLockViolation => FileProblemKind.InUse,
            ErrorHandleDiskFull or ErrorDiskFull => FileProblemKind.DiskFull,
            _ => FileProblemKind.Other,
        },
        _ => FileProblemKind.Other,
    };
}

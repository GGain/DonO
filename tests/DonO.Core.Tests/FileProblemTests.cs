// SPDX-License-Identifier: GPL-3.0-or-later

namespace DonO.Core.Tests;

/// <summary>Errors of files are sorted into causes the user can act on, so the message can say why, not only that it failed.</summary>
public class FileProblemTests
{
    [Theory]
    [InlineData(0x80070015u, FileProblemKind.NotFound)] // ERROR_NOT_READY: the drive went away
    [InlineData(0x80070020u, FileProblemKind.InUse)] // ERROR_SHARING_VIOLATION
    [InlineData(0x80070021u, FileProblemKind.InUse)] // ERROR_LOCK_VIOLATION
    [InlineData(0x80070070u, FileProblemKind.DiskFull)] // ERROR_DISK_FULL
    [InlineData(0x80070027u, FileProblemKind.DiskFull)] // ERROR_HANDLE_DISK_FULL
    [InlineData(0x80070017u, FileProblemKind.Other)] // ERROR_CRC: a bad sector, nothing the user can fix here
    [InlineData(0x80131620u, FileProblemKind.Other)] // COR_E_IO: no Win32 error behind it
    public void IoError_IsSortedByItsWin32Code(uint hresult, FileProblemKind kind)
    {
        var problem = FileProblem.From(new IOException("message", unchecked((int)hresult)));

        Assert.Equal(kind, problem.Kind);
        Assert.Equal("message", problem.Message);
    }

    [Fact]
    public void TypedErrors_AreSortedByTheirType()
    {
        Assert.Equal(FileProblemKind.NoAccess, FileProblem.From(new UnauthorizedAccessException("denied")).Kind);
        Assert.Equal(FileProblemKind.NotFound, FileProblem.From(new DirectoryNotFoundException("gone")).Kind);
        Assert.Equal(FileProblemKind.NotFound, FileProblem.From(new DriveNotFoundException("gone")).Kind);
        Assert.Equal(FileProblemKind.Other, FileProblem.From(new ArgumentException("bad path")).Kind);
    }

    [Fact]
    public void FileHeldOpen_IsInUse()
    {
        var path = Path.Combine(Path.GetTempPath(), "dono-problem-" + Guid.NewGuid().ToString("N"));
        try
        {
            using var held = new FileStream(path, FileMode.CreateNew, FileAccess.ReadWrite, FileShare.None);
            var error = Assert.ThrowsAny<IOException>(() => File.ReadAllBytes(path));

            Assert.Equal(FileProblemKind.InUse, FileProblem.From(error).Kind);
        }
        finally
        {
            File.Delete(path);
        }
    }
}

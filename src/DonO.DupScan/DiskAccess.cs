// SPDX-License-Identifier: GPL-3.0-or-later

namespace DonO.DupScan;

/// <summary>A drive stopped responding. The scan must not continue: more reads can make it worse, and the result would be incomplete.</summary>
public sealed class DiskFailureException(string path, string detail)
    : Exception($"Ổ {Path.GetPathRoot(path)} ngừng phản hồi khi đọc {path} ({detail}).");

/// <summary>Reads one disk by running <paramref name="Work"/> on up to <paramref name="Workers"/> threads.</summary>
internal readonly record struct DiskJob(int Workers, Action Work);

/// <summary>
/// Decides how many disks are read at once, and stops every read as soon as one disk fails.
/// The default is one disk and one thread at a time: a weak power supply, cable or controller
/// can drop disks when all of them start working together.
/// </summary>
/// <param name="readOn">Letters of the drives whose files may be opened, or null for all. Lets a report be rebuilt without touching a failing disk.</param>
internal sealed class DiskAccess(bool parallel, string? readOn = null)
{
    private DiskFailureException? _failure;

    public bool MayRead(string path) => readOn is null || readOn.Contains(path[0], StringComparison.OrdinalIgnoreCase);

    /// <summary>Workers check this before each read.</summary>
    public bool Stopped => Volatile.Read(ref _failure) is not null;

    public void Run(IEnumerable<DiskJob> jobs)
    {
        IEnumerable<DiskJob[]> batches = parallel
            ? [jobs.ToArray()]
            : jobs.Select(j => new[] { j with { Workers = 1 } });
        foreach (var batch in batches)
        {
            var tasks = batch
                .SelectMany(j => Enumerable.Range(0, j.Workers).Select(_ => Task.Factory.StartNew(
                    j.Work, CancellationToken.None, TaskCreationOptions.LongRunning, TaskScheduler.Default)))
                .ToArray();
            Task.WaitAll(tasks);
            if (_failure is not null)
            {
                throw _failure;
            }
        }
    }

    /// <summary>Stops the run when the error means that the disk is gone, not just that one file is unreadable.</summary>
    /// <param name="error">Win32 error code, or 0 when only the presence of the drive should be checked.</param>
    public void CheckDisk(string path, int error, string detail)
    {
        if (IsDeviceFailure(error) || !Directory.Exists(Path.GetPathRoot(path)))
        {
            Interlocked.CompareExchange(ref _failure, new DiskFailureException(path, detail), null);
        }
    }

    public void CheckDisk(string path, Exception exception)
    {
        const int Win32Facility = unchecked((int)0x80070000);
        var isWin32 = (exception.HResult & unchecked((int)0xFFFF0000)) == Win32Facility;
        CheckDisk(path, isWin32 ? exception.HResult & 0xFFFF : 0, exception.Message);
    }

    internal static bool IsDeviceFailure(int error) => error is
        21        // ERROR_NOT_READY
        or 31     // ERROR_GEN_FAILURE
        or 55     // ERROR_DEV_NOT_EXIST
        or 121    // ERROR_SEM_TIMEOUT
        or 433    // ERROR_NO_SUCH_DEVICE
        or 483    // ERROR_DEVICE_HARDWARE_ERROR
        or 1006   // ERROR_FILE_INVALID: the volume changed under an open file
        or 1117   // ERROR_IO_DEVICE
        or 1167;  // ERROR_DEVICE_NOT_CONNECTED
}

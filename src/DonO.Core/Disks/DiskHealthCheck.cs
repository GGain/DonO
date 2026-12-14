// SPDX-License-Identifier: GPL-3.0-or-later

namespace DonO.Core.Disks;

/// <param name="Days">Length of the period looked at, ending now.</param>
/// <param name="HistoryPath">DonO's own history file; null for the default under %LOCALAPPDATA%\DonO.</param>
/// <param name="Save">Append this reading to the history.</param>
/// <param name="CrystalDiskInfoFolders">CrystalDiskInfo Smart folders to import; null to look in the usual places.</param>
/// <param name="Disks">The disks to check, by drive letter or disk number; null or empty for every disk.</param>
/// <param name="Devices">
/// Device answers read by an elevated helper (DESIGN §B9), or null to read them in this process. The report then counts
/// as elevated: SMART went through pass-through. Everything else (logs, history, analysis) runs here, unelevated.
/// </param>
public sealed record DiskHealthOptions(
    int Days = 30,
    string? HistoryPath = null,
    bool Save = true,
    IReadOnlyList<string>? CrystalDiskInfoFolders = null,
    DiskSelection? Disks = null,
    IReadOnlyList<Native.PhysicalDiskData>? Devices = null);

/// <summary>
/// Reads the disks, the Windows logs and the stored history, then analyzes them. Read-only towards the disks:
/// only device queries are sent. The only write is one line per disk to DonO's own history (DESIGN I-12).
/// </summary>
public static class DiskHealthCheck
{
    /// <param name="cancellationToken">Checked between the steps. A check cancelled before the end saves nothing.</param>
    public static DiskHealthReport Run(DiskHealthOptions options, CancellationToken cancellationToken = default)
    {
        var now = DateTimeOffset.Now;
        var since = now - TimeSpan.FromDays(options.Days);
        var elevated = options.Devices is not null || Environment.IsPrivilegedProcess;

        // Only the chosen disks are asked for SMART. The others stay in the analysis with their identity, so that their errors
        // in the logs are not taken for those of an unknown disk, then are left out of the report.
        var selection = options.Disks ?? DiskSelection.None;
        var pools = StoragePool.Read();
        var all = DiskInventory.Read(elevated, selection, options.Devices, pools);

        // A chosen virtual disk of Storage Spaces brings the disks of its pool: its health is theirs.
        var shown = StoragePool.WithMembers(selection, pools, n => all.FirstOrDefault(d => d.Number == n)?.Volumes.Select(v => v.Letter) ?? []);
        var disks = selection.IsEmpty ? all : [.. all.Where(shown.Includes)];
        cancellationToken.ThrowIfCancellationRequested();
        var log = DiskEventLog.Read(since);
        cancellationToken.ThrowIfCancellationRequested();

        // A history that cannot be read or written never stops the check, and is never replaced by another file.
        var store = new DiskHistoryStore(options.HistoryPath ?? DiskHistoryStore.DefaultPath);
        var own = store.TryLoad(out var readProblem);
        var imported = CrystalDiskInfoHistory.Load(
            options.CrystalDiskInfoFolders ?? [.. CrystalDiskInfoHistory.DefaultFolders()], disks.Select(d => d.Serial));

        var report = DiskHealthAnalyzer.Analyze(now, since, all, log, [.. own, .. imported], elevated, pools);
        FileProblem? writeProblem = null;
        cancellationToken.ThrowIfCancellationRequested();
        if (options.Save)
        {
            var readings = disks.Where(d => d.Counters is not null && d.Serial.Length > 0)
                .Select(d => new DiskSnapshot(now, d.Serial, DiskSnapshot.DonOSource, d.Counters!));
            writeProblem = readProblem ?? store.TryAppend(DiskHistoryStore.Worth(own, readings));
        }

        return report with
        {
            Disks = selection.IsEmpty ? report.Disks : [.. report.Disks.Where(h => shown.Includes(h.Disk))],
            Pools = selection.IsEmpty ? report.Pools
                : [.. report.Pools.Where(p => p.Pool.SpaceNumbers.Concat(p.Pool.MemberNumbers).Any(n => disks.Any(d => d.Number == n)))],
            Selection = selection,
            NotFound = selection.Missing(all),
            HistoryPath = store.Path,
            HistoryReadProblem = readProblem,
            HistoryWriteProblem = writeProblem,
        };
    }
}

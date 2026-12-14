// SPDX-License-Identifier: GPL-3.0-or-later

using DonO.Native;

namespace DonO.Core.Disks;

/// <summary>HealthStatus of the Storage Management API (MSFT_StoragePool, MSFT_VirtualDisk, MSFT_PhysicalDisk).</summary>
public enum PoolHealth
{
    /// <summary>All disks present and healthy.</summary>
    Healthy = 0,

    /// <summary>Most disks are healthy, but one or more may be failing I/O.</summary>
    Warning = 1,

    /// <summary>Most disks are failed or missing: the pool or virtual disk no longer has data integrity.</summary>
    Unhealthy = 2,

    Unknown = 5,
}

/// <summary>OperationalStatus values of the Storage Management API, as Microsoft documents them for pools and virtual disks.</summary>
public enum PoolStatus
{
    Unknown = 0,
    Other = 1,
    Ok = 2,
    Degraded = 3,
    Stressed = 4,
    PredictiveFailure = 5,
    Error = 6,
    NonRecoverableError = 7,
    Starting = 8,
    Stopping = 9,
    Stopped = 10,

    /// <summary>Being configured, maintained or repaired: a virtual disk regenerating its copies.</summary>
    InService = 11,
    NoContact = 12,
    LostCommunication = 13,
    Aborted = 14,
    Dormant = 15,
    SupportingEntityInError = 16,
    Completed = 17,
    PowerMode = 18,
    Relocating = 19,
    MajorityDisksUnhealthy = 0x8000,
    MinorityDisksUnhealthy = 0x8001,

    /// <summary>The virtual disk has no disk device: its data cannot be reached.</summary>
    Detached = 0xD002,

    /// <summary>Not enough redundancy left to repair or regenerate the data.</summary>
    Incomplete = 0xD003,
}

/// <summary>Why a virtual disk is detached (MSFT_VirtualDisk.DetachedReason).</summary>
public enum SpaceDetachedReason
{
    Unknown = 0,
    None = 1,

    /// <summary>Taken offline by an administrator, or set to attach by hand: not a failure.</summary>
    ByPolicy = 2,
    MajorityDisksUnhealthy = 3,

    /// <summary>Not enough disks to read it.</summary>
    Incomplete = 4,
}

/// <summary>Why a pool is read-only (MSFT_StoragePool.ReadOnlyReason).</summary>
public enum PoolReadOnlyReason
{
    Unknown = 0,
    None = 1,
    ByPolicy = 2,

    /// <summary>Most disks of the pool failed or are missing: the pool lost its quorum.</summary>
    MajorityDisksUnhealthy = 3,
}

/// <summary>What a disk of a pool is used for (MSFT_PhysicalDisk.Usage).</summary>
public enum PoolDiskUsage
{
    Unknown = 0,
    AutoSelect = 1,
    ManualSelect = 2,
    HotSpare = 3,

    /// <summary>No new data goes there, and its data moves away when the virtual disks are repaired.</summary>
    Retired = 4,
    Journal = 5,
}

/// <summary>A disk of a pool.</summary>
/// <param name="Number">Windows disk number, or null when Windows has lost the disk.</param>
/// <param name="AllocatedBytes">What the pool has placed on it.</param>
public sealed record PoolMember(
    int? Number,
    string Name,
    string Serial,
    PoolDiskUsage Usage,
    PoolHealth Health,
    IReadOnlyList<PoolStatus> Status,
    long SizeBytes,
    long AllocatedBytes)
{
    /// <summary>Windows no longer reaches the disk: it is out of the machine, unplugged, or dead.</summary>
    public bool IsMissing => Number is null || Status.Contains(PoolStatus.NoContact) || Status.Contains(PoolStatus.LostCommunication);

    /// <summary>The disk holds data of the virtual disks: neither retired nor kept apart as a spare or a journal.</summary>
    public bool HoldsData => Usage is not (PoolDiskUsage.Retired or PoolDiskUsage.HotSpare or PoolDiskUsage.Journal);
}

/// <summary>A virtual disk (storage space) made from a pool.</summary>
/// <param name="DiskNumbers">The Windows disks it shows up as; none when detached.</param>
/// <param name="Resiliency">Simple, Mirror or Parity.</param>
/// <param name="Copies">Complete copies of the data: 2 for a two-way mirror.</param>
/// <param name="Redundancy">Disks that can fail without losing data.</param>
/// <param name="Columns">Disks one stripe of data is spread over.</param>
/// <param name="IsThin">Pool space is taken as data is written, so the pool can run out of room before the virtual disk is full.</param>
/// <param name="DetachedReason">Why it is detached, when <see cref="PoolStatus.Detached"/> is in its status.</param>
/// <param name="FootprintBytes">Pool space it takes, copies included.</param>
public sealed record PoolSpace(
    string Name,
    IReadOnlyList<int> DiskNumbers,
    string Resiliency,
    int Copies,
    int Redundancy,
    int Columns,
    bool IsThin,
    PoolHealth Health,
    IReadOnlyList<PoolStatus> Status,
    SpaceDetachedReason DetachedReason,
    long SizeBytes,
    long FootprintBytes,
    long AllocatedBytes);

/// <summary>A Storage Spaces pool: disks joined by Windows, and the virtual disks made from them (docs/disks/DISK-HEALTH.md §10).</summary>
/// <param name="AlertPercent">How full the pool may get before Windows warns that thin virtual disks may run out of room.</param>
public sealed record StoragePool(
    string Name,
    PoolHealth Health,
    IReadOnlyList<PoolStatus> Status,
    bool IsReadOnly,
    PoolReadOnlyReason ReadOnlyReason,
    long SizeBytes,
    long AllocatedBytes,
    int AlertPercent,
    IReadOnlyList<PoolMember> Members,
    IReadOnlyList<PoolSpace> Spaces)
{
    /// <summary>The documented default of ThinProvisioningAlertThresholds (Set-StoragePool), for a pool that reports none.</summary>
    public const int DefaultAlertPercent = 70;

    public IEnumerable<int> MemberNumbers => Members.Select(m => m.Number).OfType<int>();

    public IEnumerable<int> SpaceNumbers => Spaces.SelectMany(s => s.DiskNumbers);

    /// <summary>The pools made on this machine; empty when there is none, null when Windows could not be asked.</summary>
    public static IReadOnlyList<StoragePool>? Read() => StoragePoolReader.ReadAll()?.Select(From).ToList();

    public static StoragePool From(StoragePoolData data) => new(
        data.Name,
        HealthOf(data.Health),
        [.. data.Status.Select(s => (PoolStatus)s)],
        data.IsReadOnly,
        Enum.IsDefined((PoolReadOnlyReason)data.ReadOnlyReason) ? (PoolReadOnlyReason)data.ReadOnlyReason : PoolReadOnlyReason.Unknown,
        data.SizeBytes,
        data.AllocatedBytes,
        data.AlertThresholds.Where(p => p is > 0 and <= 100).DefaultIfEmpty(DefaultAlertPercent).Min(),
        [.. data.Disks.Select(d => new PoolMember(
            int.TryParse(d.DeviceId, out var number) && number >= 0 ? number : null,
            d.Name,
            d.Serial,
            Enum.IsDefined((PoolDiskUsage)d.Usage) ? (PoolDiskUsage)d.Usage : PoolDiskUsage.Unknown,
            HealthOf(d.Health),
            [.. d.Status.Select(s => (PoolStatus)s)],
            d.SizeBytes,
            d.AllocatedBytes))
            .OrderBy(m => m.Number ?? int.MaxValue)],
        [.. data.Spaces.Select(s => new PoolSpace(
            s.Name,
            s.DiskNumbers,
            s.Resiliency,
            s.Copies,
            s.Redundancy,
            s.Columns,
            s.Provisioning == 1,
            HealthOf(s.Health),
            [.. s.Status.Select(x => (PoolStatus)x)],
            (SpaceDetachedReason)s.DetachedReason,
            s.SizeBytes,
            s.FootprintBytes,
            s.AllocatedBytes))]);

    /// <summary>
    /// The selection, plus the disks of every pool one of whose virtual disks it names: a virtual disk is only as sound
    /// as the disks under it, so their SMART is read too.
    /// </summary>
    public static DiskSelection WithMembers(DiskSelection selection, IReadOnlyList<StoragePool>? pools, Func<int, IEnumerable<string>> lettersOf)
    {
        if (selection.IsEmpty || pools is null)
        {
            return selection;
        }

        var members = pools.Where(p => p.SpaceNumbers.Any(n => selection.Includes(n, lettersOf(n)))).SelectMany(p => p.MemberNumbers);
        var numbers = selection.Numbers.Concat(members).Distinct().Order().ToList();
        return numbers.Count == selection.Numbers.Count ? selection : selection with { Numbers = numbers };
    }

    private static PoolHealth HealthOf(int code) => Enum.IsDefined((PoolHealth)code) ? (PoolHealth)code : PoolHealth.Unknown;
}

/// <summary>A pool as the report shows it: its level, and the findings about it and its virtual disks.</summary>
public sealed record PoolHealthReport(StoragePool Pool, HealthLevel Level, IReadOnlyList<DiskFinding> Findings);

/// <summary>
/// Judges a pool from what Windows reports about it and from DonO's own check of each of its disks
/// (docs/disks/DISK-HEALTH.md §10). Pure: the pool and the disks' results are passed in.
/// </summary>
public static class StoragePoolAnalyzer
{
    /// <summary>The findings about the pool as a whole, then those about each of its virtual disks.</summary>
    public static (IReadOnlyList<DiskFinding> Pool, IReadOnlyDictionary<PoolSpace, IReadOnlyList<DiskFinding>> Spaces) Analyze(
        StoragePool pool, IReadOnlyList<DiskHealth> disks)
    {
        var findings = new List<DiskFinding>();
        var unhealthy = pool.Health == PoolHealth.Unhealthy || pool.Status.Contains(PoolStatus.MajorityDisksUnhealthy)
            || (pool.IsReadOnly && pool.ReadOnlyReason == PoolReadOnlyReason.MajorityDisksUnhealthy);
        if (unhealthy || pool.Health == PoolHealth.Warning)
        {
            findings.Add(new DiskFinding(FindingCode.PoolUnhealthy, unhealthy ? Severity.Critical : Severity.Warning) { Detail = pool.Name });
        }

        var missing = pool.Members.Where(m => m.IsMissing).ToList();
        if (missing.Count > 0)
        {
            findings.Add(new DiskFinding(FindingCode.PoolMemberMissing, Severity.Critical)
            {
                Count = missing.Count,
                Detail = string.Join(", ", missing.Select(m => m.Serial.Length > 0 ? $"{m.Name} ({m.Serial})" : m.Name)),
            });
        }

        foreach (var member in pool.Members.Where(m => !m.IsMissing))
        {
            var own = disks.FirstOrDefault(h => h.Disk.Number == member.Number)?.Level ?? HealthLevel.Good;
            var windows = member.Health == PoolHealth.Unhealthy || member.Status.Contains(PoolStatus.PredictiveFailure) ? HealthLevel.Critical
                : member.Health == PoolHealth.Warning ? HealthLevel.Warning
                : HealthLevel.Good;
            var level = (HealthLevel)Math.Max((int)own, (int)windows);
            if (level != HealthLevel.Good)
            {
                findings.Add(new DiskFinding(FindingCode.PoolMemberFailing, level == HealthLevel.Critical ? Severity.Critical : Severity.Warning)
                {
                    Disk = member.Number,
                    Detail = windows == HealthLevel.Good ? null : string.Join(", ", [member.Health.ToString(), .. member.Status.Where(s => s != PoolStatus.Ok).Select(StatusName)]),
                });
            }

            if (member.Usage == PoolDiskUsage.Retired)
            {
                findings.Add(new DiskFinding(FindingCode.PoolMemberRetired, Severity.Warning) { Disk = member.Number });
            }
        }

        if (pool.Spaces.Any(s => s.IsThin) && pool.SizeBytes > 0 && pool.AllocatedBytes * 100 / pool.SizeBytes >= pool.AlertPercent)
        {
            findings.Add(new DiskFinding(FindingCode.PoolFilling, Severity.Warning)
            {
                After = pool.AllocatedBytes * 100 / pool.SizeBytes,
                Expected = pool.AlertPercent,
            });
        }

        if (missing.Count == 0 && pool.Spaces.Any(s => s.Redundancy > 0))
        {
            findings.AddRange(new[] { TooFewDisks(pool), NoRepairRoom(pool) }.OfType<DiskFinding>());
        }

        var spaces = pool.Spaces.ToDictionary(s => s, s => (IReadOnlyList<DiskFinding>)[.. Space(s)]);
        return (findings, spaces);
    }

    /// <summary>
    /// Disks a stripe of the virtual disk is spread over: every column of every copy on a disk of its own (Mirror), or
    /// every column, parity included (Parity). Windows can only regenerate a lost part on a disk that holds no other part
    /// of the same stripe. Without a column count, a parity space takes Microsoft's least: 3 columns, 7 with dual parity.
    /// </summary>
    public static int StripeWidth(PoolSpace space) => space.Resiliency == "Parity"
        ? (space.Columns > 0 ? space.Columns : space.Redundancy >= 2 ? 7 : 3)
        : Math.Max(space.Columns, 1) * Math.Max(space.Copies, 1);

    /// <summary>
    /// After one disk fails, fewer disks are left than a stripe needs: Windows cannot regenerate the lost copies until a
    /// disk is added, however much room is free. How the pool was built, not a fault: Info. Count = disks left,
    /// Expected = disks a stripe needs, Detail = the virtual disk.
    /// </summary>
    private static DiskFinding? TooFewDisks(StoragePool pool)
    {
        var left = pool.Members.Count(m => m.HoldsData || m.Usage == PoolDiskUsage.HotSpare) - 1;
        return pool.Spaces.Where(s => s.Redundancy > 0 && StripeWidth(s) > left)
            .Select(s => new DiskFinding(FindingCode.PoolTooFewDisks, Severity.Info) { Detail = s.Name, Count = left, Expected = StripeWidth(s) })
            .FirstOrDefault();
    }

    /// <summary>
    /// If the fullest disk failed, the others would not have room for what it holds: Windows could not regenerate the
    /// lost copies until a disk is added. Before = what it holds, After = room on the others.
    /// </summary>
    private static DiskFinding? NoRepairRoom(StoragePool pool)
    {
        var data = pool.Members.Where(m => m.HoldsData || m.Usage == PoolDiskUsage.HotSpare).ToList();
        return data.Where(m => m.HoldsData)
            .Select(m => (Member: m, Need: m.AllocatedBytes, Room: data.Where(o => o != m).Sum(o => Math.Max(0, o.SizeBytes - o.AllocatedBytes))))
            .Where(x => x.Need > x.Room)
            .OrderByDescending(x => x.Need - x.Room)
            .Select(x => new DiskFinding(FindingCode.PoolNoRepairRoom, Severity.Warning) { Disk = x.Member.Number, Before = x.Need, After = x.Room })
            .FirstOrDefault();
    }

    /// <summary>The name of a status, or its code in hexadecimal when DonO does not know it.</summary>
    public static string StatusName(PoolStatus status) => Enum.IsDefined(status) ? status.ToString() : $"0x{(int)status:X4}";

    private static IEnumerable<DiskFinding> Space(PoolSpace space)
    {
        // Detached by an administrator, or set to attach by hand, the data is unreachable but nothing failed. A reason
        // outside Microsoft's list (its troubleshooting page also names a timeout) is taken the same way; Unknown, and
        // None while detached, are taken as a failure.
        var offline = space.Status.Contains(PoolStatus.Detached)
            && space.DetachedReason is not (SpaceDetachedReason.Unknown or SpaceDetachedReason.None or SpaceDetachedReason.MajorityDisksUnhealthy or SpaceDetachedReason.Incomplete);
        if (space.Health == PoolHealth.Unhealthy || (space.Status.Contains(PoolStatus.Detached) && !offline))
        {
            yield return new DiskFinding(FindingCode.SpaceFailed, Severity.Critical) { Detail = space.Name };
        }
        else if (offline)
        {
            yield return new DiskFinding(FindingCode.SpaceOffline, Severity.Warning) { Detail = space.Name };
        }
        else if (space.Status.Contains(PoolStatus.Degraded) || space.Status.Contains(PoolStatus.Incomplete)
            || (space.Health == PoolHealth.Warning && !space.Status.Contains(PoolStatus.InService)))
        {
            yield return new DiskFinding(FindingCode.SpaceDegraded, Severity.Critical) { Detail = space.Name };
        }
        else if (space.Status.Contains(PoolStatus.InService))
        {
            yield return new DiskFinding(FindingCode.SpaceRepairing, Severity.Warning) { Detail = space.Name };
        }
    }
}

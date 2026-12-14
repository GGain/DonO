// SPDX-License-Identifier: GPL-3.0-or-later

using System.Globalization;
using DonO.Core.Disks;
using DonO.Native;

namespace DonO.Workflows;

/// <summary>
/// Vietnamese wording of disk findings: what happened, and what it usually means.
/// To move into .resx with the rest of the UI strings (DESIGN §A2).
/// </summary>
public sealed record DiskRule(FindingCode Code, string Title, string Term, string Condition, IReadOnlyList<Severity> Levels);

public static class DiskText
{
    /// <summary>"J:, F:, ổ số 3": the drive letters, then the disk numbers.</summary>
    private static readonly CultureInfo Vietnamese = CultureInfo.GetCultureInfo("vi-VN");

    /// <summary>Said under every result: what the check did and did not touch.</summary>
    public const string ReadOnlyNote = "Chỉ đọc thông tin thiết bị và nhật ký của Windows, không đọc hay ghi dữ liệu trên ổ.";

    /// <summary>The level of a disk in one word or two.</summary>
    public static string Level(HealthLevel level) => level switch
    {
        HealthLevel.Critical => "Nguy hiểm",
        HealthLevel.Warning => "Nên xem lại",
        _ => "Tốt",
    };

    /// <summary>The closing sentence: what to do, after the worst disk.</summary>
    public static string Verdict(DiskHealthReport report) =>
        report.Disks.Select(h => h.Level).DefaultIfEmpty(HealthLevel.Good).Max() switch
        {
            HealthLevel.Critical => "Có ổ đang gặp vấn đề nghiêm trọng. Sao lưu dữ liệu quan trọng của ổ đó sang ổ ổn định trước khi dọn hay chuyển dữ liệu.",
            HealthLevel.Warning => "Có ổ cần theo dõi. Nên sao lưu dữ liệu quan trọng.",
            _ => report.Selection.IsEmpty ? "Không thấy dấu hiệu bất thường." : "Không thấy dấu hiệu bất thường ở các ổ đã chọn.",
        };

    /// <summary>"HDD (card SAS)", "NVMe", "SSD (USB)".</summary>
    public static string Kind(DiskReading disk)
    {
        var kind = disk.Kind switch
        {
            DiskKind.HardDisk => "HDD",
            DiskKind.Ssd => "SSD",
            DiskKind.Nvme => "NVMe",
            DiskKind.Virtual when disk.Bus == StorageBus.Spaces => "Ổ ảo Storage Spaces",
            DiskKind.Virtual => "Ổ ảo",
            _ => "?",
        };
        var bus = disk.Bus switch
        {
            StorageBus.Sas => " (card SAS)",
            StorageBus.Raid => " (card RAID)",
            StorageBus.Usb => " (USB)",
            _ => string.Empty,
        };
        return kind + bus;
    }

    /// <summary>The size of a disk as sold: decimal GB, or TB from 1 TB on.</summary>
    public static string Size(long bytes) => bytes switch
    {
        <= 0 => "–",
        >= 1_000_000_000_000 => $"{(bytes / 1e12).ToString("0.#", Vietnamese)} TB",
        _ => $"{(bytes / 1e9).ToString("0", Vietnamese)} GB",
    };

    public static string Names(DiskSelection selection) =>
        string.Join(", ", selection.Letters.Select(l => $"{l}:").Concat(selection.Numbers.Select(n => $"ổ số {n}")));

    public static string Describe(DiskFinding f) => f.Code switch
    {
        FindingCode.Disconnected =>
            $"Ổ bị mất kết nối {f.Count} lần trong lúc máy đang chạy ({Moments(f.Times)}). Thường do dây nguồn, bộ chia nguồn, " +
            "đầu cắm hoặc cáp dữ liệu. Lúc mất kết nối, dữ liệu đang ghi dở sẽ mất: chưa nên chép hay ghi dữ liệu quan trọng lên ổ này.",
        FindingCode.PowerCycledAlone =>
            $"Ổ tự tắt rồi bật lại {f.Count} lần: bộ đếm bật/tắt của ổ tăng {f.After} lần từ {When(f.Since)} đến {When(f.Until)}, " +
            $"trong khi máy chỉ khởi động (kể cả khởi động lại) hoặc thức dậy {f.Expected} lần. Ổ đang bị mất điện chập chờn.",
        FindingCode.PowerCycledAtRestart => EveryRestart(f)
            ? $"Cả {f.Expected} lần máy khởi động lại xét được từ {When(f.Since)} đến {When(f.Until)}, bộ đếm bật/tắt của ổ đều tăng: máy này ngắt điện ổ " +
              "mỗi khi khởi động lại (thường do BIOS hoặc hộp ổ USB). Đây là cách máy hoạt động, không phải lỗi của ổ."
            : $"Bộ đếm bật/tắt của ổ tăng thêm {f.Count} lần mà chỉ khớp nếu ổ mất điện lúc máy khởi động lại " +
              $"(trong {f.Expected} lần máy khởi động lại xét được, từ {When(f.Since)} đến {When(f.Until)}). Thường khởi động lại không ngắt điện ổ" +
              (f.Count < f.Expected
                  ? $", và {f.Expected - f.Count} lần khởi động lại khác cũng không làm bộ đếm tăng, nên nhiều khả năng ổ đã tự mất điện."
                  : ", nên có thể ổ đã tự mất điện.") +
              " Theo dõi thêm; nếu lặp lại thì kiểm tra dây nguồn và đầu cắm của ổ.",
        FindingCode.PredictsFailure => "Ổ tự báo sắp hỏng (SMART). Sao lưu dữ liệu ngay.",
        FindingCode.AttributeFailing => $"Chỉ số SMART {f.Detail} đã chạm ngưỡng hỏng của hãng. Sao lưu dữ liệu ngay.",
        FindingCode.SectorsGrowing =>
            $"{SectorName(f.Detail)} tăng từ {f.Before} (lần đọc {When(f.Since)}) lên {f.After} (lần đọc {When(f.Until)}). " +
            "Bề mặt đĩa đang xấu đi: sao lưu sớm dữ liệu quan trọng trên ổ này.",
        FindingCode.SectorsPresent => $"{SectorName(f.Detail)}: {f.After}. Chưa thấy tăng thêm, nhưng nên theo dõi.",
        FindingCode.CrcErrorsGrowing =>
            $"Lỗi truyền dữ liệu (CRC) tăng từ {f.Before} lên {f.After} (lần đọc {When(f.Until)}): thường do cáp dữ liệu hoặc cổng cắm lỏng, không phải do mặt đĩa.",
        FindingCode.PowerLossGrowing =>
            $"Ổ bị ngắt điện đột ngột {f.Count} lần từ {When(f.Since)}, nhiều hơn số lần cả máy bị tắt đột ngột.",
        FindingCode.IoErrors => $"{IoName(f.Detail)} {f.Count} lần, gần nhất {When(f.Until)}.",
        FindingCode.DataLost =>
            $"Windows không ghi được dữ liệu xuống ổ {f.Count} lần (phần dữ liệu đó đã mất), gần nhất {When(f.Until)}. Kiểm tra lại các file đang làm việc lúc đó.",
        FindingCode.FileSystemDamaged =>
            $"Cấu trúc thư mục{(string.IsNullOrEmpty(f.Detail) ? string.Empty : " trên " + f.Detail)} bị lỗi hoặc phải tự sửa {f.Count} lần, gần nhất {When(f.Until)}. " +
            "Nên chạy chkdsk sau khi đã xử lý xong nguồn điện và cáp.",
        FindingCode.HighTemperature => $"Nhiệt độ {f.After}°C, cao hơn mức nên dùng. Kiểm tra quạt và luồng gió quanh ổ.",
        FindingCode.NvmeCriticalWarning => $"Ổ NVMe báo cảnh báo nghiêm trọng (mã {f.Count}). Sao lưu dữ liệu ngay.",
        FindingCode.NvmeWearing => $"Ổ đã dùng {f.After}% tuổi thọ ghi theo hãng.",
        FindingCode.NvmeMediaErrors => f.Before is { } before
            ? $"Lỗi toàn vẹn dữ liệu (media errors) tăng từ {before} lên {f.After}."
            : $"Ổ đã ghi nhận {f.After} lỗi toàn vẹn dữ liệu (media errors) từ trước tới nay. Nếu con số này tăng thêm thì nên thay ổ.",
        FindingCode.SmartNeedsElevation =>
            "Chưa đọc được SMART: ổ nằm sau card SAS/RAID hoặc bộ chuyển USB. Chạy dono-cli trong cửa sổ quyền quản trị để đọc.",
        FindingCode.UsingCrystalDiskInfo => $"Số liệu SMART lấy từ lịch sử CrystalDiskInfo, lần đọc gần nhất {When(f.Until)}.",
        FindingCode.ControllerResets =>
            $"Card điều khiển ổ đĩa ({f.Detail}) phải khởi động lại kết nối {f.Count} lần, gần nhất {When(f.Until)}.",
        FindingCode.UnexpectedShutdowns => $"Máy bị tắt đột ngột {f.Count} lần (mất điện, treo hoặc bấm nút nguồn), gần nhất {When(f.Until)}.",
        FindingCode.UnknownDiskErrors =>
            $"Có {f.Count} lỗi trên ổ số {f.Detail} mà hiện không còn ổ nào mang số đó (có thể ổ đã được tháo ra), gần nhất {When(f.Until)}.",
        FindingCode.ShortLog => $"Nhật ký của Windows chỉ còn từ {When(f.Since)}: lỗi trước đó không còn để xét.",
        FindingCode.NoHistory =>
            "Đây là lần đọc đầu tiên. Bộ đếm bật/tắt và sector hỏng cần ít nhất hai lần đọc mới so được: chạy lại sau vài ngày.",
        FindingCode.PoolUnhealthy => f.Severity == Severity.Critical
            ? $"Windows báo nhóm ổ \"{f.Detail}\" không còn toàn vẹn dữ liệu: phần lớn ổ trong nhóm đã hỏng hoặc mất. Đừng format hay tạo lại nhóm; " +
              "cắm lại các ổ của nhóm, rồi sao lưu những gì còn đọc được."
            : $"Windows báo nhóm ổ \"{f.Detail}\" có ổ đang lỗi khi đọc/ghi. Xem tình trạng từng ổ trong nhóm.",
        FindingCode.PoolMemberMissing =>
            $"Windows mất liên lạc với {f.Count} ổ của nhóm: {f.Detail}. Dữ liệu chỉ còn trên các ổ còn lại; nếu thêm một ổ nữa hỏng thì có thể mất dữ liệu. " +
            "Kiểm tra dây nguồn và cáp rồi cắm lại ổ; nếu ổ không về được thì thay ổ mới, rồi sửa ổ ảo (Repair-VirtualDisk) để Windows dựng lại bản sao.",
        FindingCode.PoolMemberFailing =>
            $"Ổ số {f.Disk} trong nhóm đang ở mức {(f.Severity == Severity.Critical ? "Nguy hiểm" : "Nên xem lại")}" +
            (f.Detail is null ? " theo kiểm tra của Dọn Ổ" : $" (Windows báo: {f.Detail})") +
            ". Dữ liệu của ổ ảo nằm một phần trên ổ này" +
            (f.Severity == Severity.Critical
                ? ": sao lưu dữ liệu quan trọng của ổ ảo và chuẩn bị thay ổ."
                : $": theo dõi thêm, xem chi tiết ổ số {f.Disk}."),
        FindingCode.PoolMemberRetired =>
            $"Ổ số {f.Disk} của nhóm đang ở trạng thái Retired (chờ thay): Windows không ghi dữ liệu mới lên ổ này và sẽ chuyển dữ liệu của nó sang ổ khác khi sửa ổ ảo. " +
            "Thay ổ rồi gỡ nó khỏi nhóm.",
        FindingCode.PoolFilling =>
            $"Nhóm ổ đã dùng {f.After} % dung lượng, chạm ngưỡng cảnh báo {f.Expected} % của Windows. Ổ ảo kiểu Thin lấy thêm chỗ của nhóm khi ghi dữ liệu; " +
            "khi nhóm hết chỗ, Windows đưa ổ ảo offline để giữ an toàn dữ liệu đã có, cho tới khi thêm ổ vào nhóm.",
        FindingCode.PoolNoRepairRoom =>
            $"Nếu ổ số {f.Disk} hỏng, các ổ còn lại chỉ có {Size(f.After ?? 0)} trống, không đủ cho {Size(f.Before ?? 0)} dữ liệu ổ đó đang giữ: " +
            "Windows không tự dựng lại được bản sao cho tới khi lắp thêm ổ. Nên để trống trong nhóm ít nhất bằng dung lượng một ổ, hoặc thêm ổ.",
        FindingCode.PoolTooFewDisks =>
            $"Ổ ảo \"{f.Detail}\" trải mỗi dải dữ liệu trên {f.Expected} ổ khác nhau, mà nhóm chỉ còn {f.Count} ổ nếu một ổ hỏng: " +
            "khi đó Windows không tự dựng lại được bản sao, dù còn chỗ trống, cho tới khi lắp ổ thay. Dữ liệu vẫn đọc được, nhưng thiếu bản sao suốt thời gian đó; " +
            "nên có sẵn ổ thay, hoặc thêm một ổ vào nhóm.",
        FindingCode.SpaceFailed =>
            $"Ổ ảo \"{f.Detail}\" không truy cập được hoặc không còn toàn vẹn dữ liệu (Windows báo Unhealthy, hoặc Detached vì thiếu ổ). " +
            "Đừng format hay khởi tạo lại ổ; cắm lại các ổ của nhóm rồi kiểm tra lại.",
        FindingCode.SpaceDegraded =>
            $"Ổ ảo \"{f.Detail}\" đang thiếu bản sao (Windows báo Degraded hoặc Incomplete): một ổ của nhóm đã hỏng hoặc mất. " +
            "Lúc này nếu thêm một ổ nữa hỏng thì có thể mất dữ liệu. Sao lưu dữ liệu quan trọng, cắm lại hoặc thay ổ hỏng, rồi sửa ổ ảo (Repair-VirtualDisk).",
        FindingCode.SpaceOffline =>
            $"Ổ ảo \"{f.Detail}\" đang tách khỏi Windows (Detached) do cài đặt: quản trị viên đã tắt nó, đặt nó chỉ gắn khi gọi, hoặc lần gắn quá lâu. " +
            "Dữ liệu chưa truy cập được nhưng không phải do hỏng ổ; gắn lại bằng Connect-VirtualDisk.",
        FindingCode.SpaceRepairing =>
            $"Windows đang sửa ổ ảo \"{f.Detail}\" (dựng lại bản sao). Để máy chạy cho tới khi xong; tránh tắt máy và tránh rút ổ của nhóm.",
        FindingCode.PoolUnread =>
            "Đây là ổ ảo của Storage Spaces nhưng Windows không trả lời thông tin nhóm ổ, nên chưa biết các ổ bên dưới và số bản sao. " +
            "Chạy Get-StoragePool và Get-PhysicalDisk trong PowerShell để xem tình trạng nhóm.",
        _ => f.Code.ToString(),
    };

    /// <summary>A few words naming the finding, for headings and the overview of the HTML report.</summary>
    public static string Title(DiskFinding f) => f.Code switch
    {
        FindingCode.Disconnected => "Mất kết nối",
        FindingCode.PowerCycledAlone => "Tự tắt bật",
        FindingCode.PowerCycledAtRestart => EveryRestart(f) ? "Ổ mất điện mỗi lần khởi động lại" : "Có thể tự tắt bật",
        FindingCode.PredictsFailure => "Ổ tự báo sắp hỏng",
        FindingCode.AttributeFailing => "Chỉ số SMART chạm ngưỡng hỏng",
        FindingCode.SectorsGrowing => f.Detail switch
        {
            nameof(SectorKind.Reallocated) => "Sector đã thay thế tăng",
            nameof(SectorKind.Pending) => "Sector chờ thay thế tăng",
            _ => "Lỗi không sửa được tăng",
        },
        FindingCode.SectorsPresent => f.Detail switch
        {
            nameof(SectorKind.Reallocated) => "Có sector đã thay thế",
            nameof(SectorKind.Pending) => "Có sector chờ thay thế",
            _ => "Có lỗi không sửa được",
        },
        FindingCode.CrcErrorsGrowing => "Lỗi truyền dữ liệu (CRC) tăng",
        FindingCode.PowerLossGrowing => "Mất điện đột ngột",
        FindingCode.IoErrors => f.Detail switch
        {
            nameof(StorageEventKind.NotReady) => "Không phản hồi",
            nameof(StorageEventKind.Retried) => "Phải đọc/ghi lại",
            nameof(StorageEventKind.PagingError) => "Lỗi khi đọc/ghi",
            nameof(StorageEventKind.BadBlock) => "Gặp khối hỏng",
            nameof(StorageEventKind.ControllerError) => "Lỗi bộ điều khiển",
            nameof(StorageEventKind.HardwareFailure) => "Lỗi phần cứng",
            _ => "Lỗi đọc/ghi",
        },
        FindingCode.DataLost => "Mất dữ liệu đang ghi",
        FindingCode.FileSystemDamaged => "Lỗi cấu trúc thư mục",
        FindingCode.HighTemperature => "Nhiệt độ cao",
        FindingCode.NvmeCriticalWarning => "Cảnh báo nghiêm trọng của NVMe",
        FindingCode.NvmeWearing => "Sắp hết tuổi thọ ghi",
        FindingCode.NvmeMediaErrors => "Lỗi toàn vẹn dữ liệu",
        FindingCode.SmartNeedsElevation => "Cần quyền quản trị để đọc SMART",
        FindingCode.UsingCrystalDiskInfo => "Số liệu lấy từ CrystalDiskInfo",
        FindingCode.ControllerResets => "Card điều khiển ổ phải reset",
        FindingCode.UnexpectedShutdowns => "Máy tắt đột ngột",
        FindingCode.UnknownDiskErrors => "Lỗi trên ổ không còn trong máy",
        FindingCode.ShortLog => "Nhật ký Windows không đủ dài",
        FindingCode.NoHistory => "Chưa có lần đọc trước",
        FindingCode.PoolUnhealthy => f.Severity == Severity.Critical ? "Nhóm ổ không còn toàn vẹn" : "Nhóm ổ báo lỗi",
        FindingCode.PoolMemberMissing => "Mất ổ trong nhóm",
        FindingCode.PoolMemberFailing => f.Severity == Severity.Critical ? "Ổ trong nhóm nguy hiểm" : "Ổ trong nhóm nên xem lại",
        FindingCode.PoolMemberRetired => "Ổ trong nhóm chờ thay",
        FindingCode.PoolFilling => "Nhóm ổ sắp hết chỗ",
        FindingCode.PoolNoRepairRoom => "Không đủ chỗ để dựng lại",
        FindingCode.PoolTooFewDisks => "Cần ổ thay để dựng lại",
        FindingCode.SpaceFailed => "Ổ ảo hỏng",
        FindingCode.SpaceDegraded => "Ổ ảo thiếu bản sao",
        FindingCode.SpaceOffline => "Ổ ảo đang tách",
        FindingCode.SpaceRepairing => "Ổ ảo đang dựng lại",
        FindingCode.PoolUnread => "Không đọc được nhóm ổ",
        _ => f.Code.ToString(),
    };

    /// <summary>
    /// Every check DonO makes, with when it fires and at which level: the catalog at the end of the HTML report,
    /// so a reader on any machine sees all the findings that could appear, not only the ones found on theirs.
    /// Same rules as docs/disks/DISK-HEALTH.md §5; a test makes sure no <see cref="FindingCode"/> is left out.
    /// </summary>
    public static IReadOnlyList<DiskRule> Rules { get; } =
    [
        new(FindingCode.Disconnected, "Mất kết nối", "disconnected",
            "Ổ biến mất khỏi Windows rồi xuất hiện lại trong lúc máy chạy (Partition/Diagnostic 1006 với 0 phân vùng, hoặc disk 157). Không tính lần khởi động máy, ổ cắm rút và ổ ảo.",
            [Severity.Critical]),
        new(FindingCode.PowerCycledAlone, "Tự tắt bật", "power-cycled-alone",
            "Bộ đếm bật/tắt của ổ tăng nhiều hơn mọi lần máy khởi động (kể cả khởi động lại) và thức dậy. Nên xem lại khi thừa từ 2 lần, nguy hiểm khi thừa từ 4 lần.",
            [Severity.Warning, Severity.Critical]),
        new(FindingCode.PowerCycledAtRestart, "Có thể tự tắt bật", "power-cycled-at-restart",
            "Bộ đếm tăng nhiều hơn số lần máy bật sau khi tắt hẳn và thức dậy, phần dư không quá số lần khởi động lại (Kernel-Power 109 Reboot). " +
            "Nên xem lại khi dư từ 2 lần mà có lần khởi động lại không làm bộ đếm tăng. Thông tin khi chỉ dư 1 lần, " +
            "hoặc khi lần khởi động lại nào cũng làm bộ đếm tăng (máy này ngắt điện ổ lúc khởi động lại).",
            [Severity.Info, Severity.Warning]),
        new(FindingCode.DataLost, "Mất dữ liệu đang ghi", "data-lost", "Windows không ghi được dữ liệu đang chờ xuống ổ (Ntfs 50, 141).", [Severity.Critical]),
        new(FindingCode.IoErrors, "Lỗi đọc/ghi", "io-errors",
            "Ổ gặp khối hỏng hoặc lỗi phần cứng (disk 7, 154) thì nguy hiểm. Không phản hồi, phải đọc/ghi lại, lỗi khi đọc/ghi, lỗi bộ điều khiển (disk 15, 153, 51, 11) thì nên xem lại. Nhóm theo loại, kèm số lần và lần gần nhất.",
            [Severity.Warning, Severity.Critical]),
        new(FindingCode.FileSystemDamaged, "Lỗi cấu trúc thư mục", "filesystem-damaged",
            "NTFS báo cấu trúc file và thư mục bị lỗi hoặc đã tự sửa (Ntfs 55, 130, 131, 137; Microsoft-Windows-Ntfs 55, 140).",
            [Severity.Warning]),
        new(FindingCode.SectorsGrowing, "Sector hỏng tăng", "reallocated",
            "Sector đã thay thế, chờ thay thế hoặc không sửa được tăng trong khoảng xét thì nguy hiểm; tăng từ trước khoảng xét rồi giữ nguyên thì nên xem lại.",
            [Severity.Warning, Severity.Critical]),
        new(FindingCode.SectorsPresent, "Có sector hỏng", "reallocated",
            "Số sector hỏng lớn hơn 0 nhưng chưa có lần đọc trước để biết có tăng hay không.",
            [Severity.Warning]),
        new(FindingCode.CrcErrorsGrowing, "Lỗi truyền dữ liệu (CRC) tăng", "crc-errors", "Bộ đếm lỗi CRC (SMART C7) tăng giữa hai lần đọc.", [Severity.Warning]),
        new(FindingCode.PowerLossGrowing, "Mất điện đột ngột", "power-off-retracts",
            "Số lần ổ bị cắt điện đột ngột (SMART C0, AE hoặc EB tuỳ dòng ổ theo bộ dữ liệu; unsafe shutdowns của NVMe) tăng hơn số lần cả máy tắt đột ngột, từ 2 lần trở lên. " +
            "Ổ không có bộ đếm này (HGST/WD Ultrastar, Toshiba DT01 dùng C0 để đếm lần nạp/thu đầu đọc) không được xét.",
            [Severity.Warning]),
        new(FindingCode.PredictsFailure, "Ổ tự báo sắp hỏng", "predicts-failure", "Ổ bật cờ dự báo hỏng của SMART.", [Severity.Critical]),
        new(FindingCode.AttributeFailing, "Chỉ số SMART chạm ngưỡng hỏng", "smart-threshold",
            "Giá trị chuẩn hoá của một chỉ số SMART xuống bằng hoặc dưới ngưỡng hỏng của hãng. Cần quyền quản trị để đọc ngưỡng.",
            [Severity.Critical]),
        new(FindingCode.NvmeCriticalWarning, "Cảnh báo nghiêm trọng của NVMe", "nvme-critical-warning", "Byte cảnh báo nghiêm trọng trong NVMe health log khác 0.", [Severity.Critical]),
        new(FindingCode.NvmeWearing, "Sắp hết tuổi thọ ghi", "nvme-percentage-used",
            "Tuổi thọ đã dùng của ổ NVMe từ 90 % (nên xem lại), từ 100 % (nguy hiểm).",
            [Severity.Warning, Severity.Critical]),
        new(FindingCode.NvmeMediaErrors, "Lỗi toàn vẹn dữ liệu", "nvme-media-errors",
            "Ổ NVMe có lỗi toàn vẹn dữ liệu (nên xem lại); con số tăng giữa hai lần đọc (nguy hiểm).",
            [Severity.Warning, Severity.Critical]),
        new(FindingCode.HighTemperature, "Nhiệt độ cao", "temperature",
            "Ổ cứng cơ từ 55 °C (nên xem lại), từ 60 °C (nguy hiểm). SSD và NVMe từ 70 °C, từ 80 °C.",
            [Severity.Warning, Severity.Critical]),
        new(FindingCode.SmartNeedsElevation, "Cần quyền quản trị để đọc SMART", "elevated",
            "Ổ nằm sau card SAS/RAID hoặc bộ chuyển USB, và dono-cli chạy không có quyền quản trị.",
            [Severity.Info]),
        new(FindingCode.UsingCrystalDiskInfo, "Số liệu lấy từ CrystalDiskInfo", "crystaldiskinfo",
            "Không đọc được SMART trực tiếp, nên dùng lần đọc gần nhất trong lịch sử của CrystalDiskInfo.",
            [Severity.Info]),
        new(FindingCode.ControllerResets, "Card điều khiển ổ phải reset", "controller-resets",
            "Driver của card hoặc cổng điều khiển ghi sự kiện 129 (reset kết nối). Nhóm theo card.",
            [Severity.Warning]),
        new(FindingCode.UnexpectedShutdowns, "Máy tắt đột ngột", "unexpected-shutdowns",
            "Kernel-Power 41. Một lần là thông tin, từ hai lần là nên xem lại.",
            [Severity.Info, Severity.Warning]),
        new(FindingCode.UnknownDiskErrors, "Lỗi trên ổ không còn trong máy", "unknown-disk",
            "Lỗi mang số ổ mà không gán được cho ổ nào đang có trong máy.",
            [Severity.Warning]),
        new(FindingCode.ShortLog, "Nhật ký Windows không đủ dài", "system-log", "Nhật ký System bắt đầu sau đầu khoảng xét.", [Severity.Info]),
        new(FindingCode.NoHistory, "Chưa có lần đọc trước", "history",
            "Chưa có lịch sử nào của DonO hay CrystalDiskInfo để so bộ đếm.",
            [Severity.Info]),
        new(FindingCode.SpaceFailed, "Ổ ảo hỏng", "storage-spaces",
            "Windows báo ổ ảo của Storage Spaces là Unhealthy (không còn toàn vẹn dữ liệu), hoặc Detached vì phần lớn ổ hỏng, vì không đủ ổ để đọc, hay không rõ lý do.",
            [Severity.Critical]),
        new(FindingCode.SpaceOffline, "Ổ ảo đang tách", "storage-spaces",
            "Windows báo ổ ảo Detached do cài đặt (By Policy: quản trị viên tắt, hoặc đặt chỉ gắn khi gọi) hay vì gắn quá lâu.",
            [Severity.Warning]),
        new(FindingCode.SpaceDegraded, "Ổ ảo thiếu bản sao", "pool-repair",
            "Windows báo ổ ảo Degraded hoặc Incomplete, hoặc Warning mà không phải vì đang sửa: đã mất một bản sao.",
            [Severity.Critical]),
        new(FindingCode.SpaceRepairing, "Ổ ảo đang dựng lại", "pool-repair", "Windows báo ổ ảo In Service: đang dựng lại bản sao.", [Severity.Warning]),
        new(FindingCode.PoolUnhealthy, "Nhóm ổ báo lỗi", "storage-spaces",
            "Windows báo nhóm ổ Unhealthy, hoặc chỉ đọc vì phần lớn ổ hỏng hay mất (nguy hiểm); hoặc Warning: có ổ hỏng, mất, hay đang lỗi khi đọc/ghi (nên xem lại).",
            [Severity.Warning, Severity.Critical]),
        new(FindingCode.PoolMemberMissing, "Mất ổ trong nhóm", "storage-spaces",
            "Windows mất liên lạc với một ổ của nhóm (Lost Communication, No Contact), hoặc ổ không còn số ổ.",
            [Severity.Critical]),
        new(FindingCode.PoolMemberFailing, "Ổ trong nhóm nguy hiểm", "storage-spaces",
            "Một ổ của nhóm ở mức Nguy hiểm hoặc Nên xem lại theo kiểm tra của DonO, hoặc Windows báo ổ đó Unhealthy, Predictive Failure (nguy hiểm), Warning (nên xem lại). " +
            "Ổ ảo lấy mức của ổ tệ nhất trong nhóm.",
            [Severity.Warning, Severity.Critical]),
        new(FindingCode.PoolMemberRetired, "Ổ trong nhóm chờ thay", "storage-spaces", "Ổ của nhóm có Usage là Retired.", [Severity.Warning]),
        new(FindingCode.PoolFilling, "Nhóm ổ sắp hết chỗ", "thin",
            "Nhóm có ổ ảo kiểu Thin và đã dùng từ ngưỡng cảnh báo của nhóm (ThinProvisioningAlertThresholds, mặc định 70 %) trở lên.",
            [Severity.Warning]),
        new(FindingCode.PoolNoRepairRoom, "Không đủ chỗ để dựng lại", "pool-repair",
            "Ổ ảo có bản sao, nhưng nếu ổ giữ nhiều dữ liệu nhất hỏng thì chỗ trống trên các ổ còn lại của nhóm (kể cả ổ dự phòng) không đủ chứa phần dữ liệu đó.",
            [Severity.Warning]),
        new(FindingCode.PoolTooFewDisks, "Cần ổ thay để dựng lại", "pool-repair",
            "Ổ ảo có bản sao, nhưng nếu một ổ hỏng thì số ổ còn lại ít hơn số ổ một dải dữ liệu cần (Mirror: số cột × số bản sao; Parity: số cột). " +
            "Đây là cách nhóm được tạo, không phải lỗi.",
            [Severity.Info]),
        new(FindingCode.PoolUnread, "Không đọc được nhóm ổ", "storage-spaces",
            "Ổ ảo của Storage Spaces mà Windows không trả lời thông tin nhóm ổ.",
            [Severity.Info]),
    ];

    /// <summary>"Mirror 2 bản sao, chịu được 1 ổ hỏng": how a virtual disk keeps its data.</summary>
    public static string Protection(PoolSpace space) => space.Resiliency switch
    {
        "Simple" => "Simple, không có bản sao: một ổ hỏng là mất dữ liệu của cả ổ ảo",
        "Mirror" => $"Mirror {space.Copies} bản sao, chịu được {space.Redundancy} ổ hỏng",
        var other => $"{other}, chịu được {space.Redundancy} ổ hỏng",
    };

    /// <summary>
    /// One line per pool for the console: its virtual disks with their drive letters and protection, its disks, how full it is.
    /// </summary>
    public static string Pool(PoolHealthReport report, Func<int, string> lettersOf)
    {
        var pool = report.Pool;
        var spaces = string.Join("; ", pool.Spaces.Select(s =>
        {
            var where = string.Join(" ", s.DiskNumbers.Select(lettersOf).Where(l => l.Length > 0));
            return $"{(where.Length > 0 ? where : $"\"{s.Name}\"")} {Size(s.SizeBytes)} ({Protection(s)}, {(s.IsThin ? "Thin" : "Fixed")})";
        }));
        var members = string.Join(", ", pool.Members.Select(m => m.Number is { } n ? n.ToString(CultureInfo.InvariantCulture) : "?"));
        var used = pool.SizeBytes > 0 ? (pool.AllocatedBytes * 100 / pool.SizeBytes).ToString(CultureInfo.InvariantCulture) : "?";
        return $"Nhóm ổ \"{pool.Name}\" (Storage Spaces): {spaces}. Gồm ổ số {members}; đã cấp {Size(pool.AllocatedBytes)} / {Size(pool.SizeBytes)} ({used} %).";
    }

    /// <summary>The entry of the HTML report's glossary that explains the finding.</summary>
    /// <summary>Why DonO does not read an attribute as power loss, although the dataset names it so.</summary>
    public static string PowerLossSetAside(PowerLossSetAside reason, long value, long? other)
    {
        var vi = CultureInfo.GetCultureInfo("vi-VN");
        return reason switch
        {
            Core.Disks.PowerLossSetAside.SameAsLoadCycles => string.Format(vi,
                "Chỉ số này bằng đúng C1 ({0:N0}): ổ dùng nó để đếm lần nạp/thu đầu đọc, không phải số lần mất điện, nên DonO không cảnh báo mất điện theo nó.", other),
            Core.Disks.PowerLossSetAside.MoreThanPowerCycles => string.Format(vi,
                "Chỉ số này ({0:N0}) lớn hơn số lần bật/tắt ({1:N0}), điều không thể xảy ra nếu nó đếm mất điện; DonO không cảnh báo mất điện theo nó.", value, other),
            _ => string.Empty,
        };
    }

    public static string Term(DiskFinding f) => f.Code switch
    {
        FindingCode.Disconnected => "disconnected",
        FindingCode.PowerCycledAlone => "power-cycled-alone",
        FindingCode.PowerCycledAtRestart => "power-cycled-at-restart",
        FindingCode.PredictsFailure => "predicts-failure",
        FindingCode.AttributeFailing => "smart-threshold",
        FindingCode.SectorsGrowing or FindingCode.SectorsPresent => f.Detail switch
        {
            nameof(SectorKind.Reallocated) => "reallocated",
            nameof(SectorKind.Pending) => "pending",
            nameof(SectorKind.OfflineUncorrectable) => "offline-uncorrectable",
            _ => "reported-uncorrectable",
        },
        FindingCode.CrcErrorsGrowing => "crc-errors",
        FindingCode.PowerLossGrowing => "power-off-retracts",
        FindingCode.IoErrors => f.Detail switch
        {
            nameof(StorageEventKind.NotReady) => "not-ready",
            nameof(StorageEventKind.Retried) => "retried",
            nameof(StorageEventKind.BadBlock) => "bad-block",
            nameof(StorageEventKind.ControllerError) => "controller-error",
            nameof(StorageEventKind.HardwareFailure) => "hardware-failure",
            _ => "paging-error",
        },
        FindingCode.DataLost => "data-lost",
        FindingCode.FileSystemDamaged => "filesystem-damaged",
        FindingCode.HighTemperature => "temperature",
        FindingCode.NvmeCriticalWarning => "nvme-critical-warning",
        FindingCode.NvmeWearing => "nvme-percentage-used",
        FindingCode.NvmeMediaErrors => "nvme-media-errors",
        FindingCode.SmartNeedsElevation => "elevated",
        FindingCode.UsingCrystalDiskInfo => "crystaldiskinfo",
        FindingCode.ControllerResets => "controller-resets",
        FindingCode.UnexpectedShutdowns => "unexpected-shutdowns",
        FindingCode.UnknownDiskErrors => "unknown-disk",
        FindingCode.ShortLog => "system-log",
        FindingCode.PoolFilling => "thin",
        FindingCode.PoolNoRepairRoom or FindingCode.PoolTooFewDisks or FindingCode.SpaceDegraded or FindingCode.SpaceRepairing => "pool-repair",
        FindingCode.PoolUnhealthy or FindingCode.PoolMemberMissing or FindingCode.PoolMemberFailing or FindingCode.PoolMemberRetired
            or FindingCode.SpaceFailed or FindingCode.SpaceOffline or FindingCode.PoolUnread => "storage-spaces",
        _ => "history",
    };

    private static string SectorName(string? kind) => kind switch
    {
        nameof(SectorKind.Reallocated) => "Số sector hỏng đã được thay thế",
        nameof(SectorKind.Pending) => "Số sector đọc không được, đang chờ thay thế",
        nameof(SectorKind.OfflineUncorrectable) => "Số sector hỏng không sửa được",
        _ => "Số lỗi đọc không sửa được",
    };

    private static string IoName(string? kind) => kind switch
    {
        nameof(StorageEventKind.Retried) => "Windows phải đọc/ghi lại",
        nameof(StorageEventKind.PagingError) => "Lỗi khi đọc/ghi",
        nameof(StorageEventKind.NotReady) => "Ổ không phản hồi",
        nameof(StorageEventKind.ControllerError) => "Lỗi bộ điều khiển",
        nameof(StorageEventKind.BadBlock) => "Gặp khối hỏng",
        nameof(StorageEventKind.HardwareFailure) => "Đọc/ghi thất bại do phần cứng",
        _ => "Lỗi",
    };

    private static bool EveryRestart(DiskFinding f) => DiskHealthAnalyzer.EveryRestartCutsPower(f);

    private static string When(DateTimeOffset? time) => time is { } value ? Time(value) : "?";

    /// <summary>"14:30 13/12/2026": local time, as every message and report writes it.</summary>
    public static string Time(DateTimeOffset time) => time.ToLocalTime().ToString("HH:mm dd/MM/yyyy", CultureInfo.InvariantCulture);

    /// <summary>Up to five moments, then how many more.</summary>
    private static string Moments(IReadOnlyList<DateTimeOffset> times)
    {
        var shown = string.Join(", ", times.TakeLast(5).Select(Time));
        return times.Count > 5
            ? $"gần nhất: {shown} và {(times.Count - 5).ToString(CultureInfo.InvariantCulture)} lần trước đó"
            : shown;
    }
}

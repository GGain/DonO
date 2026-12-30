// SPDX-License-Identifier: GPL-3.0-or-later

using DonO.App.Infrastructure;

namespace DonO.App.Pages;

/// <summary>One entry of the left navigation: a screen of DESIGN §A5.2, or a disk tool.</summary>
/// <param name="Group">The heading it sits under.</param>
/// <param name="Glyph">A Segoe Fluent Icons / MDL2 glyph.</param>
public sealed record Section(string Group, string Title, string Glyph, object Page)
{
    /// <summary>What a screen reader says for the entry.</summary>
    public override string ToString() => Title;
}

/// <summary>A screen whose work is not built yet: what it will do, so the frame of the app can be read as a whole.</summary>
public sealed record ComingSoonPage(string Title, string Lead, IReadOnlyList<string> Points);

/// <summary>The window: the navigation on the left, the chosen screen on the right.</summary>
public sealed class Shell : Observable
{
    private Section _current;

    /// <param name="listDrives">Lists the drive letters the disk check offers; the drives of this computer when null.</param>
    public Shell(Func<IReadOnlyList<DriveChoice>>? listDrives = null)
    {
        const string clean = "Dọn dẹp", tools = "Ổ đĩa và dữ liệu", keep = "Lưu giữ", app = "Ứng dụng";
        var duplicates = new DupesPage();
        Sections =
        [
            new(clean, "Tổng quan", "\uE80F", new ComingSoonPage(
                "Tổng quan",
                "Một con số: dung lượng có thể giải phóng an toàn, và một nút Dọn an toàn.",
                [
                    "Thanh dung lượng ổ C.",
                    "Giải phóng an toàn ngay · Nên xem lại · Chỉ nên chuyển sang ổ khác · Đang trong khu cách ly.",
                    "Hai nút: Dọn an toàn và Xem chi tiết.",
                ])),
            new(clean, "Chi tiết", "\uE8FD", new ComingSoonPage(
                "Chi tiết",
                "Từng mục có thể dọn, xếp theo Ngành → App → Mục.",
                [
                    "Mỗi mục có huy hiệu An toàn / Nên xem lại / Cần cân nhắc kỹ, dung lượng, và app đang mở hay đã tắt.",
                    "Mở rộng một mục để đọc: Đây là gì? Xóa thì sao? Lấy lại được không?",
                    "Các file lớn nhất và nút Mở thư mục.",
                ])),
            new(clean, "Nâng cao", "\uE9E9", new ComingSoonPage(
                "Nâng cao",
                "Những mục cần cân nhắc kỹ. Không mục nào được chọn sẵn.",
                [
                    "Mục \"Cần cân nhắc kỹ\", nhiều tài khoản trên máy, thư mục dự án.",
                    "Khám phá thư mục lớn chưa nhận diện: Mở trong Explorer, Báo cáo, Tạo rule cục bộ.",
                ])),
            new(clean, "Xác nhận", "\uE73E", new ComingSoonPage(
                "Xác nhận",
                "Xem lại lần cuối trước khi dọn. Không có gì bị xoá trước bước này.",
                [
                    "Danh sách mục và tổng dung lượng.",
                    "Cách xử lý từng nhóm: xoá hẳn, hay đưa vào khu cách ly ở đâu và giữ bao lâu.",
                    "Các app cần tắt, và có cần quyền quản trị không.",
                ])),
            new(clean, "Kết quả", "\uE9D2", new ComingSoonPage(
                "Kết quả",
                "Dung lượng thực sự đã giải phóng sau khi dọn.",
                [
                    "Các mục bị bỏ qua, kèm lý do bằng lời.",
                    "Liên kết tới Lịch sử và Khu cách ly.",
                ])),
            new(tools, "Ổ đĩa", "\uEDA2", new DisksPage(listDrives)),
            new(tools, "Dữ liệu trùng", "\uE8C8", duplicates),
            new(keep, "Khu cách ly & Lịch sử", "\uE81C", new ComingSoonPage(
                "Khu cách ly & Lịch sử",
                "Những gì đã dọn: lấy lại, giữ thêm, hoặc xoá hẳn.",
                [
                    "Khôi phục một mục hoặc cả một lần dọn.",
                    "Gia hạn thời gian giữ trong khu cách ly.",
                    "Xoá hẳn ngay khi chắc chắn không cần nữa.",
                ])),
            new(app, "Cài đặt", "\uE713", new SettingsPage(duplicates)),
        ];
        _current = Sections.First(s => s.Page is DisksPage);
    }

    public IReadOnlyList<Section> Sections { get; }

    public Section Current
    {
        get => _current;
        set => Set(ref _current, value);
    }
}

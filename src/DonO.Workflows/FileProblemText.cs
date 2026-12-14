// SPDX-License-Identifier: GPL-3.0-or-later

using DonO.Core;

namespace DonO.Workflows;

/// <summary>The Vietnamese wording of a <see cref="FileProblem"/>: the cause, the system's message, and what to do.</summary>
public static class FileProblemText
{
    public static string Reason(FileProblem problem) => problem.Kind switch
    {
        FileProblemKind.NoAccess => "không có quyền",
        FileProblemKind.NotFound => "không thấy ổ hoặc thư mục chứa file",
        FileProblemKind.DiskFull => "ổ đầy",
        FileProblemKind.InUse => "file đang bị chương trình khác mở",
        _ => problem.Message,
    };

    /// <summary>The cause without the system's message, which often holds the path: for a page that may be passed on.</summary>
    public static string Cause(FileProblem problem) => problem.Kind == FileProblemKind.Other ? "lỗi khi đọc ghi file" : Reason(problem);

    /// <summary>The system's message when the cause has its own wording, then what to do about it.</summary>
    public static IEnumerable<string> Advice(FileProblem problem)
    {
        if (problem.Kind != FileProblemKind.Other)
        {
            yield return "Chi tiết: " + problem.Message;
        }

        var hint = problem.Kind switch
        {
            FileProblemKind.NoAccess =>
                "Kiểm tra quyền của thư mục, file có bị đặt chỉ đọc không, và Controlled folder access trong Windows Security có chặn Dọn Ổ không.",
            FileProblemKind.NotFound => "Kiểm tra ổ còn cắm và thư mục còn đó.",
            FileProblemKind.DiskFull => "Giải phóng chỗ trống trên ổ rồi chạy lại.",
            FileProblemKind.InUse => "Có thể Dọn Ổ đang chạy ở một cửa sổ khác: đợi nó xong rồi chạy lại.",
            _ => null,
        };
        if (hint is not null)
        {
            yield return hint;
        }
    }
}

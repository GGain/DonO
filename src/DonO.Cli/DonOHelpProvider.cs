// SPDX-License-Identifier: GPL-3.0-or-later

using Spectre.Console;
using Spectre.Console.Cli;
using Spectre.Console.Cli.Help;
using Spectre.Console.Rendering;

namespace DonO.Cli;

/// <summary>
/// The usual help, plus what each command needs to be given: which options are required, which are worth using,
/// and which take a value. The option table alone does not say that.
/// </summary>
internal sealed class DonOHelpProvider(ICommandAppSettings settings) : HelpProvider(settings)
{
    public override IEnumerable<IRenderable> GetDescription(ICommandModel model, ICommandInfo? command)
    {
        foreach (var part in base.GetDescription(model, command))
        {
            yield return part;
        }

        var inputs = command switch
        {
            { Name: DisksCommand.Name, Parent: null } => DisksInputs(),
            { Parent.Name: DupesCommands.Name, Name: "scan" } => DupesInputs(scan: true),
            { Parent.Name: DupesCommands.Name, Name: "report" } => DupesInputs(scan: false),
            { Parent.Name: DupesCommands.Name, Name: "compare" } => CompareInputs(),
            _ => null,
        };
        if (inputs is not null)
        {
            yield return new Markup("[yellow]CẦN NHẬP GÌ:[/]");
            yield return Text.NewLine;
            yield return inputs;
            yield return Text.NewLine;
        }
    }

    public override IEnumerable<IRenderable> GetFooter(ICommandModel model, ICommandInfo? command)
    {
        foreach (var part in base.GetFooter(model, command))
        {
            yield return part;
        }

        if (command is null)
        {
            yield return Text.NewLine;
            yield return new Markup(
                "Tuỳ chọn và cách nhập của từng lệnh: [bold]dono-cli <lệnh> --help[/], ví dụ [bold]dono-cli disks --help[/] " +
                "hoặc [bold]dono-cli dupes scan --help[/].");
            yield return Text.NewLine;
        }
    }

    private static Grid NewGrid() => new Grid()
        .AddColumn(new GridColumn().PadLeft(4).PadRight(2).NoWrap())
        .AddColumn(new GridColumn());

    private static Grid DupesInputs(bool scan)
    {
        var grid = NewGrid();
        void Row(string name, string text) => grid.AddRow(new Markup(name), new Markup(text));

        if (scan)
        {
            Row("[bold][[PATH]][/]", "Không bắt buộc. Ổ hoặc thư mục cần quét, ví dụ [bold]dono-cli dupes scan D:\\ E:\\[/]. Đường dẫn có dấu cách thì đặt trong ngoặc kép. " +
                "Không ghi thì quét [bold]mọi ổ cố định[/] trong máy, lần lượt từng ổ, và bỏ qua ổ đang ở mức nguy hiểm.");
        }
        else
        {
            Row("[bold]Bắt buộc[/]", "Không có, nếu lần quét trước dùng thư mục mặc định. Có dùng --out khi quét thì ghi lại đúng --out đó.");
        }

        Row("[bold]--html <PATH>[/]",
            "Không bắt buộc. Nơi ghi báo cáo. Không ghi thì báo cáo nằm trong thư mục [bold]Documents\\DonO[/], tên kèm thời gian chạy: " +
            "trung-lap_2026-12-13_14-30-05.html, danh sách mọi file trùng trung-lap_2026-12-13_14-30-05.csv và báo cáo ổ o-dia_2026-12-13_14-30-05.html. " +
            "Các lần chạy không ghi đè nhau, nên so được với nhau. Ghi một thư mục thì báo cáo vào thư mục đó, cùng cách đặt tên. " +
            "Ghi một file có đuôi, ví dụ [bold]--html ket-qua.html[/], thì dùng đúng tên đó (cạnh nó là ket-qua.csv và ket-qua_o-dia.html), lần sau ghi đè.");
        Row("[bold]--out <DIR>[/]",
            "Không bắt buộc. Thư mục chỉ mục và bộ nhớ đệm của lần quét. Lần sau dùng lại đúng thư mục này thì không phải đọc lại các file đã so. " +
            "Không ghi thì dùng %LOCALAPPDATA%\\DonO\\dupes.");
        Row("[bold]--disk-history <FILE>[/]",
            "[green]Nên dùng[/] nếu đã chạy [bold]dono-cli disks --history[/]: cùng file đó, để biết ổ nào đang có vấn đề. Chỉ đọc, không ghi thêm.");
        if (!scan)
        {
            Row("[bold]--read-on <DRIVES>[/]",
                "Không bắt buộc. Chỉ mở file trên các ổ này, ví dụ [bold]--read-on DE[/]; ổ khác dùng kết quả đã lưu. Phải kèm [bold]--no-git[/].");
        }

        Row("[bold]--verify[/]", "Không bắt buộc, không cần giá trị. So toàn bộ nội dung trước khi gợi ý. Chậm; ngắt giữa chừng thì lần sau chạy tiếp.");
        Row("[bold]--min-size <SIZE>[/], [bold]--min-folder <SIZE>[/]",
            "Không bắt buộc. Ví dụ [bold]--min-size 500KB[/]. Mặc định 1MB và 10MB.");
        Row("[bold]--no-git[/], [bold]--parallel[/], [bold]--json[/]",
            "Không bắt buộc, không cần giá trị. Bỏ phần git; đọc mọi ổ cùng lúc (chỉ khi nguồn và cáp ổn định); in JSON thay cho bảng.");
        Row("[bold]--read-failing-disks[/]",
            "Không bắt buộc. Mặc định DonO [bold]không đọc[/] ổ đang ở mức nguy hiểm theo kiểm tra ổ. Chỉ thêm khi đã sao lưu ổ đó.");
        Row("[bold]Kết quả[/]",
            "Chỉ là gợi ý: DonO không xoá gì. Mở báo cáo (đường dẫn in ở cuối), xem lại, rồi tự xoá. Trước khi xoá, so từng byte bằng [bold]dono-cli dupes compare[/].");
        return grid;
    }

    private static Grid CompareInputs()
    {
        var grid = NewGrid();
        void Row(string name, string text) => grid.AddRow(new Markup(name), new Markup(text));

        Row("[bold]Bắt buộc[/]", "Hai thư mục, ví dụ [bold]dono-cli dupes compare \"D:\\Anh\" \"E:\\Anh cu\"[/].");
        Row("[bold]--save [[PATH]][/]",
            "Không bắt buộc. Ghi toàn bộ danh sách file chỉ có ở một bên vào file văn bản. Chỉ ghi [bold]--save[/] thì file nằm trong thư mục " +
            "[bold]Documents\\DonO[/], tên kèm thời gian chạy: so-sanh_2026-12-13_14-30-05.txt. Sau --save có thể ghi một thư mục, hoặc một file có đuôi như so-sanh.txt.");
        Row("[bold]--out <DIR>[/]", "Không bắt buộc. Thư mục bộ nhớ đệm của lệnh scan, để không phải đọc lại file đã so.");
        Row("[bold]Mã trả về[/]", "0: hai bên có cùng nội dung. 3: có file chỉ ở một bên, hoặc có file không đọc được.");
        return grid;
    }

    private static Grid DisksInputs()
    {
        var grid = NewGrid();
        void Row(string name, string text) => grid.AddRow(new Markup(name), new Markup(text));

        Row("[bold][[DRIVES]][/]", "Không bắt buộc. Ổ cần kiểm tra: chữ ổ ([bold]J[/] hoặc [bold]J:[/]) hoặc số ổ (cột Số của bảng), ví dụ [bold]dono-cli disks J F 3[/]. " +
            "Không ghi thì kiểm tra mọi ổ. Ổ không được chọn không bị hỏi SMART.");
        Row("[bold]--history <FILE>[/]",
            "[green]Nên dùng.[/] File lưu các lần đọc. Lần sau chạy lại với [bold]đúng file này[/] thì mới so được " +
            "bộ đếm bật/tắt và sector hỏng giữa các lần, nên mỗi máy giữ một file riêng. Chỉ ghi tên file thì file nằm ở thư mục đang đứng. " +
            "Không ghi thì dùng %LOCALAPPDATA%\\DonO\\disks\\history.jsonl.");
        Row("[bold]--html <PATH>[/]",
            "Không bắt buộc. Mỗi lần chạy đều ghi báo cáo xem bằng trình duyệt: tổng quan, biểu đồ, giải thích thuật ngữ. " +
            "Không ghi --html thì báo cáo nằm trong thư mục [bold]Documents\\DonO[/], tên kèm thời gian chạy: o-dia_2026-12-13_14-30-05.html. " +
            "Các lần chạy không ghi đè nhau, nên so được với nhau. Ghi một thư mục thì báo cáo vào thư mục đó, cùng cách đặt tên. " +
            "Ghi một file có đuôi, ví dụ [bold]--html o-dia.html[/], thì ghi đúng file đó, lần sau ghi đè. Thư mục chưa có thì tự tạo.");
        Row("[bold]--no-html[/]",
            "Không bắt buộc, không cần giá trị. Không ghi báo cáo HTML. Với [bold]--json[/], báo cáo chỉ được ghi khi có --html.");
        Row("[bold]--days <N>[/]", "Không bắt buộc. Số ngày gần nhất cần xét, từ 1 đến 3650; không ghi thì 30.");
        Row("[bold]--no-save[/]", "Không bắt buộc, không cần giá trị. Chỉ xem, không ghi lần đọc này vào file lịch sử.");
        Row("[bold]--json[/]", "Không bắt buộc, không cần giá trị. In dữ liệu dạng JSON thay cho bảng, để kịch bản đọc.");
        Row("[bold]<FILE>, <PATH>, <N>[/]",
            "Giá trị phải ghi ngay sau tên tuỳ chọn, ví dụ [bold]--history history.jsonl[/]. Đường dẫn có dấu cách thì đặt trong ngoặc kép.");
        Row("[bold]Quyền quản trị[/]",
            "Không bắt buộc, nhưng có thì mới đọc được SMART của ổ sau card SAS/RAID hoặc bộ chuyển USB.");
        return grid;
    }
}

# Dọn Ổ

**Xem cái gì đang chiếm ổ đĩa của Windows, hiểu nó là gì, rồi dọn an toàn.** Cho Windows 10 và 11.

> 🚧 **Trạng thái:** chưa có bản phát hành. Hai chức năng chỉ đọc đã dùng được: **kiểm tra ổ đĩa** và **tìm dữ liệu trùng**. Phần dọn dẹp theo ứng dụng đang được thiết kế.

## Dọn Ổ giải quyết việc gì

Ổ C đầy dần vì các ứng dụng tạo ra file tạm, cache, bản cập nhật, bản sao lưu và dữ liệu dự án. Người dùng không biết cái gì xoá được, cái gì không. Dọn Ổ hướng tới bốn việc:

1. **Cho thấy cái gì đang chiếm ổ**, theo từng ứng dụng: trình duyệt, Zalo, Telegram, CapCut, Adobe, 3ds Max, VS Code, Docker, Windows Update…
2. **Giải thích từng mục** bằng lời dễ hiểu: *Đây là gì? Xoá thì sao? Lấy lại được không?*
3. **Dọn an toàn**: chỉ chọn sẵn những gì chắc chắn tự tạo lại được. Mục cần cân nhắc thì để riêng, và có thể đưa vào khu cách ly để lấy lại sau.
4. **Mở rộng bằng rule**: thêm một phần mềm mới chỉ cần một file JSON, nên ai cũng đóng góp được.

Dọn Ổ không phải antivirus, không "tăng tốc máy", không dọn Registry và không sửa ổ đĩa.

## Hiện có và sắp có

| Chức năng | Dòng lệnh | Cửa sổ `DonO.exe` | Trạng thái |
|---|---|---|---|
| Kiểm tra ổ đĩa: SMART, lỗi trong nhật ký Windows, ổ mất kết nối hay tự tắt bật | `dono-cli disks` | Ổ đĩa | Dùng được |
| Tìm file, thư mục, bản clone git bị trùng, gợi ý bản nên giữ | `dono-cli dupes` | Dữ liệu trùng | Dùng được |
| Liệt kê ứng dụng và thư mục của chúng đang chiếm ổ | `dono-cli apps` | Ứng dụng chiếm ổ | Đã lên kế hoạch ([APPS.md](docs/apps/APPS.md)) |
| Quét theo rule, giải thích từng mục, chỉ gợi ý | | Tổng quan, Chi tiết, Nâng cao | Giai đoạn 1 (v0.1) |
| Dọn an toàn, khu cách ly, lịch sử và khôi phục | | Xác nhận, Kết quả, Khu cách ly & Lịch sử | Giai đoạn 2 (v0.5) |
| Mục cần quyền quản trị (Windows Temp, Windows Update), nhiều tài khoản | | | Giai đoạn 3 (v1.0) |
| Chuyển thư mục lớn sang ổ khác mà ứng dụng vẫn chạy | | | Giai đoạn 4 |

Lộ trình đầy đủ ở [REQUIREMENTS.md §7](docs/REQUIREMENTS.md).

## Cam kết an toàn

- Bản hiện tại **chỉ đọc và gợi ý**. Không có lệnh hay nút nào xoá, chuyển hay gộp dữ liệu.
- Khi có chức năng dọn, mặc định chỉ chọn những gì chắc chắn tự tạo lại được, và không có gì bị xoá trước bước xác nhận.
- Không bao giờ đụng tới tài liệu, ảnh, mật khẩu, khoá đăng nhập, Program Files hay phần lõi của Windows.
- Không đi xuyên liên kết thư mục (junction, symlink), nên không xoá nhầm sang chỗ khác.
- Không đọc nội dung file trên ổ mà DonO xếp mức Nguy hiểm, trừ khi bạn yêu cầu, vì đọc nhiều có thể làm ổ hỏng nhanh hơn.
- Không gửi dữ liệu của bạn đi đâu. Mạng chỉ dùng để tải rule và kiểm tra bản mới.
- Mã nguồn mở, ai cũng kiểm tra được.

Chi tiết ở [DESIGN.md](docs/DESIGN.md), Phần B.

## Cài đặt

Chưa có bản phát hành, nên hiện phải build từ mã nguồn. Bản phát hành sẽ là exe đơn lẻ, không cần cài .NET.

Cần có:
- Windows 10 hoặc 11, 64-bit.
- [.NET SDK 10](https://dotnet.microsoft.com/download) trên máy build. Máy chỉ chạy bản đã build thì cần .NET Desktop Runtime 10 (đã gồm .NET Runtime):

  ```powershell
  winget install --id Microsoft.DotNet.DesktopRuntime.10 --exact
  ```

- WebView2 Runtime, để `DonO.exe` hiện báo cáo ngay trong cửa sổ. Windows 11 có sẵn. Thiếu thì app vẫn mở báo cáo bằng trình duyệt được.

Build cả hai chương trình vào một thư mục, ví dụ `D:\Tools\DonO`:

```powershell
dotnet publish src\DonO.Cli\DonO.Cli.csproj -c Release -r win-x64 --self-contained false -o D:\Tools\DonO
dotnet publish src\DonO.App\DonO.App.csproj -c Release -r win-x64 --self-contained false -o D:\Tools\DonO
```

## Dùng cửa sổ `DonO.exe`

Hai màn hình trong nhóm **Ổ đĩa và dữ liệu** đã chạy được. Chúng làm đúng những gì dòng lệnh làm, với cùng lựa chọn:

- **Ổ đĩa**: như `dono-cli disks`. App luôn chạy ở quyền thường. Muốn đọc SMART của ổ sau card SAS/RAID, tick "Đọc thêm SMART của ổ sau card SAS/RAID". Windows hỏi UAC cho một tiến trình phụ chỉ đọc thông tin thiết bị rồi thoát.
- **Dữ liệu trùng**: như `dono-cli dupes`, kèm tab gợi ý giữ/bỏ.

Báo cáo hiện ngay trong cửa sổ. Các màn hình dọn dẹp và Khu cách ly còn ghi "Sắp có", kèm mô tả chúng sẽ làm gì. Chi tiết ở [GUI.md](docs/GUI.md).

## Dùng dòng lệnh `dono-cli`

Mở PowerShell trong thư mục có `dono-cli.exe`. `.\dono-cli.exe help` liệt kê các lệnh. `.\dono-cli.exe help <lệnh>` (hoặc `<lệnh> --help`) cho biết cần nhập gì, mọi tuỳ chọn và ví dụ.

### Kiểm tra ổ đĩa

Lệnh chỉ đọc thông tin thiết bị và nhật ký của Windows, không đọc hay ghi dữ liệu trên ổ. Chạy PowerShell bằng quyền quản trị thì đọc được thêm SMART của ổ sau card SAS/RAID hoặc bộ chuyển USB.

```powershell
.\dono-cli.exe disks
```

- Không ghi ổ nào thì kiểm tra mọi ổ. Ghi chữ ổ hoặc số ổ (cột Số trong bảng) thì chỉ kiểm tra các ổ đó, ví dụ `disks C D 3`; ổ khác không bị hỏi SMART.
- Mỗi lần đọc được lưu vào file lịch sử (xem bảng ở cuối mục). Số lần bật/tắt và số sector hỏng cần ít nhất hai lần đọc mới so được, nên hãy chạy lại sau vài ngày.
- `--history <FILE>` dùng file lịch sử khác, mỗi máy một file. `--no-save` không lưu lần đọc này. Không đọc hay ghi được file lịch sử thì lệnh vẫn in kết quả, kèm lời giải thích vì sao.
- `--days 7` chỉ xét 7 ngày gần nhất (mặc định 30). `--json` xuất dữ liệu cho kịch bản; khi đó báo cáo HTML chỉ được ghi nếu có `--html`.

> **Mức của ổ là đánh giá của DonO, không phải kết luận ổ sẽ hỏng.** DonO chỉ dựa vào những dấu hiệu đọc được. Ổ ở mức Nguy hiểm vẫn có thể chạy tiếp lâu; ổ ở mức Tốt vẫn có thể hỏng đột ngột. Dữ liệu quan trọng luôn cần có bản sao lưu ở ổ khác.

Cách DonO đánh giá từng cảnh báo: [DISK-HEALTH.md](docs/disks/DISK-HEALTH.md). Nghĩa của từng chỉ số SMART theo hãng: [SMART-ATTRIBUTES.md](docs/disks/SMART-ATTRIBUTES.md).

### Tìm dữ liệu trùng

DonO chỉ gợi ý, không xoá gì. Bạn xem báo cáo rồi tự quyết định.

```powershell
.\dono-cli.exe dupes scan D:\ E:\
```

- Không ghi ổ hay thư mục nào thì quét mọi ổ cố định, bỏ qua ổ đang ở mức nguy hiểm.
- Trước khi đọc, lệnh kiểm tra tình trạng các ổ sẽ đọc (như `disks`, nhưng không lưu lịch sử), và chọn bản nên giữ trên ổ ổn định hơn. Ổ đang ở mức nguy hiểm thì không đọc, trừ khi thêm `--read-failing-disks`.
- Mặc định đọc từng ổ một. Ngắt bằng Ctrl+C thì lần sau chạy tiếp, không đọc lại file đã so.
- `--verify` so toàn bộ nội dung thay vì so mẫu. `dupes report` xuất lại báo cáo từ lần quét trước, dùng lại chỉ mục và mã băm đã lưu thay vì quét lại.
- Trước khi xoá một thư mục, hãy so từng byte với bản sẽ giữ lại. `--save` ghi danh sách file chỉ có ở một bên:

  ```powershell
  .\dono-cli.exe dupes compare "D:\Anh" "E:\Anh cu"
  ```

So sánh nhiều vị trí, lập kế hoạch gộp và dùng lại chỉ mục qua `dupes report --snapshot`: [hướng dẫn và quy tắc](docs/dupscan/LOCATIONS.md).

Cách tìm trùng và cách chọn bản nên giữ: [DUPES.md](docs/dupscan/DUPES.md). Cách nhận ra thư mục build: [BUILD-FOLDERS.md](docs/dupscan/BUILD-FOLDERS.md).

### Báo cáo và dữ liệu được lưu ở đâu

| Loại | Chỗ lưu mặc định | Đổi bằng |
|---|---|---|
| Báo cáo HTML | `Documents\DonO`. Tên kèm thời gian chạy, nên các lần chạy không ghi đè nhau: `o-dia_2026-12-13_14-30-05.html` (ổ đĩa); `trung-lap_….html`, danh sách `trung-lap_….csv` và `o-dia_….html` lúc quét (dữ liệu trùng). Mở bằng `Start-Process <đường dẫn>` | `--html <PATH>`: một thư mục, hoặc một file như `o-dia.html`. Với `disks`, `--no-html` không ghi báo cáo |
| Lịch sử ổ đĩa | `%LOCALAPPDATA%\DonO\disks\history.jsonl`; gỡ rồi cài lại DonO vẫn còn | `disks --history <FILE>`; `dupes --disk-history <FILE>` (chỉ đọc) |
| Chỉ mục của lần quét trùng | `%LOCALAPPDATA%\DonO\dupes` | `--out <DIR>` |

## Tài liệu

| Tài liệu | Nội dung |
|---|---|
| [REQUIREMENTS.md](docs/REQUIREMENTS.md) | Mục tiêu, người dùng, yêu cầu, quyết định đã chốt, lộ trình |
| [DESIGN.md](docs/DESIGN.md) | Kiến trúc, mô hình an toàn dữ liệu, kiểm thử |
| [RULES.md](docs/RULES.md) | Đặc tả rule, cách viết và đóng góp rule |
| [GUI.md](docs/GUI.md) | Cửa sổ `DonO.exe`: màn hình, báo cáo nhúng, đọc SMART có quyền quản trị |
| [DISK-HEALTH.md](docs/disks/DISK-HEALTH.md) | Kiểm tra ổ đĩa: nguồn số liệu, quy tắc cảnh báo, báo cáo HTML |
| [HEALTH-RULES.md](docs/disks/HEALTH-RULES.md) | Bộ rule của DonO để xếp mức ổ đĩa, cơ chế đọc rule từ file, số liệu tham khảo (thiết kế) |
| [SMART-ATTRIBUTES.md](docs/disks/SMART-ATTRIBUTES.md) | Chỉ số SMART theo hãng và dòng ổ, nguồn và mức tin cậy |
| [DUPES.md](docs/dupscan/DUPES.md) | Tìm dữ liệu trùng, chọn bản nên giữ, ghép với kiểm tra ổ |
| [BUILD-FOLDERS.md](docs/dupscan/BUILD-FOLDERS.md) | Nhận diện thư mục build và file do build tạo ra |
| [APPS.md](docs/apps/APPS.md) | Kế hoạch chức năng liệt kê ứng dụng chiếm ổ |
| [AGENTS.md](AGENTS.md) | Quy ước khi viết tài liệu thiết kế, cho người và cho AI agent |

## Build và kiểm thử

Cần Windows 10/11 và [.NET SDK 10](https://dotnet.microsoft.com/download).

```powershell
dotnet build
dotnet test
dotnet run --project src/DonO.Cli -- help
dotnet run --project src/DonO.App
```

| Thư mục | Nội dung |
|---|---|
| `src/DonO.Native` | Lời gọi Win32 (sinh bằng CsWin32). Chỉ project này được gọi Win32 |
| `src/DonO.Core` | Engine: thông tin và tình trạng ổ đĩa, chỗ ghi báo cáo. Phần rule, quét, an toàn, dọn và nhật ký sẽ nằm ở đây |
| `src/DonO.DupScan` | Tìm dữ liệu trùng và gợi ý bản nên giữ (chỉ đọc) |
| `src/DonO.Workflows` | Phần dùng chung của dòng lệnh và cửa sổ, để hai bên cho cùng kết quả |
| `src/DonO.Cli` | `dono-cli.exe` |
| `src/DonO.App` | `DonO.exe` (WPF) |
| `src/DonO.Handlers` | Lệnh dọn dựng sẵn (Docker, npm, DISM…), chưa có mã |
| `rules/` | Kho rule: manifest và cấu trúc thư mục, chưa có rule nào |
| `tests/` | Kiểm thử tự động |
| `tools/DonO.RuleLint` | Công cụ kiểm tra rule, mới có khung |

## Đóng góp

Mọi đóng góp đều được chào đón, kể cả khi bạn không biết lập trình: báo lỗi, đề xuất ứng dụng cần hỗ trợ, hay báo thư mục lạ đang chiếm ổ. Xem [CONTRIBUTING.md](CONTRIBUTING.md).

Phát hiện lỗ hổng bảo mật, hoặc Dọn Ổ xoá nhầm dữ liệu? Xem [SECURITY.md](SECURITY.md).

## Ủng hộ Dọn Ổ

Dọn Ổ là phần mềm mã nguồn mở và luôn miễn phí. Nếu Dọn Ổ giúp bạn tiết kiệm thời gian hoặc giải phóng dung lượng ổ đĩa, bạn có thể mời mình một ly cà phê để mình tiếp tục phát triển và hoàn thiện ứng dụng.

<p align="center">
  <img src="docs/images/donate-qr.png" alt="VietQR ủng hộ Dọn Ổ qua TPBank, chủ tài khoản NGUYEN DUC GIANG" width="250">
</p>

| Thông tin | Chi tiết |
|---|---|
| Ngân hàng | TPBank |
| Chủ tài khoản | NGUYEN DUC GIANG |
| Số tài khoản | `12358112358` |

Vui lòng kiểm tra tên người nhận trong ứng dụng ngân hàng trước khi chuyển. Mọi đóng góp đều tự nguyện và không ảnh hưởng đến quyền sử dụng các tính năng.

**Mặc định bạn được giữ ẩn danh.** Nếu muốn công khai tên trong danh sách tri ân, hãy nhập nội dung chuyển khoản theo mẫu sau.

`Ung ho DonO - Public - Ten hien thi`

Thay `Ten hien thi` bằng tên thật, biệt danh hoặc tên GitHub của bạn. Ví dụ `Ung ho DonO - Public - DevABC` sẽ được ghi là **DevABC**.

Lựa chọn này chỉ áp dụng cho tên hiển thị. Mình chỉ đăng lời nhắn khi bạn đồng ý riêng. Mình sẽ lọc trước khi đăng và loại bỏ tên hoặc lời nhắn vi phạm chuẩn mực cộng đồng, kể cả nội dung kích động thù hận, miệt thị hay xúc phạm người khác.

**Cảm ơn bạn đã đồng hành cùng Dọn Ổ!** ❤️

[Xem danh sách tri ân](DONATE.md)

## Giấy phép

Dọn Ổ là phần mềm tự do theo giấy phép [GNU GPL phiên bản 3 hoặc mới hơn](LICENSE) (`GPL-3.0-or-later`):

- Bạn được dùng, sao chép, sửa đổi và phân phối lại, kể cả với mục đích thương mại.
- Nếu phân phối bản đã sửa đổi, bạn phải công bố mã nguồn của bản đó theo cùng giấy phép GPL. Cách đơn giản nhất là gửi PR về dự án này.
- Phần mềm được cung cấp **không kèm bất kỳ bảo hành nào**.

Riêng bộ rule trong [`rules/`](rules/) được hiến tặng vào miền công cộng theo [CC0 1.0](rules/LICENSE). Ai cũng được dùng lại tri thức "ứng dụng nào để rác ở đâu" mà không cần xin phép hay ghi công, kể cả các công cụ dọn dẹp khác.

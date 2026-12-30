# Ứng dụng cửa sổ `DonO.exe`

Tài liệu này nói về bản GUI hiện có: khung đủ các màn hình của DESIGN §A5.2, trong đó hai màn hình **Ổ đĩa** và **Dữ liệu trùng** làm được đúng những gì `dono-cli disks` và `dono-cli dupes` làm. Các màn hình dọn dẹp chưa có chức năng, chỉ ghi "Sắp có" và mô tả sẽ có gì.

Như CLI, app **chỉ đọc và gợi ý**. Không có nút nào xoá, chuyển hay gộp dữ liệu (REQUIREMENTS D-07).

## 1. Cấu trúc

```text
DonO.App (DonO.exe, WPF) ──┐
DonO.Cli (dono-cli.exe) ───┴─> DonO.Workflows ─> DonO.Core ─> DonO.Native
                                     └─────────> DonO.DupScan ─> DonO.Native
```

- **`DonO.Workflows`** là phần CLI và GUI dùng chung, để hai bên cho cùng một kết quả với cùng một lựa chọn:
  - `DiskCheck`: lời nhắc về lịch sử ổ và báo cáo (`Notes`, `HistoryNotes`), chạy kiểm tra ổ trước khi tìm trùng (`BeforeReading`), đổi kết quả kiểm tra thành `DriveHealth` cho DonO.DupScan.
  - `Duplicates`: danh sách ổ khi quét mọi ổ, bỏ ổ đang ở mức nguy hiểm.
  - `DiskText`, `DiskHtmlReport` và khuôn `disks-report.html`: câu chữ và báo cáo HTML tình trạng ổ.
  - `FileProblemText`: lý do, nguyên nhân và cách sửa khi không đọc hay ghi được một file.
  - `ElevatedDiskRead`: đọc SMART bằng tiến trình phụ có quyền quản trị (§6).
- **`DonO.Cli`** chỉ còn phần in ra console (Spectre.Console). **`DonO.App`** chỉ còn phần hiển thị.
- Chuỗi hiển thị hiện viết thẳng trong mã, chưa nằm trong `.resx` (NFR-09, xem §9).

Mã của app:

| Thư mục | Nội dung |
|---|---|
| `Program.cs` | Điểm vào. Có `--worker read-disks` thì chạy phần đọc SMART (§6) và thoát; không thì mở cửa sổ. |
| `App.xaml` | Màu, kiểu chữ, kiểu nút, mẫu hiển thị lời nhắc, các converter. Một chỗ duy nhất cho giao diện. |
| `MainWindow.xaml` | Thanh điều hướng bên trái theo nhóm, nội dung bên phải. |
| `Pages/` | Trạng thái và hành động của từng màn hình (không phụ thuộc XAML, test được). |
| `Views/` | XAML của từng màn hình. |
| `Infrastructure/` | `Observable` và `Command`, `ReportView` (WebView2), `TemporaryReports`, `LineWriter`, `AutoScroll`. |

## 2. Màn hình

| Nhóm | Màn hình | Hiện trạng |
|---|---|---|
| Dọn dẹp | Tổng quan, Chi tiết, Nâng cao, Xác nhận, Kết quả | Sắp có. Mỗi màn hình nói nó sẽ có gì (theo DESIGN §A5.2). |
| Ổ đĩa và dữ liệu | **Ổ đĩa** | Như `dono-cli disks` (§3). |
| | **Dữ liệu trùng** | Như `dono-cli dupes scan`, `report`, `compare` (§4). |
| Lưu giữ | Khu cách ly & Lịch sử | Sắp có. |
| Ứng dụng | **Cài đặt** | Nơi lưu (báo cáo, dữ liệu làm việc, lịch sử ổ, chỉ mục tìm trùng dùng chung với màn hình quét, mặc định tại `%LOCALAPPDATA%\DonO\dupes`, ghi nhớ đường dẫn tùy chọn sau khi chạy thành công) kèm nút mở thư mục; phần cài đặt dọn dẹp ghi "Sắp có"; Giới thiệu có phiên bản, giấy phép, nút đọc giấy phép. |

Cửa sổ mở ở màn hình Ổ đĩa, vì đó là việc làm được ngay. Mỗi màn hình chạy việc dài chia hai cột: lựa chọn bên trái với nút chạy và nút Hủy luôn ở đáy; kết quả bên phải gồm dòng tóm tắt, các thẻ, lời nhắc, rồi báo cáo HTML nhúng.

## 3. Màn hình Ổ đĩa

| Trên màn hình | Trong CLI |
|---|---|
| "Mọi ổ trong máy" / "Chỉ các ổ chọn dưới đây" với danh sách ổ có chữ (tên nhãn, dung lượng) và ô "Số ổ khác" | `[DRIVES]` |
| Xét nhật ký Windows trong N ngày (1 đến 3650) | `--days` |
| Lưu lần đọc này vào lịch sử ổ (mặc định bật) | bỏ chọn = `--no-save` |
| Đọc thêm SMART của ổ sau card SAS/RAID | chạy CLI với quyền quản trị (§6) |
| Nâng cao → Lưu báo cáo thành file, Nơi ghi báo cáo | `--html`; bỏ chọn ≈ `--no-html` |
| Nâng cao → File lịch sử ổ | `--history` |

- Danh sách ổ chỉ hỏi Windows tên nhãn và dung lượng (`DriveInfo`), không đọc gì trên ổ. Nút "Làm mới" đọc lại khi cắm thêm ổ.
- Kết quả: một dải màu theo mức nặng nhất (Nguy hiểm, Nên xem lại, Tốt) với câu kết luận như CLI, một thẻ cho mỗi ổ (số ổ, chữ ổ, model, loại, dung lượng, nhiệt độ, mức và phát hiện chính), các lời nhắc của `DiskCheck.Notes`, rồi báo cáo HTML.
- Mức là đánh giá của DonO, không phải kết luận ổ sẽ hỏng. Câu chữ trên màn hình theo đúng cách nói ở [HEALTH-RULES.md §1](disks/HEALTH-RULES.md#1-mức-của-dono-nói-gì-và-không-nói-gì).
- **Bỏ chọn "Lưu báo cáo thành file"** thì báo cáo vẫn hiện trong cửa sổ: nó được ghi vào `%TEMP%\DonO\` và bị xoá khi đóng app. Khác với `--no-html`, vì trong cửa sổ không có chỗ nào khác để xem chi tiết.
- Hủy giữa chừng thì lần đọc **không** được ghi vào lịch sử: `DiskHealthCheck.Run` xét yêu cầu hủy giữa các bước và trước khi lưu.

## 4. Màn hình Dữ liệu trùng

Ba việc, chọn ở "Việc cần làm":

| Việc | Trong CLI | Ghi chú |
|---|---|---|
| Quét tìm dữ liệu trùng | `dupes scan [PATH]...` | Thêm ổ hoặc thư mục bằng hộp chọn thư mục. Không chọn gì thì quét mọi ổ cố định, bỏ ổ nguy hiểm; app **hỏi lại trước khi bắt đầu** vì việc này đọc rất nhiều. |
| Xuất lại báo cáo từ lần quét trước | `dupes report` | Không quét lại. Có thêm ô "Chỉ mở file trên các ổ" (`--read-on`). |
| So hai thư mục trước khi xoá một bên | `dupes compare <A> <B> [--save]` | Kết quả: hai thư mục giống hay khác, mỗi bên bao nhiêu file chỉ có ở bên đó, danh sách file chỉ có ở một bên. |

Lựa chọn còn lại khớp với CLI: so toàn bộ nội dung (`--verify`), phân tích bản clone git (bỏ chọn = `--no-git`), cỡ file và cỡ thư mục tối thiểu (`--min-size`, `--min-folder`, cùng cách viết `500KB`, `1MB`, `2GB`), kiểm tra tình trạng ổ trước khi đọc (bỏ chọn = `--no-disk-check`), và trong Nâng cao: đọc mọi ổ cùng lúc (`--parallel`), vẫn đọc ổ nguy hiểm (`--read-failing-disks`, app hỏi lại trước khi chạy), nơi ghi báo cáo (`--html`), thư mục lưu chỉ mục (`--out`), file lịch sử ổ (`--disk-history`).

- Kiểm tra ổ trước khi đọc dùng đúng `DiskCheck.BeforeReading` như CLI: không lưu lịch sử, ghi báo cáo ổ đĩa cạnh báo cáo trùng.
- Ổ nguy hiểm bị từ chối thì lời nhắc đầu tiên nói ổ nào bị từ chối, sau đó là tình trạng của ổ, rồi cách chép dữ liệu ra trước và cách bật "Vẫn đọc ổ đang ở mức nguy hiểm". Báo cáo ổ đĩa hiện ngay bên dưới.
- **Khi quét xong**, phía trên có:
  - dòng tóm tắt: bản sao thừa, phần đã so toàn bộ nội dung, thư mục build và cache, nhóm thư mục trùng, file lệch, dự án git, số gợi ý giữ/bỏ;
  - các lời nhắc;
  - đường dẫn file .csv.

  Bên dưới là báo cáo HTML, **mở sẵn tab "Gợi ý giữ/bỏ"** khi có gợi ý (`ReportView.Tab` = `goi-y`). App không giữ một danh sách gợi ý riêng: danh sách đầy đủ, có lọc theo ổ và đường dẫn, nằm trong báo cáo (DUPES.md §3.1). Báo cáo là file được lưu lại, nên tắt app rồi mở lại vẫn xem được.
- **Xem lại lần quét trước:** khi mở app, nếu thư mục báo cáo mặc định (`Documents\DonO`) có báo cáo trùng (`trung-lap_*.html`), màn hình hiện "Lần quét trước: <giờ bắt đầu quét>" và nút "Xem lại báo cáo".
  - Bấm nút thì báo cáo mới nhất mở ở tab gợi ý, kèm lời nhắc rằng ổ và thư mục có thể đã thay đổi từ lúc đó, nên quét lại trước khi xoá.
  - Báo cáo ghi trước khi có tab này thì mở ở Tổng quan.
  - Dòng này ẩn đi khi bắt đầu một việc mới.
- Phần tóm tắt phía trên cao tối đa 360 px và cuộn được, kể cả khi danh sách file chỉ có ở một bên rất dài. Giới hạn đặt trên chính `ScrollViewer`: đặt trên hàng `Auto` của lưới thì phần thừa bị cắt mà không có thanh cuộn. Màn hình Ổ đĩa cũng vậy, tối đa 340 px.
- Trong lúc quét, nhật ký tiến độ hiện ở cột phải và tự cuộn; dòng trạng thái định kỳ (số file, tốc độ) thay vào một dòng chứ không nối thêm (`ProgressLog` nhận `status`).
- Hủy giữa chừng thì phần nội dung đã so được giữ lại trong chỉ mục cho lần sau, như CLI.

- **Ủng hộ tôi** ở cuối thanh bên mở thông tin chuyển khoản và lời cảm ơn ngay trong ứng dụng (FR-25).

## 5. Báo cáo nhúng (WebView2)

- `ReportView` dùng Microsoft Edge WebView2 (gói `Microsoft.Web.WebView2`). Dữ liệu của WebView2 nằm ở `%LOCALAPPDATA%\DonO\webview2`, không nằm cạnh exe, vì thư mục cài có thể không ghi được.
- Chỉ mở file cục bộ trong khung. Liên kết `http`/`https` trong báo cáo (ví dụ nguồn của bộ dữ liệu SMART) mở bằng trình duyệt mặc định; kiểu địa chỉ khác không được theo. Công cụ dành cho nhà phát triển bị tắt.
- Báo cáo vẫn giữ CSP `default-src 'none'` như khi mở bằng trình duyệt (DISK-HEALTH.md §8.1), nên trong khung trang cũng không tải gì từ ngoài.
- Máy chưa có WebView2 Runtime thì khung báo cáo nói rõ điều đó; nút "Mở bằng trình duyệt" vẫn dùng được. Windows 11 đã có sẵn runtime.
- Mỗi báo cáo có nút "Mở bằng trình duyệt" và "Mở thư mục chứa báo cáo" (Explorer chọn sẵn file). Báo cáo tạm thì không có nút mở thư mục.

## 6. Đọc SMART với quyền quản trị: tiến trình phụ

App khai báo `asInvoker` và luôn chạy ở quyền thường (DESIGN §B9). SMART của ổ sau card SAS/RAID chỉ đọc được với quyền quản trị, nên khi người dùng tick "Đọc thêm SMART của ổ sau card SAS/RAID":

1. App tạo named pipe `DonO-<guid>` và chạy lại chính `DonO.exe` qua `ShellExecute "runas"` với `--worker read-disks --pipe DonO-<guid> [ổ đã chọn]`. Windows hỏi UAC một lần.
2. Tiến trình phụ chỉ đọc thông tin thiết bị (`DiskInventory.ReadDevices`), gửi một danh sách `PhysicalDiskData` dạng JSON qua pipe rồi thoát. Nó **không** đọc nhật ký, không đọc hay ghi lịch sử, không ghi báo cáo, không đụng `%LOCALAPPDATA%`: nếu người dùng nhập tài khoản quản trị *khác* để qua UAC, tiến trình phụ chạy dưới profile của tài khoản đó.
3. App nhận danh sách và chạy `DiskHealthCheck` như bình thường với `DiskHealthOptions.Devices`. Nhật ký Windows, lịch sử và báo cáo vẫn do tiến trình thường xử lý, trong tài khoản của người dùng.

An toàn của đường trao đổi:

- Pipe tạo với `FirstPipeInstance` (không ai chiếm tên trước được) và ACL: người dùng hiện tại toàn quyền, nhóm Administrators đọc ghi. Cần nhóm Administrators vì tiến trình phụ có thể chạy dưới tài khoản quản trị khác (xem trên); SID của người dùng thôi thì nó không nối vào được. Đây là chỗ khác với câu "ACL chỉ cho SID của người dùng đã khởi chạy" ở DESIGN §B9, và được bù bằng bước sau.
- Khi có chương trình nối vào, app hỏi Windows PID của nó (`GetNamedPipeClientProcessId`) và chỉ nhận nếu đó đúng là tiến trình phụ vừa chạy. Chương trình khác nối vào thì kết quả bị bỏ và app báo rõ.
- Tiến trình phụ chỉ nhận tên pipe bắt đầu bằng `DonO-` và danh sách ổ viết đúng cú pháp của `[DRIVES]`; sai thì thoát mã 2, không đọc gì.
- Tiến trình phụ chỉ có tối đa 3 phút. Người dùng bấm "No" ở UAC, tiến trình phụ thoát trước khi trả lời, hoặc quá hạn thì app ghi một lời nhắc và **vẫn kiểm tra ổ ở quyền thường** (ổ sau card SAS chỉ có model, serial, dung lượng, như CLI chạy không có quyền).

Màn hình Dữ liệu trùng có cùng lựa chọn cho bước kiểm tra ổ trước khi đọc.

## 7. Việc dài, Hủy và đóng cửa sổ

- Mọi việc dài chạy ngoài luồng giao diện (`Task.Run`); giao diện chỉ nhận dòng tiến độ qua `LineWriter` (NFR-02). Lúc đang chạy, các lựa chọn bị khoá và nút Hủy bật.
- Đóng cửa sổ khi một việc đang chạy: app hỏi lại; đồng ý thì hủy việc đó, đợi nó dừng (tối đa 30 giây) rồi mới đóng, để lịch sử hay chỉ mục không bị cắt giữa chừng. Đóng xong, các báo cáo tạm trong `%TEMP%\DonO\` bị xoá.
- Lỗi không lường trước không làm app tắt im lặng: một hộp thoại nói việc đang làm đã dừng, kèm chi tiết. Lỗi đọc hay ghi file dùng cùng câu chữ của CLI (`FileProblemText`).

## 8. Kiểm thử

### 8.1 Test tự động

- **`DonO.App.Tests`**: thứ tự các màn hình trên thanh điều hướng; cách đọc lựa chọn ổ (mọi ổ, ổ tick, số ổ gõ thêm, gõ sai); số ngày; cỡ file (`500KB` = 500 × 1024); quy tắc của ô "Chỉ mở file trên các ổ"; chữ trên nút chạy theo từng việc; báo cáo của lần quét trước mở ở tab gợi ý, kèm lời nhắc có thể đã cũ, và ghi giờ bắt đầu quét như báo cáo; không có báo cáo trước thì không có gì để mở; `LineWriter` tách dòng.
- **`DonO.Workflows.Tests`**: `DiskHtmlReportTests` và `DiskCheckNotesTests` (chuyển từ DonO.Cli.Tests, xem DISK-HEALTH.md §9.1); `LatestReportTests`: tìm đúng báo cáo trùng mới nhất theo giờ trong tên, bỏ qua .csv, báo cáo ổ đĩa và danh sách so sánh; thư mục trống hay không có thì không có gì; `ElevatedDiskReadTests`: tham số của tiến trình phụ, tham số sai thì thoát mã 2 mà không đọc gì, kết quả qua pipe giữ nguyên, chương trình khác nối vào pipe thì không được nghe, tiến trình phụ thoát mà không trả lời thì không phải đợi. Các test này chạy hai đầu pipe trong cùng tiến trình nên không bật UAC.

### 8.2 Chạy thử

Kịch bản chạy bằng tay, trên Windows 10 hoặc 11, với `DonO.exe` bản Debug hoặc bản publish:

- **Ổ đĩa**, chọn một ổ, không lưu lịch sử, không lưu báo cáo:
  - thẻ ổ có cùng mức và phát hiện chính với `dono-cli disks <ổ>`;
  - báo cáo hiện trong khung WebView2;
  - file lịch sử ổ không đổi (kiểm bằng SHA-256 trước và sau);
  - báo cáo tạm bị xoá khi đóng app.
- **Dữ liệu trùng** trên thư mục mẫu:
  - tắt kiểm tra ổ thì kết quả khớp với `dono-cli dupes scan` trên cùng thư mục;
  - thư mục nằm trên ổ được `disks` đánh giá Nguy hiểm thì bị từ chối khi có kiểm tra ổ, và báo cáo ổ đĩa hiện ngay;
  - so hai thư mục khớp với `dupes compare`.
- **Tiến trình phụ có quyền quản trị**: trên máy có ổ sau card SAS/RAID, bấm đọc thêm và chấp nhận UAC thì ổ đó có SMART. Chưa có test tự động nào đi qua UAC.
- **Gợi ý giữ/bỏ**:
  - Thư mục mẫu gồm một cặp "một bên chứa đủ bên kia" và một nhóm thư mục giống hệt. Thư mục mẫu nằm ngoài AppData, để không bị coi là phần mềm.
  - Không kiểm tra ổ, `--min-folder 1MB`: có đúng 2 gợi ý đó. CLI in bảng rồi chỉ tới tab "Gợi ý giữ/bỏ".
  - Báo cáo mở bằng Edge với địa chỉ `#goi-y` vào thẳng tab đó. Tab có đủ 2 gợi ý, nút "Chép lệnh so sánh" và lời dẫn ở Tổng quan.
  - App quét cùng thư mục thì đặt tab `goi-y` cho báo cáo nhúng.
  - Danh sách file chỉ có ở một bên dài hơn khung thì phần trên cuộn được.
  - Mở app khi một bản `DonO.exe` khác đang chạy: dòng "Lần quét trước" có giờ khớp với tên báo cáo trong `Documents\DonO`. "Xem lại báo cáo" mở báo cáo đó trong khung WebView2, kèm hai lời nhắc. Không có file mới nào trong `Documents\DonO`, và file lịch sử ổ không đổi.

## 9. Giới hạn và việc còn lại

- **Các màn hình dọn dẹp và Khu cách ly & Lịch sử** chưa có chức năng (GĐ1–2).
- **Lựa chọn không được nhớ** giữa các lần mở app: chưa có `settings.json` (DESIGN §A4).
- **Chuỗi hiển thị chưa nằm trong `.resx`** và chưa có tiếng Anh (NFR-09). Khi tách ra resource, phần dùng chung trong DonO.Workflows cũng phải đi cùng.
- **Không có `--json`** trong GUI; ai cần dữ liệu máy đọc thì dùng CLI.
- **Chưa có biểu tượng app, chưa ký số** (REQUIREMENTS D-07, NFR-07).
- **Chưa thử với trình đọc màn hình** ngoài việc các ô nhập và danh sách có tên cho UI Automation.

## Phân tích trong WebView2

Sau khi quét hoặc xuất lại từ chỉ mục, trang dữ liệu trùng mở phiên phân tích trong WebView2. Chọn **So sánh & gộp** để tìm thư mục, chọn nhiều vị trí, mở từng tổ hợp, chọn đích và xem danh sách dự kiến. Nút **Xuất HTML với nhóm này** lưu tổng hợp nhóm vào báo cáo độc lập. Xem [thuật toán, phạm vi và giới hạn](dupscan/LOCATIONS.md).

WPF chọn nguồn, quy tắc và nơi xuất. ReportView cấp trang HTML từ tài nguyên ứng dụng trong bộ nhớ tại địa chỉ riêng của phiên, không mở máy chủ HTTP. Chỉ trang đó được gửi yêu cầu theo ID qua WebMessageReceived. AnalysisSession nhận browse, compare, contents và plan. WPF hỏi nơi ghi khi xuất. Kết quả trả về theo mã yêu cầu, bỏ kết quả cũ khi thay phiên. Tệp HTML mở lại trực tiếp chỉ hiển thị dữ liệu đã xuất. Để phân tích thêm mà không đọc nguồn, chọn xuất lại báo cáo và bật **Chỉ đọc chỉ mục và mã băm đã lưu**.

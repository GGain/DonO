# Dọn Ổ — Tìm dữ liệu trùng và gợi ý xoá (DUPES.md)

> Xem [phân tích nhiều vị trí, quy tắc, kế hoạch và hiệu năng](LOCATIONS.md).
>
> Thiết kế module tìm trùng `src/DonO.DupScan` và lệnh `dono-cli dupes`.
> Thư mục build, cache, file do build tạo ra: [BUILD-FOLDERS.md](BUILD-FOLDERS.md). Tình trạng ổ đĩa: [DISK-HEALTH.md](../disks/DISK-HEALTH.md).

---

## 1. Vấn đề

Sau vài năm dùng máy, cùng một dữ liệu thường có nhiều bản: ảnh chép sang ổ mới mà chưa xoá bản cũ, thư mục "bản sao" để dự phòng, dự án clone lại nhiều lần, file nén đã giải nén. Muốn gom dữ liệu về ít ổ hơn hay giải phóng chỗ, người dùng cần biết:

- bản nào giống hệt bản nào, kể cả khi tên thư mục khác nhau;
- bỏ bản nào thì không mất gì, và bản nào chưa chắc chắn;
- bản nào nằm trên ổ đang có vấn đề, vì xoá nhầm bản trên ổ tốt mà giữ bản trên ổ có vấn đề thì có thể mất dữ liệu.

## 2. Nguyên tắc

- **Chỉ gợi ý, không bao giờ xoá.** Module chỉ mở file để đọc. Thứ duy nhất được ghi là thư mục chỉ mục và bộ nhớ đệm (`--out`) và các file báo cáo (`--html`). Người dùng xem báo cáo rồi tự quyết định.
- **Nói rõ mức chắc chắn.** Mỗi gợi ý ghi đã so toàn bộ nội dung, mới so mẫu, hay mới so tên và kích thước.
- **Nhẹ cho ổ yếu.** Mặc định đọc từng ổ một, một luồng. Ổ ngừng phản hồi thì dừng ngay, không xuất báo cáo thiếu. Ổ mà kiểm tra ổ đánh giá là nguy hiểm thì không đọc, trừ khi người dùng yêu cầu (§4.3).
- **Đọc lại ít nhất có thể.** Mỗi mã băm được ghi ngay vào bộ nhớ đệm, gắn với phiên bản file (ổ, mã file, kích thước, giờ sửa). Ngắt giữa chừng thì lần sau chạy tiếp; xuất lại báo cáo không đọc lại file đã so.
- **Không tính phần của chương trình.** File trong phần mềm đã cài, thư viện tải về, `.git`, Thùng rác và thư mục build được tách khỏi con số "bản sao thừa" chính, vì không nên dọn chúng bằng tay.

## 3. Hai module, ghép ở DonO.Workflows

```text
     dono-cli dupes (DonO.Cli) · màn hình Dữ liệu trùng (DonO.App)
                          │
                   DonO.Workflows
               │                     │
   1. kiểm tra ổ │                     │ 2. quét trùng, với tình trạng từng ổ
               v                     v
   DonO.Core.Disks              DonO.DupScan
   (DiskHealthCheck)            (DupScanner)
   SMART, nhật ký Windows       đọc file, so nội dung, báo cáo
               │                     ^
               └── DriveHealth ──────┘   (theo chữ ổ: Tốt / Nên xem lại / Nguy hiểm / Chưa rõ)
```

- **DonO.DupScan** không tham chiếu DonO.Core và không đọc thiết bị. Nó nhận tình trạng ổ từ bên gọi qua `DupScanOptions.Drives`, một bảng chữ ổ → `DriveHealth(Condition, Disk, Summary)`. Bảng rỗng nghĩa là chưa kiểm tra.
- **DonO.Core.Disks** không biết gì về việc tìm trùng (DISK-HEALTH.md).
- **DonO.Workflows** ghép hai phần (`DiskCheck.BeforeReading`), cho cả `dono-cli` và `DonO.exe`: chạy `DiskHealthCheck` như lệnh `disks` nhưng không lưu lịch sử, chuyển kết quả thành `DriveHealth`, ghi báo cáo ổ đĩa cạnh báo cáo trùng, rồi gọi `DupScanner` với `DupScanOptions.Report` là file báo cáo. Chỗ ghi và tên các file báo cáo do `ReportTarget` (DonO.Core) quyết định, như lệnh `disks`. Màn hình Dữ liệu trùng của GUI dùng đúng phần này ([GUI.md](../GUI.md) §4).

Mỗi module build và test riêng được: `DonO.DupScan.Tests` truyền tình trạng ổ giả vào module tìm trùng; `DonO.Cli.Tests` kiểm tra phần ghép qua lệnh `dupes`.

### 3.1 Giao diện của module (`DupScanner`)

| Hàm | Làm gì |
|---|---|
| `Scan(paths, options, progress, ct)` | Liệt kê các ổ hoặc thư mục, so nội dung, ghi báo cáo. |
| `Report(options, progress, ct)` | Xuất lại báo cáo từ chỉ mục của lần quét trước; chỉ mở các file chưa có trong bộ nhớ đệm. `ReadOn` giới hạn những ổ được mở file. |
| `Compare(a, b, options, progress, ct)` | So từng byte hai thư mục, cả file nhỏ: bên nào có file mà bên kia không có (theo nội dung, không theo tên). |

`DupScanResult` gồm tổng số liệu, danh sách gợi ý (`DupScanSuggestion`: giữ thư mục nào, bỏ được thư mục nào, bao nhiêu, vì sao, đã so hết chưa, điều cần chú ý), số cặp cần gộp, số file nghi hỏng, số dự án git có nhiều bản, đường dẫn báo cáo và CSV.

Danh sách gợi ý chỉ được lập một lần, ở `ReportModel.Suggestions`, rồi dùng cho cả hai nơi:
- Tab "Gợi ý giữ/bỏ" của báo cáo đọc danh sách này từ dữ liệu nhúng trong trang.
- `DupScanResult.Suggestions` cũng lấy từ đó, nên CLI, app và báo cáo luôn liệt kê cùng một danh sách. Màn hình CLI hay cửa sổ app có đóng đi thì danh sách vẫn còn trong file báo cáo.

Một gợi ý là:
- **Nhóm thư mục giống hệt:** gợi ý bỏ mọi bản trừ bản nên giữ.
- **Cặp thư mục mà một bên chứa đủ bên kia:** gợi ý bỏ bên nằm trong.

Bị loại khỏi danh sách: thư mục thuộc phần mềm, thư viện hay `.git`; cặp mà mỗi bên có file riêng (cần gộp trước); cặp mới so tên và kích thước. Thứ tự là lớn nhất trước.

Ngoại lệ: `FailingDiskException` (định đọc ổ nguy hiểm), `DiskFailureException` (ổ ngừng phản hồi giữa chừng), `NoScanException` (chưa có lần quét nào).

## 4. Cách tìm và cách gợi ý

### 4.1 Các bước

1. **Liệt kê** (`IndexBuilder`): chỉ đọc thông tin thư mục, không mở file, không đi theo junction/symlink. File chỉ nằm trên mạng (OneDrive…) không bị tải về. Thư mục được xếp vùng: phần mềm đã cài, thư viện, `.git`, Thùng rác (`ZoneClassifier`), thư mục build (BUILD-FOLDERS.md).
2. **So nội dung theo tầng** (`DuplicateFinder`): cùng kích thước → so mẫu ba khối đầu, giữa, cuối → so toàn bộ (tuỳ chọn `--verify`, bắt buộc khi mẫu quá đơn điệu). File dưới `--min-size` chỉ so tên và kích thước, và chỉ dùng để so thư mục. Mã băm là SHA-256 cắt còn 128 bit.
3. **Thư mục trùng** (`FolderAnalyzer`): mỗi cặp file trùng "bỏ phiếu" cho cặp thư mục cao nhất còn giữ cùng đường dẫn tương đối, nên thư mục đổi tên hay chỉ chép một phần vẫn nhận ra. File chép ra quá nhiều nơi (giấy phép, texture) và file do build tạo ra không bỏ phiếu.
4. **Nghi hỏng** (`ConflictFinder`): file cùng tên, kích thước, giờ sửa mà khác nội dung; kiểm tra phần đầu file theo định dạng để chỉ ra bản hỏng.
5. **Git** (`GitAnalyzer`): gom các bản clone của cùng dự án, đếm commit chưa push, file sửa dở, stash; chỉ dùng thông tin trong máy.
6. **File nén đã giải nén**: file `.zip`, `.rar`, `.7z` nằm cạnh thư mục cùng tên.

### 4.2 Chọn bản nên giữ

**Nhóm thư mục giống hệt**, xét lần lượt:

1. bản thuộc phần mềm đang cài;
2. bản trên ổ có tình trạng tốt hơn theo đánh giá của DonO: Tốt, rồi Chưa rõ (không có trong kết quả kiểm tra), rồi Nên xem lại, cuối cùng Nguy hiểm. Mức này không khẳng định ổ sẽ hỏng hay không ([HEALTH-RULES.md §1](../disks/HEALTH-RULES.md#1-mức-của-dono-nói-gì-và-không-nói-gì)), nên chỉ dùng để chọn giữa các bản giống nhau;
3. bản trên ổ còn trống nhiều nhất (theo tỉ lệ);
4. bản có đường dẫn ngắn nhất.

**Cặp thư mục trùng một phần:** bên chứa đủ bên kia là bên nên giữ; mỗi bên có file riêng thì "cần gộp trước", không gợi ý bỏ bên nào; mới so tên và kích thước thì "chưa rõ".

**Lời nhắc theo tình trạng ổ:**

| Trường hợp | Lời nhắc |
|---|---|
| Mọi bản nằm trên ổ nguy hiểm | Chép một bản sang ổ ổn định trước khi xoá bản nào. |
| Mọi bản nằm trên ổ nên xem lại | Nên có một bản ở ổ ổn định trước khi xoá bản nào. |
| Bên nên giữ (vì chứa đủ bên kia) nằm trên ổ nguy hiểm / nên xem lại | Chép nó sang ổ ổn định trước, rồi mới xoá bản kia. |

Tình trạng gắn với volume chứa thư mục (`VolumeRecord.Root`), không với chữ cái đầu đường dẫn. Volume trên ổ ảo Storage Spaces mang mức của ổ ảo, tức là đã tính cả nhóm và các ổ thật bên dưới (DISK-HEALTH.md §10.2): một ổ trong nhóm nguy hiểm thì volume đó cũng nguy hiểm. Chọn thư mục trên ổ ảo thì các ổ trong nhóm cũng được hỏi SMART.

### 4.3 Không đọc ổ đang hỏng

Tìm trùng phải mở nội dung rất nhiều file, đúng loại tải có thể làm ổ đang hỏng hỏng nhanh hơn. Trước khi đọc, `DupScanner` xét các ổ sẽ được mở:

- `Scan`, `Compare`: ổ của các đường dẫn được chọn;
- `Report`: ổ trong chỉ mục; với `ReadOn` (và không phân tích git) thì chỉ các ổ trong `ReadOn`.

Có ổ nguy hiểm thì dừng trước khi đọc hay ghi gì, và báo những ổ đó. Người dùng có thể sao lưu ổ đó trước, chạy lại với `--read-failing-disks`, hoặc với `report` thì dùng `--read-on <các ổ khác> --no-git` để ổ nguy hiểm giữ kết quả đã lưu. Ổ "nên xem lại" vẫn được đọc, kèm cảnh báo.

## 5. Lệnh `dono-cli dupes`

```text
dono-cli dupes scan [PATH...] [--html <PATH>] [--out <DIR>] [--verify] [--min-size <SIZE>] [--min-folder <SIZE>] [--no-git]
                               [--disk-history <FILE>] [--no-disk-check] [--read-failing-disks] [--parallel] [--json]
dono-cli dupes report [--html <PATH>] [--out <DIR>] [--read-on <DRIVES> --no-git] [cùng các tuỳ chọn trên]
dono-cli dupes compare <A> <B> [--save [PATH]] [--out <DIR>]
```

| Tuỳ chọn | Ý nghĩa |
|---|---|
| `[PATH...]` | Chỉ `scan`: tệp, ổ hoặc thư mục cần quét, có thể ghi nhiều mục. Không ghi thì quét **mọi ổ cố định** đang sẵn sàng (`DriveType.Fixed`: gồm cả ổ cứng gắn ngoài qua USB, không gồm USB flash, thẻ nhớ, ổ mạng, ổ quang), lần lượt từng ổ như thường. Khi không ghi, ổ đang ở mức nguy hiểm bị bỏ qua kèm một dòng báo, thay vì từ chối cả lần quét; muốn đọc ổ đó vẫn phải ghi rõ ổ và thêm `--read-failing-disks`. Mọi ổ đều nguy hiểm thì lệnh từ chối như §4.3. |
| `--html <PATH>` | Chỗ ghi báo cáo, mặc định `Documents\DonO`. Thư mục thì tên các file kèm thời gian bắt đầu chạy (bảng dưới); file có đuôi thì dùng đúng tên đó, các file đi kèm đặt theo tên đó. Thư mục được tạo trước khi quét, nên đường dẫn sai thì dừng ngay. Cách phân biệt thư mục và file như `disks --html` (DISK-HEALTH.md §8). |
| `--out <DIR>` | Thư mục chỉ mục và bộ nhớ đệm, mặc định `%LOCALAPPDATA%\DonO\dupes`. Được loại khỏi phạm vi quét. `report` đọc lần quét trong thư mục này. |
| `--verify` | So toàn bộ nội dung các file nghi trùng. |
| `--min-size`, `--min-folder` | Ngưỡng so nội dung (mặc định 1MB) và ngưỡng báo cặp thư mục (mặc định 10MB). |
| `--no-git` | Bỏ phần git. |
| `--disk-history <FILE>` | File lịch sử của `dono-cli disks`, chỉ đọc. Không ghi thì dùng file mặc định của `disks`. |
| `--no-disk-check` | Không kiểm tra ổ; gợi ý chỉ dựa vào chỗ trống. Khi có kiểm tra, chỉ ổ chứa các thư mục sẽ đọc bị hỏi SMART (`scan` có ghi thư mục, `compare`); `scan` không ghi thư mục và `report` kiểm tra mọi ổ. Các ổ khác chỉ được lấy thông tin nhận dạng (DISK-HEALTH.md §8.2). Lịch sử `--disk-history` không đọc được thì vẫn kiểm tra bằng lần đọc này, kèm một dòng cảnh báo. |
| `--read-failing-disks` | Vẫn đọc ổ nguy hiểm (§4.3). |
| `--parallel` | Đọc mọi ổ cùng lúc; chỉ nên dùng khi nguồn, cáp và các ổ ổn định. |
| `--json` | In `DupScanResult` dạng JSON; tiến độ đi ra stderr. |
| `--read-on <DRIVES>` | Chỉ `report`: chỉ mở file trên các ổ này, phải kèm `--no-git`. |
| `--save [PATH]` | Chỉ `compare`: ghi danh sách file chỉ có ở một bên. Chỉ ghi `--save` thì file là `Documents\DonO\so-sanh_<thời gian>.txt`; sau `--save` có thể ghi thư mục hoặc file như `--html`. |

Các file báo cáo (tên khi ghi vào thư mục; `<thời gian>` dạng `2026-12-13_14-30-05`, cùng một giá trị cho mọi file của một lần chạy):

| File | Nội dung |
|---|---|
| `trung-lap_<thời gian>.html` | Báo cáo một file, mở được khi không có mạng (CSP `default-src 'none'`). Tab: So sánh & gộp, Tổng quan (kèm cột tình trạng ổ và lối sang tab gợi ý), Gợi ý giữ/bỏ (mọi gợi ý ở §3.1: thư mục giữ, thư mục có thể xoá, lý do, mức đã so, lời nhắc về ổ, nút chép lệnh `dupes compare` khi chưa so toàn bộ; lọc theo ổ, đường dẫn, chỉ gợi ý đã so toàn bộ; địa chỉ `#goi-y` mở thẳng tab này), Thư mục giống hệt, Trùng một phần, File trùng, Thư mục build, Nghi hỏng, Git, File nén đã giải nén, Bỏ qua. Dòng nằm trên ổ có vấn đề có nhãn "Ổ X: nguy hiểm"; nhóm có lời nhắc thì hiện "Chú ý". |
| `o-dia_<thời gian>.html` | Báo cáo của lần kiểm tra ổ vừa chạy (như báo cáo của `disks`); báo cáo trùng dẫn tới đây. |
| `trung-lap_<thời gian>.csv` | Mọi nhóm file trùng, một dòng một bản (UTF-8 có BOM cho Excel). Báo cáo trùng ghi tên file này ở tab File trùng. |

Với `--html ket-qua.html`, ba file là `ket-qua.html`, `ket-qua_o-dia.html` và `ket-qua.csv`.

Thư mục `--out` giữ `index.bin` và `hashes.bin`: chỉ mục và bộ nhớ đệm mã băm, để `report` và lần quét sau không đọc lại. Khi thư viện được gọi không có `DupScanOptions.Report`, báo cáo vẫn ghi vào thư mục này với tên cũ `bao-cao.html` và `file-trung.csv`.

Màn hình in tổng số liệu, bảng tối đa 15 gợi ý lớn nhất (dung lượng, có thể xoá, giữ lại, đã so hết chưa, vì sao và lời nhắc), một dòng chỉ tới tab "Gợi ý giữ/bỏ" của báo cáo (nơi có đủ mọi gợi ý để xem lại sau), số cặp cần gộp, số file nghi hỏng, số dự án git có nhiều bản, rồi nhắc chạy `dupes compare` trước khi xoá.

Mã thoát (DESIGN §A5.3): 0 thành công; 1 lỗi (đường dẫn sai, ổ nguy hiểm bị từ chối, ổ ngừng phản hồi, chưa có lần quét, không ghi được kết quả); 3 `compare` thấy hai thư mục khác nhau; 10 người dùng bấm Ctrl+C (phần đã so được giữ lại).

`dono-cli dupes scan --help`, `dupes report --help`, `dupes compare --help` (hoặc `dono-cli help dupes scan`) có mục "CẦN NHẬP GÌ" và ví dụ.

## 6. Kiểm thử

### 6.1 Test tự động

- **`DonO.DupScan.Tests`** (module, không cần DonO.Core):
  - `DuplicateTests`, `FolderTests`, `GitTests`, `BuildFolderTests`: các bước ở §4.1 trên cây thư mục tạm và chỉ mục dựng trong bộ nhớ.
  - `DriveHealthTests`: chọn bản trên ổ tốt hơn dù ổ kia còn trống nhiều hơn; ổ chưa kiểm tra đứng giữa ổ tốt và ổ có vấn đề; lời nhắc khi mọi bản nằm trên ổ nguy hiểm hay nên xem lại; lời nhắc khi bên nên giữ nằm trên ổ có vấn đề; volume mang tình trạng chỉ khi đã kiểm tra; gợi ý tóm tắt đúng bản giữ, bản bỏ, dung lượng; `Scan` không đọc ổ nguy hiểm (không tạo cả thư mục kết quả) trừ khi được phép; `Report` từ chối ổ nguy hiểm nhưng chạy được với `ReadOn` các ổ khác; `Report` khi chưa quét.
  - `SuggestionTests`: cặp mà một bên chứa đủ bên kia được gợi ý, cặp cần gộp thì không; nhóm và cặp xếp chung theo dung lượng, lớn nhất trước, và bản tóm tắt cho CLI/app theo đúng thứ tự đó; trang HTML mang danh sách gợi ý và có tab `goi-y`.
- **`DonO.Cli.Tests`** (phần ghép):
  - `DupesCommandTests`: kết quả kiểm tra ổ thành `DriveHealth` (mức, tên ổ, phát hiện chính, bỏ phát hiện Info); `dupes scan` ghi báo cáo vào thư mục `--html`, tên kèm thời gian, file .csv cạnh nó và được báo cáo ghi tên, không ghi báo cáo vào `--out`, và không xoá file nào; `dupes report` dùng lại lần quét và ghi đúng file được chỉ định; `compare --save <thư mục>` ghi `so-sanh_<thời gian>.txt`; `report` khi chưa quét trả mã 1; `compare` trả 0 khi giống, 3 khi khác; kích thước sai và `--read-on` thiếu `--no-git` bị từ chối.
  - `HelpTests`: trợ giúp của `dupes scan`, `report`, `compare` có mục "CẦN NHẬP GÌ", các tuỳ chọn chính, ví dụ, và nói rõ không xoá gì; `scan` nói không ghi thư mục thì quét mọi ổ cố định; trợ giúp chung liệt kê `dupes`.

### 6.2 Kịch bản chạy thử

Cấu hình: Windows 10 hoặc 11, một thư mục mẫu có file trùng, thư mục giống hệt và cặp thư mục mà một bên chứa đủ bên kia. Với phần thư mục build, xem kịch bản ở BUILD-FOLDERS.md §10.2.

| Bước | Mong đợi |
|---|---|
| `dupes scan` trên thư mục mẫu nằm ở ổ được `disks` đánh giá "Nên xem lại" | Báo cáo gắn nhãn tình trạng ổ cho từng dòng trên ổ đó. Mọi gợi ý có lời nhắc "nên có một bản ở ổ ổn định". Trang tổng quan dẫn sang báo cáo ổ đĩa |
| Như trên, ổ ở mức "Nguy hiểm" | Dừng trước khi đọc hay ghi gì và báo ổ đó (§4.3). Chạy lại với `--read-failing-disks` thì quét được |
| `dupes report` sau `dupes scan` | Dùng lại chỉ mục và mã băm đã lưu, không quét lại. Với `--read-on <ổ> --no-git`, ổ không được liệt kê không bị mở file nào |
| Chỉ mục lớn (vài trăm nghìn file trở lên, nhiều ổ) | Tổng ba con số thừa (bản sao thừa; thừa trong phần mềm, thư viện, `.git`; thừa do build) bằng tổng phần thừa của mọi nhóm trùng |
| So file truyền qua `--disk-history` trước và sau | Không đổi |

## 7. Giới hạn và việc còn lại

- **GUI chưa nhớ lựa chọn** giữa các lần mở và chưa có bản tiếng Anh ([GUI.md](../GUI.md) §9).
- **Không có lệnh xoá.** Đây là chủ ý ở giai đoạn này (REQUIREMENTS D-07). Nếu sau này có, phải đi qua khu cách ly và journal như mọi thao tác dọn khác (DESIGN Phần B), và vẫn từ chối xoá bản duy nhất còn lại trên ổ ổn định.
- **Báo cáo chỉ có tiếng Việt.**
- **Lệnh `compare` chưa bỏ qua file build** (BUILD-FOLDERS.md §8).

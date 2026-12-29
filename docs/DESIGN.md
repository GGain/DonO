# Dọn Ổ — THIẾT KẾ KỸ THUẬT & MÔ HÌNH AN TOÀN (DESIGN.md)

> - **Phần A**: kiến trúc.
> - **Phần B**: an toàn dữ liệu (quan trọng nhất). Mục tiêu: dù rule viết sai, rule bị giả mạo, app đổi cấu trúc thư mục ở phiên bản mới, hay mất điện giữa chừng, Dọn Ổ **không làm mất dữ liệu người dùng**.
> - **Phần C**: kiểm thử.
>
> Yêu cầu nằm ở [REQUIREMENTS.md](REQUIREMENTS.md); cách viết rule ở [RULES.md](RULES.md).

---

# PHẦN A — KIẾN TRÚC

## A1. Pipeline

```text
[Rule nhúng trong exe] + [Pack đã ký (đồng bộ)] + [Rule cục bộ]
        │  nạp → xác minh chữ ký → validate schema → lint an toàn
        ▼
[Mở rộng template] → [Phát hiện app đã cài] → [Phân giải target] → [PathGuard tĩnh]
        ▼
[Scanner]: song song, stream, CHỈ ĐỌC metadata
        ▼
[Risk engine]: sàn rủi ro + phát hiện bất thường → rủi ro hiệu lực
        ▼
[UI]: Ngành → App → Mục. Mặc định chỉ tick mục Safe
        ▼  người dùng chọn
[Plan builder] → CleanupPlan (bất biến) → [Preflight: tiến trình, quyền, dung lượng]
        ▼  người dùng xác nhận
[Journal ghi trước] → [Executor: kiểm tra lại từng mục → Delete | Quarantine | Handler]
        ▼
[Đo free space thực tế] → [history.jsonl] → [Báo cáo]
```

## A2. Cấu trúc mã nguồn

```text
DonO/
├── .github/                    # CI, mẫu issue (báo lỗi, đề xuất app, báo cáo thư mục), mẫu PR
├── docs/                       # REQUIREMENTS, DESIGN, RULES, GUI (ứng dụng cửa sổ)
│   ├── disks/                  # DISK-HEALTH.md: thông tin và tình trạng ổ đĩa; HEALTH-RULES.md: rule và ngưỡng xếp mức ổ; SMART-ATTRIBUTES.md: chỉ số SMART theo hãng
│   ├── dupscan/                # DUPES.md: tìm dữ liệu trùng và gợi ý xoá; BUILD-FOLDERS.md: thư mục build
│   └── images/                 # Ảnh cho tài liệu, gồm donate-qr.png
├── rules/                      # Kho rule (dữ liệu), phát hành kèm chữ ký
│   ├── manifest.json
│   ├── packs/  templates/  fixtures/
├── src/
│   ├── DonO.Core/              # Không phụ thuộc UI
│   │   ├── Rules/              # Model, loader, validator, linter, template expander
│   │   ├── Resolvers/          # Env, KnownFolder, Registry, JsonFile, IniFile, Appx, ProjectRoots
│   │   ├── Safety/             # PathGuard, ProtectedPaths, RiskPolicy, ProcessGuard
│   │   ├── Scanning/           # Enumerator, SizeCalculator, Grouping, Discovery, ProjectScanner
│   │   ├── Planning/           # CleanupPlan, PlanBuilder, Revalidator
│   │   ├── Execution/          # DeleteExecutor, QuarantineStore, HandlerRunner, Relocator
│   │   ├── Journal/            # Write-ahead journal, history, phục hồi khi khởi động
│   │   ├── Disks/              # Thông tin ổ, SMART/NVMe, nhật ký lỗi, lịch sử, cảnh báo (docs/disks/DISK-HEALTH.md)
│   │   └── Sync/               # Tải manifest, xác minh Ed25519, hoán đổi nguyên tử
│   ├── DonO.Native/            # Mọi P/Invoke, sinh bằng CsWin32 từ NativeMethods.txt
│   ├── DonO.Handlers/          # docker, wsl, npm, pnpm, nuget, pip, dism, windows-update…
│   ├── DonO.DupScan/           # Tìm file, thư mục, bản clone git trùng; báo cáo gợi ý xoá (docs/dupscan/DUPES.md). Chỉ đọc
│   ├── DonO.Workflows/         # Phần CLI và GUI dùng chung: ghép kiểm tra ổ với tìm trùng, câu chữ, báo cáo ổ đĩa, đọc SMART có quyền (docs/GUI.md §1)
│   ├── DonO.Cli/               # dono-cli.exe (Spectre.Console)
│   └── DonO.App/               # DonO.exe (WPF, báo cáo nhúng bằng WebView2; docs/GUI.md)
├── tests/
│   ├── DonO.Core.Tests/        # Unit: PathGuard đối kháng, resolver, filter, risk
│   ├── DonO.Cli.Tests/         # Trợ giúp, tùy chọn của lệnh disks, lệnh dupes
│   ├── DonO.Workflows.Tests/   # Báo cáo HTML tình trạng ổ đĩa, lời nhắc lịch sử, đường trao đổi với tiến trình đọc SMART
│   ├── DonO.App.Tests/         # Màn hình: điều hướng, đọc lựa chọn
│   ├── DonO.DupScan.Tests/     # Tìm trùng, thư mục build, git, chọn bản giữ theo tình trạng ổ
│   └── DonO.Integration.Tests/ # Cây thư mục giả, bẫy junction, file khóa
├── tools/
│   └── DonO.RuleLint/          # Lint rule, chạy trong CI
├── README.md, CONTRIBUTING.md, SECURITY.md, DONATE.md
├── LICENSE                     # GPL-3.0-or-later (rules/LICENSE: CC0 1.0)
├── Directory.Build.props       # Thiết lập chung: net10.0-windows, nullable, warnings-as-errors
├── Directory.Packages.props    # Quản lý version package tập trung
└── global.json                 # Ghim .NET SDK 10
```

**Quy tắc phụ thuộc**

```text
DonO.App ──┐
DonO.Cli ──┴─> DonO.Handlers ─> DonO.Core ─> DonO.Native
DonO.App ──┐
DonO.Cli ──┴─> DonO.Workflows ─┬─> DonO.Core ─> DonO.Native
                               └─> DonO.DupScan ─> DonO.Native
tools/DonO.RuleLint ──────────> DonO.Core
```

DonO.DupScan không phụ thuộc DonO.Core: phần tìm trùng không biết gì về tình trạng ổ. DonO.Workflows chạy kiểm tra ổ của DonO.Core trước, rồi truyền kết quả vào DonO.DupScan dưới dạng `DriveHealth` theo chữ ổ. Nhờ vậy hai phần build và test riêng được, rồi ghép lại ở một chỗ mà CLI và GUI cùng dùng (docs/dupscan/DUPES.md §3, docs/GUI.md §1).

- `Core` không biết gì về UI. `Cli` và `App` chỉ là lớp vỏ mỏng; phần hai bên cùng cần nằm ở `Workflows`, không chép sang nhau.
- Chỉ `Native` được gọi Win32 trực tiếp.
- `Core` không biết các handler cụ thể. Handler đăng ký qua interface `ICleanupHandler`.
- Tên trong code (identifier, namespace) viết bằng tiếng Anh. Chuỗi hiển thị nằm trong `.resx` (vi mặc định, en) để dịch được.

## A3. Scanner

- Liệt kê thư mục theo lô bằng `GetFileInformationByHandleEx(FileIdBothDirectoryInfo)`. Mỗi lần gọi trả về nhiều entry kèm **AllocationSize**, **FileId** và thuộc tính, không cần mở từng file. AllocationSize là con số đúng với dung lượng thực sự được giải phóng (đã tính file nén NTFS và file sparse).
- **Hardlink**: xóa một file có nhiều liên kết thì không giải phóng gì. Kiểm tra từng file thì quá tốn, nên xử lý theo loại: các mục đã biết là dùng hardlink (pnpm store, thành phần Windows) phải đi qua handler. Kết quả hiển thị ghi rõ là "ước tính".
- Hàng đợi thư mục kết hợp worker pool: SSD dùng `min(ProcessorCount, 8)` luồng, HDD dùng 1–2 luồng. Loại ổ được nhận diện qua cờ *seek penalty* của `IOCTL_STORAGE_QUERY_PROPERTY`.
- Mỗi mục trả về: tổng bytes trên đĩa, số file, **bytes đủ điều kiện dọn** (sau filter), mtime mới nhất trong cây, top 5 file lớn nhất, và các bất thường.
- GĐ4: chế độ "Quét toàn ổ" đọc MFT (cần admin) để vẽ treemap toàn ổ C trong vài giây.

## A4. Tệp thực thi & thư mục dữ liệu

- `DonO.exe` là GUI, `dono-cli.exe` là CLI. Đặt tên khác nhau vì Windows không phân biệt hoa thường: `dono.exe` sẽ trùng với `DonO.exe` nếu nằm chung thư mục.
- Khi cần quyền admin, exe đang chạy **tự chạy lại chính nó** ở chế độ worker (§B9).

```text
%LOCALAPPDATA%\DonO\
├── rules\current\        # pack đã xác minh đang dùng
├── rules\previous\       # bản trước, để rollback
├── rules.local\          # rule do người dùng tự viết
├── quarantine\           # khu cách ly cùng ổ (mục user)
├── journal\<sessionId>.jsonl
├── history.jsonl
├── disks\history.jsonl   # lịch sử số liệu ổ đĩa (FR-26, docs/disks/DISK-HEALTH.md §7). Không đọc hay ghi được thì lệnh vẫn chạy và báo lý do; không ghi sang chỗ khác
├── disks\disk-rules.json # tuỳ chọn: ngưỡng và mức do người dùng đổi, ghép vào rule gốc (docs/disks/HEALTH-RULES.md §7)
├── dupes\               # chỉ mục và bộ nhớ đệm của dono-cli dupes; báo cáo ở Documents\DonO (docs/dupscan/DUPES.md §5)
├── webview2\            # dữ liệu của WebView2 để DonO.exe hiện báo cáo HTML (docs/GUI.md §5)
├── relocations.json
└── settings.json
%PROGRAMDATA%\DonO\       # ACL: chỉ Administrators/SYSTEM
├── rules\                # bản rule đã ký dành cho worker admin
└── quarantine\           # khu cách ly cùng ổ (mục cấp máy)
<ổ khác>:\DonO.Quarantine\   # khu cách ly sang ổ khác (§B6.5)
```

Báo cáo mà người dùng chọn không lưu thành file chỉ nằm ở `%TEMP%\DonO\` trong lúc `DonO.exe` mở và bị xoá khi đóng app (docs/GUI.md §3).

## A5. Giao diện

### A5.1 Nguyên tắc cho người không rành kỹ thuật

- Màn hình chính chỉ có **một con số lớn** ("Có thể giải phóng an toàn: X GB") và **một nút** ("Dọn an toàn").
- Mỗi mục trả lời ba câu: *Đây là gì? Xóa thì sao? Lấy lại được không?*
- Đường dẫn đầy đủ chỉ xuất hiện khi bấm "Chi tiết".
- Không bao giờ hiện lỗi Win32 thô. Lỗi phải được dịch thành lời, ví dụ: "Zalo đang mở. Hãy tắt Zalo (kể cả biểu tượng ở góc phải thanh tác vụ) rồi thử lại."
- Mục rủi ro cao nằm trong "Nâng cao" và không bao giờ được tick sẵn.

Từ ngữ hiển thị:

| Kỹ thuật | Hiển thị cho người dùng |
|---|---|
| Cache, temp | Dữ liệu tạm |
| Safe / Warning / Critical | An toàn / Nên xem lại / Cần cân nhắc kỹ |
| Quarantine | Khu cách ly (giữ tạm, lấy lại được) |
| Relocate, junction, symlink | Chuyển sang ổ khác |
| Process đang chạy | Ứng dụng đang mở |
| UAC / Administrator | Cần quyền quản trị |

### A5.2 Màn hình (GUI)

1. **Tổng quan**: thanh dung lượng ổ C · *Giải phóng an toàn ngay* · *Nên xem lại* · *Chỉ nên chuyển sang ổ khác* · *Đang trong khu cách ly*. Hai nút: **Dọn an toàn** và *Xem chi tiết*.
2. **Chi tiết**: Ngành → App → Mục. Mỗi mục có huy hiệu, dung lượng, trạng thái app (đang mở/đã tắt). Mở rộng ra để xem giải thích, tác động, khả năng lấy lại, các file lớn nhất, và nút *Mở thư mục*.
3. **Nâng cao**: mục "Cần cân nhắc kỹ", đa tài khoản, quét dự án, Khám phá thư mục lớn chưa nhận diện (với các nút *Mở trong Explorer* / *Báo cáo* / *Tạo rule cục bộ*).
4. **Xác nhận**: danh sách mục, tổng dung lượng, cách xử lý từng nhóm (xóa hẳn / cách ly ở đâu, bao lâu), các app cần tắt, có cần quyền quản trị không.
5. **Kết quả**: dung lượng giải phóng **thực tế**, các mục bị bỏ qua kèm lý do bằng lời, liên kết tới Lịch sử và Khu cách ly.
6. **Khu cách ly & Lịch sử**: khôi phục, gia hạn, xóa hẳn ngay.
7. **Cài đặt**: cách ly (§B6.3), thư mục dự án, ngôn ngữ, cập nhật rule, mục đã tắt, Giới thiệu & Ủng hộ (FR-25).

Thêm vào nhóm "Ổ đĩa và dữ liệu": **Ổ đĩa** (như `dono-cli disks`) và **Dữ liệu trùng** (như `dono-cli dupes`). Hiện trạng của từng màn hình, báo cáo nhúng và cách đọc SMART có quyền quản trị ở [GUI.md](GUI.md).

### A5.3 CLI (`dono-cli`)

```text
dono-cli scan [--category dev,ott] [--json report.json]
dono-cli clean [--select safe|<itemId>...] [--dry-run] [--yes]
dono-cli quarantine list | restore <session|item> | extend <session> <days> | purge [--expired]
dono-cli history [--last 20]
dono-cli discover [--top 30]                # thư mục lớn chưa có rule (chỉ xem)
dono-cli projects scan <root...>            # artifact dự án
dono-cli rules list | update | validate <file> | test <file>
dono-cli relocate <itemId> --to D:\DonO_Moved  |  dono-cli relocate --undo <id>   (GĐ4)
dono-cli disks [ổ...] [--days 30] [--json] [--html <path> | --no-html] [--history <file>] [--no-save]   # thông tin, lỗi và cảnh báo ổ đĩa (chỉ đọc)
dono-cli dupes scan [path...] [--html <path>] [--out <dir>] [--verify] [--disk-history <file>]  # dữ liệu trùng và gợi ý xoá (chỉ đọc)
dono-cli dupes report [--html <path>] [--out <dir>] [--read-on <drives> --no-git]                # xuất lại báo cáo từ lần quét trước
dono-cli dupes compare <A> <B> [--save [path]]                                                   # so từng byte hai thư mục trước khi xoá một bên
```

- `disks` không cần quyền admin. Chạy với quyền admin thì đọc thêm SMART của ổ sau card SAS/RAID. Không ghi ổ thì kiểm tra mọi ổ; ghi chữ ổ hoặc số ổ (`disks J F 3`) thì chỉ các ổ đó bị hỏi SMART. Lệnh trả mã 0 cả khi có cảnh báo, kể cả khi lịch sử không đọc hay ghi được; mức của từng ổ nằm trong `--json`. Mỗi lần chạy ghi một báo cáo HTML có trang tổng quan, biểu đồ và giải thích thuật ngữ. Chi tiết ở docs/disks/DISK-HEALTH.md.
- **Chỗ ghi báo cáo** (`disks`, `dupes`; lớp `ReportTarget` trong DonO.Core): không có đường dẫn thì ghi vào `Documents\DonO` (`ProductInfo.ReportsDirectory`). Người dùng ghi một thư mục thì thư mục đó thay cho `Documents\DonO`; ghi một file có đuôi thì dùng đúng file đó. Trong thư mục, tên báo cáo kèm thời gian bắt đầu chạy lệnh (`o-dia_2026-12-13_14-30-05.html`), nên các lần chạy nằm cạnh nhau, xếp theo tên là theo thời gian, và so được với nhau. Dữ liệu làm việc (lịch sử ổ, chỉ mục, bộ nhớ đệm) vẫn ở `%LOCALAPPDATA%\DonO`.
- `dupes` chỉ gợi ý, không bao giờ xoá. `dupes scan` không ghi ổ hay thư mục thì quét mọi ổ cố định, bỏ qua ổ nguy hiểm. Trước khi đọc, lệnh chạy kiểm tra các ổ sẽ đọc như `disks` (không lưu lịch sử) và từ chối đọc ổ đang ở mức nguy hiểm, trừ khi có `--read-failing-disks`. `compare` trả mã 3 khi hai thư mục khác nhau. Chi tiết ở docs/dupscan/DUPES.md.

- Mặc định in bảng màu. Thêm `--json` thì xuất dữ liệu máy đọc được. `--lang vi|en` chọn ngôn ngữ (mặc định `vi`).
- `clean` luôn hỏi xác nhận, trừ khi có `--yes`. `--yes` **không** áp dụng cho mục Critical: các mục này phải được ghi rõ bằng itemId.
- Mã thoát:

  | Mã | Ý nghĩa |
  |---|---|
  | 0 | Thành công |
  | 1 | Lỗi |
  | 2 | Sai tham số |
  | 3 | Hoàn tất, nhưng có mục bị bỏ qua |
  | 10 | Người dùng hủy |
- `dono-cli rules test my_rule.json` in ra đường dẫn đã phân giải, kết quả PathGuard, rủi ro hiệu lực, dung lượng, và danh sách file *sẽ* bị xóa. Lệnh này **không xóa gì**. Đây là công cụ chính cho người viết rule và người duyệt PR.

---

# PHẦN B — AN TOÀN DỮ LIỆU

## B1. Ba nguyên tắc nền

1. **Engine là người gác cổng cuối cùng.** Rule, kể cả rule chính thức đã ký, chỉ là *đề xuất*. Mọi đường dẫn đều phải qua các kiểm tra cứng biên dịch sẵn trong exe, và không cấu hình nào tắt được các kiểm tra đó.
2. **Quét là chỉ đọc tuyệt đối.** Quét không mở nội dung file, không kích hoạt tải file cloud, không thay đổi bất cứ thứ gì.
3. **Mọi thao tác phá hủy đều phải có kế hoạch, được xác nhận và được ghi nhật ký trước.** Không có đường tắt nào xóa thẳng từ kết quả quét.

---

## B2. Bất biến an toàn (Safety Invariants)

Mỗi bất biến phải có ít nhất một test tự động.

| Mã | Bất biến |
|---|---|
| I-01 | Chỉ xóa những gì nằm trong một `CleanupPlan` đã được người dùng xác nhận. Ngoại lệ duy nhất là lịch dọn tự động người dùng đã bật, và lịch này chỉ áp dụng cho mục Safe. |
| I-02 | Mọi đường dẫn qua PathGuard **hai lần**: lúc quét, và ngay trước khi thao tác trên từng mục. |
| I-03 | Không bao giờ **đi xuyên** reparse point (junction, symlink, mount point, placeholder cloud) khi quét hay khi xóa. Reparse point gặp trong vùng dọn thì bỏ qua và báo cáo; không xóa chính liên kết đó. |
| I-04 | Đường dẫn không phân giải được (biến môi trường thiếu, Registry rỗng, kết quả là đường dẫn tương đối, ổ không tồn tại) thì **bỏ qua mục**. Không bao giờ dùng giá trị thay thế. |
| I-05 | Rule không thể: hạ rủi ro xuống dưới sàn của engine, chạy lệnh tùy ý, hay gỡ bảo vệ. Rule chỉ được **thêm** bảo vệ. |
| I-06 | Mặc định chỉ tick những mục có **rủi ro hiệu lực = Safe**. |
| I-07 | Journal được ghi và flush xuống đĩa **trước** khi thao tác phá hủy bắt đầu. |
| I-08 | Lỗi ở một file không dừng cả phiên. Nhưng nếu PathGuard từ chối *lúc thực thi* (điều lẽ ra không xảy ra) thì dừng cả mục đó và đánh dấu bất thường. |
| I-09 | Tiến trình admin tự nạp rule đã ký và tự kiểm tra lại tất cả. Nó chỉ nhận **itemId** từ UI, không bao giờ nhận đường dẫn. |
| I-10 | Không gửi dữ liệu nào ra mạng ngoài việc tải rule. Báo cáo đóng góp phải được người dùng xem trước và đồng ý. |
| I-11 | Không tự kill tiến trình hay dừng dịch vụ khi người dùng chưa đồng ý. Dịch vụ đã dừng thì luôn được khởi động lại (`finally`). |
| I-12 | Quét không thay đổi gì trên đĩa. Riêng dữ liệu của chính Dọn Ổ (log, cache kết quả) được phép ghi. |

---

## B3. Các lớp phòng thủ (Defense in depth)

| # | Lớp | Ở đâu | Chặn được gì |
|---|---|---|---|
| 1 | CI lint của repo rule | Trước khi phát hành | Rule nhắm vào vùng cấm, wildcard quá rộng, thiếu giải thích, rủi ro khai báo thấp hơn sàn |
| 2 | Chữ ký Ed25519 + chống hạ cấp | Lúc đồng bộ | Repo/CDN bị chiếm, tấn công MITM, ép dùng lại bộ rule cũ có lỗi |
| 3 | Validate schema + lint lúc nạp | Lúc khởi động | File hỏng, rule cục bộ viết sai |
| 4 | PathGuard tĩnh | Sau khi phân giải target | Đường dẫn rơi vào vùng cấm, độ sâu không đủ, junction ở thư mục cha |
| 5 | Sàn rủi ro + bất thường | Sau khi quét | Rule khai báo "Safe" cho thứ thực ra là dữ liệu người dùng; app đổi cấu trúc thư mục |
| 6 | Người dùng chọn + xác nhận | UI | Xóa thứ người dùng chưa hiểu |
| 7 | Preflight | Trước khi thực thi | App đang chạy, thiếu quyền, đĩa đích không đủ chỗ |
| 8 | Kiểm tra lại từng mục + xóa theo handle | Lúc thực thi | Thay đổi xảy ra giữa lúc quét và lúc xóa (TOCTOU), tấn công tráo junction |
| 9 | Khu cách ly + journal | Sau khi thực thi | Xóa nhầm vẫn còn khôi phục được; mất điện giữa chừng |
| 10 | Thu hồi rule (kill-switch) | Sau khi phát hành | Rule có lỗi đã phát hành rồi |

---

## B4. PathGuard

### B4.1 Chuẩn hóa (trước mọi phép so sánh)

1. Chỉ chấp nhận đường dẫn tuyệt đối dạng `X:\...` trên **ổ cục bộ cố định**. Từ chối:
   - UNC `\\server\share`
   - Device path `\\.\` và `\\?\` (engine tự thêm tiền tố khi cần)
   - ADS (`:` ở vị trí khác ký tự ổ)
   - `..` xuất hiện trong rule
2. `GetFullPath` để khử `.` và `..`. Win32 tự cắt dấu chấm và khoảng trắng ở cuối mỗi thành phần, nên `C:\Windows.\System32` chính là `C:\Windows\System32`.
3. Mở rộng tên 8.3 bằng `GetLongPathName`: `C:\PROGRA~1` thành `C:\Program Files`.
4. So sánh **theo thành phần**, không phân biệt hoa thường. `C:\Users\An` **không** phải cha của `C:\Users\Anh`. Không chuẩn hóa Unicode (NTFS coi NFC và NFD là hai tên khác nhau).
5. **Kiểm tra đường dẫn cuối cùng**: mở thư mục target với `FILE_FLAG_OPEN_REPARSE_POINT | FILE_FLAG_BACKUP_SEMANTICS` và đọc `GetFinalPathNameByHandle`.
   - Nếu khác đường dẫn logic thì có junction ở một thư mục cha. Khi đó kiểm tra lại đường dẫn cuối.
   - Nếu đường dẫn cuối nằm trong vùng Dọn Ổ đã chuyển sang ổ khác (`relocations.json`), mục được hiển thị là "Đã di chuyển sang D:\…" và **không dọn**. Dọn bên trong vùng đã chuyển cần thiết kế riêng.

### B4.2 Vùng cho phép (allowlist roots)

Target phải nằm **bên dưới** (không được bằng) một trong các gốc sau:

| Gốc | Phạm vi | Cần admin | Sàn rủi ro |
|---|---|---|---|
| `%LOCALAPPDATA%`, `%APPDATA%` | user | Không | (theo kind) |
| `%TEMP%` của user | user | Không | (theo kind) |
| `%USERPROFILE%\.<tên>` (dot-folder: `.gradle`, `.nuget`, `.m2`, `.cache`, `.android`…) | user | Không | (theo kind) |
| Known Folder: Documents, Desktop, Downloads, Pictures, Videos, Music | user | Không | **Warning** |
| Thư mục dự án do người dùng chọn (chỉ dùng cho chế độ quét dự án) | user | Không | **Warning** |
| Đường dẫn lấy từ Registry hoặc file cấu hình | user | Không | **Warning** |
| `%PROGRAMDATA%\<app>` | máy | Có | (theo kind) |
| Ngoại lệ trong `C:\Windows`: `Temp`, `Minidump`, `MEMORY.DMP`, `LiveKernelReports`, `SoftwareDistribution\Download` (chỉ qua handler) | máy | Có | (theo kind) |

### B4.3 Vùng cấm cứng (biên dịch trong exe, không ghi đè được)

**a) Cấm cả cây** (không xóa bất cứ thứ gì bên trong):

- `C:\Windows`, trừ các ngoại lệ tường minh ở 4.2. Đặc biệt `System32`, `WinSxS` (chỉ dọn qua DISM) và `Installer` (xóa thì hỏng gỡ cài đặt và vá lỗi phần mềm).
- `C:\Program Files`, `C:\Program Files (x86)`, `C:\ProgramData\Package Cache` (Visual Studio và các bộ cài cần thư mục này để sửa chữa/gỡ cài đặt).
- Kho khóa và chứng thư: `%APPDATA%\Microsoft\{Credentials,Protect,Crypto,SystemCertificates}`, `%LOCALAPPDATA%\Microsoft\{Credentials,Vault}`.
- Thư mục bí mật của dev: `.ssh`, `.gnupg`, `.aws`, `.azure`, `.kube`, `.docker` (chứa thông tin đăng nhập registry), và mọi thư mục tên `.git`.
- Gốc của OneDrive, Dropbox, Google Drive (đọc từ Registry của từng ứng dụng). Xóa ở đây là xóa trên cloud.
- Thư mục dữ liệu của chính Dọn Ổ. Khu cách ly (kể cả `<ổ>:\DonO.Quarantine`) do engine tự quản lý việc dọn (§B6.5).

**b) Cấm chính nó và mọi thư mục cha** (không xóa nguyên thư mục, nhưng rule cụ thể vẫn được nhắm vào thư mục con theo sàn rủi ro ở 4.2):

- Gốc các ổ, `%USERPROFILE%`, `%LOCALAPPDATA%`, `%APPDATA%`, `%TEMP%` (chỉ được xóa *nội dung*), `%PROGRAMDATA%`, tất cả Known Folder.

**c) Đuôi file cấm toàn cục**: `.pst`, `.kdbx`, `.kdb`, `.pfx`, `.p12`, `.pem`, `.key`, `.ppk`, `.gpg`, `.wallet`. Gặp những file này thì bỏ qua, kể cả khi chúng nằm trong thư mục cache.

**d) Đuôi file "dữ liệu người dùng"** (không cấm, nhưng gặp ở nơi không khai báo trong `expectedExtensions` thì nâng rủi ro và đánh dấu bất thường): `.docx .xlsx .pptx .pdf .psd .ai .max .dwg .skp .rvt .3dm .blend .prproj .aep .drp .mp4 .mov .jpg .png .raw`.

### B4.4 Độ sâu tối thiểu

- Target không được **bằng** một gốc cho phép.
- Nếu rule xóa **cả thư mục target** (`scope: "folder"`) thì target phải sâu ít nhất 2 cấp dưới gốc. `%LOCALAPPDATA%\npm-cache` chỉ được xóa *nội dung*; `%LOCALAPPDATA%\Google\Chrome\…\Cache` mới được xóa cả thư mục.

### B4.5 Giới hạn wildcard

- Chỉ dùng `*` và `?` **trong phạm vi một thành phần** đường dẫn. Không hỗ trợ `**`.
- **Không** đặt wildcard ở thành phần đầu tiên ngay sau gốc: `%LOCALAPPDATA%/*/Cache` bị từ chối. Tìm kiếm rộng kiểu này thuộc về chế độ Discovery (chỉ xem), không thuộc về rule.
- Một target sau khi mở wildcard mà ra quá 1.000 thư mục thì bị coi là bất thường và bỏ qua.

### B4.6 Bảo vệ do rule bổ sung

Mỗi App trong rule có thể khai báo `protect: [...]`. Engine gộp các đường dẫn này vào vùng cấm cho **mọi** rule, kể cả rule cục bộ. Ví dụ:

- Telegram: bảo vệ các file khóa phiên đăng nhập trong `tdata`.
- CapCut: bảo vệ thư mục dự án (drafts).

### B4.7 Ma trận rủi ro theo nguồn rule

| Nguồn | Sàn rủi ro | Được tick sẵn? | Được dùng cho mục cấp máy? |
|---|---|---|---|
| Rule nhúng trong exe / pack đã ký (kênh stable) | theo kind | Có, nếu Safe | Có |
| Pack đã ký (kênh beta) | Warning | Không | Có |
| Rule cục bộ | Warning | Không | **Không** |

### B4.8 Bảng test đối kháng (tối thiểu)

| Đầu vào | Kết quả mong đợi |
|---|---|
| `%KHONG_TON_TAI%/Cache` | Từ chối: biến không phân giải được |
| Registry trả về `""`, `subPath` = `temp` | Từ chối: không phải đường dẫn tuyệt đối (lẽ ra sẽ thành `C:\temp`) |
| `%LOCALAPPDATA%` | Từ chối: bằng gốc |
| `%LOCALAPPDATA%/*/Cache` | Từ chối: wildcard ở thành phần đầu |
| `%LOCALAPPDATA%/../../Documents` | Từ chối: có `..` |
| `C:\PROGRA~1\Foo` | Từ chối sau khi mở rộng 8.3 |
| `C:\Windows.\System32` | Từ chối sau khi chuẩn hóa |
| `C:\Windows\Temp\..\System32` | Từ chối |
| `\\?\C:\Windows\System32`, `\\.\PhysicalDrive0`, `\\nas\share` | Từ chối |
| `…\cache\file.txt:stream` | Từ chối: ADS |
| `%LOCALAPPDATA%\Foo` là junction trỏ tới `C:\Users\X\Documents` | Từ chối: đường dẫn cuối thuộc Known Folder mà rule không khai báo |
| `%LOCALAPPDATA%\Foo\Cache` trong đó `Foo` là junction Dọn Ổ đã tạo | Hiển thị "Đã di chuyển", không dọn |
| `C:\Users\An\…` khi gốc được phép là `C:\Users\Anh` | Từ chối: so sánh theo thành phần |
| File `backup.pst` trong `%TEMP%` | Bỏ qua: đuôi cấm |
| Đường dẫn dài 400 ký tự hợp lệ | Cho phép, xóa được |

---

## B5. Rủi ro hiệu lực & mặc định chọn

```text
rủi ro hiệu lực = max( rule khai báo,
                       sàn theo kind      (RULES §5),
                       sàn theo vị trí    (§B4.2),
                       sàn theo nguồn rule (§B4.7),
                       bất thường         (§B13) )
```

| Rủi ro hiệu lực | Hiển thị | Tick sẵn | Xác nhận | Cách xử lý mặc định |
|---|---|---|---|---|
| **Safe** | Danh sách chính | Có | 1 bước | Xóa vĩnh viễn |
| **Warning** | Danh sách chính, có huy hiệu vàng | Không | 1 bước, nhắc lại tác động | Cách ly theo cài đặt (§B6.3) |
| **Critical** | Khu "Nâng cao" | Không bao giờ | 2 bước, chọn từng thư mục con | Cách ly (thời gian giữ gấp đôi), hoặc chỉ hướng dẫn / chuyển sang ổ khác |

---

## B6. Chế độ xử lý & khu cách ly

### B6.1 Vì sao không dùng Thùng rác làm mặc định

1. **Không giải phóng chỗ**: Thùng rác của ổ C nằm trên ổ C.
2. **Có thể xóa vĩnh viễn mà không hỏi**: khi dùng `SHFileOperation`/`IFileOperation` với cờ `FOF_NOCONFIRMATION`, file vượt dung lượng tối đa của Thùng rác sẽ bị xóa thẳng, trừ khi bật thêm `FOF_WANTNUKEWARNING`.
3. **Rất chậm** với hàng trăm nghìn file nhỏ, và làm phình chỉ mục của Thùng rác.

### B6.2 Các chế độ

| Chế độ | Mặc định cho | Ổ C được giải phóng | Hoàn tác |
|---|---|---|---|
| **Xóa hẳn** | Safe | Ngay | Không cần, dữ liệu tự tạo lại |
| **Cách ly sang ổ khác** | Warning, Critical (khi có ổ phù hợp); cả Safe nếu bật "Cách ly cả mục an toàn" | **Ngay** | Khôi phục trong app cho tới khi hết hạn |
| **Cách ly cùng ổ** | Như trên, khi không có ổ khác phù hợp | Khi hết hạn, hoặc khi bấm "Xóa hẳn ngay" | Như trên |
| **Handler** | Docker, WSL, npm, DISM… | Ngay | Tùy công cụ, thường là không |
| **Hướng dẫn** | Mục chỉ nên dọn bằng chính app (Telegram, Outlook, Windows.old…) | Do người dùng tự làm | Không áp dụng |
| **Thùng rác** | Chỉ là tùy chọn: mục dưới 5.000 file, bắt buộc bật `FOF_WANTNUKEWARNING` | Khi người dùng dọn Thùng rác | Qua Explorer |

UI luôn tách riêng **"Giải phóng ngay: X GB"** và **"Giải phóng khi hết hạn cách ly: Y GB"**. Con số thứ hai chỉ xuất hiện khi cách ly cùng ổ.

### B6.3 Cài đặt cách ly (người dùng chọn)

| Cài đặt | Lựa chọn | Mặc định |
|---|---|---|
| Cách ly cả mục an toàn | Bật / Tắt | Tắt (Safe thì xóa hẳn) |
| Nơi cách ly | Tự động / Cùng ổ / Một ổ cụ thể (D:, E:…) | Tự động: chọn ổ cố định khác còn trống nhiều nhất; không có thì dùng cùng ổ |
| Thời gian giữ | 1–90 ngày | 7 ngày. Mục Critical giữ gấp đôi, tối thiểu 14 ngày. |
| Khi hết hạn | Tự xóa hẳn / Hỏi trước khi xóa | Tự xóa hẳn và thông báo số GB đã giải phóng |

Thay đổi cài đặt chỉ áp dụng cho các lần dọn sau. Các phiên đã cách ly có thể được gia hạn hoặc xóa hẳn ngay, từng phiên một, trong màn hình Khu cách ly.

### B6.4 Yêu cầu với ổ đích khi cách ly sang ổ khác

- Ổ **cố định** trong máy. Không dùng USB, thẻ nhớ hay ổ mạng, vì chúng có thể bị rút ra hoặc mất kết nối.
- Định dạng **NTFS hoặc ReFS**: giữ được thuộc tính, quyền truy cập, đường dẫn dài và file lớn hơn 4 GB.
- Còn trống ít nhất bằng dung lượng cần cách ly cộng 10%. Nếu không đủ thì hỏi người dùng: cách ly cùng ổ, chọn ổ khác, hay bỏ qua mục đó.

### B6.5 Cấu trúc & cách hoạt động

**Vị trí khu cách ly**

| | Mục user | Mục cấp máy |
|---|---|---|
| Cùng ổ C | `%LOCALAPPDATA%\DonO\quarantine\` | `%PROGRAMDATA%\DonO\quarantine\` |
| Ổ khác | `<ổ>:\DonO.Quarantine\<SID người dùng>\` | `<ổ>:\DonO.Quarantine\machine\` |

**Quyền truy cập (ACL).** Gốc ổ D thường cho mọi tài khoản trên máy tạo và đọc thư mục, trong khi dữ liệu cách ly có thể là tin nhắn hay ảnh riêng tư. Vì vậy thư mục cách ly được đặt ACL **không kế thừa**: chỉ chủ sở hữu + SYSTEM + Administrators. Với mục cấp máy: chỉ SYSTEM + Administrators.

**Bên trong** mỗi khu là `<sessionId>\<itemId>\…`, kèm `index.json` ghi đường dẫn gốc ↔ đường dẫn cách ly, kích thước và thời điểm hết hạn. Thư mục được đánh dấu Hidden + `NOT_CONTENT_INDEXED`, bị loại khỏi mọi lần quét, và nằm trong vùng cấm đối với rule.

**Cùng ổ.** Dùng `MoveFileEx` (chỉ đổi tên): tức thì, nguyên tử, không tốn thêm chỗ.

**Sang ổ khác.** Xử lý từng file: copy (giữ thời gian và thuộc tính) → so kích thước → ghi vào index → xóa bản gốc theo handle (§B8). Cách này chậm hơn đổi tên, nên UI hiển thị tiến độ theo bytes. Nếu mất điện giữa chừng, lần khởi động sau sẽ đối chiếu journal với index:
- Bản sao chưa ghi vào index bị xóa; bản gốc vẫn nguyên.
- File đã ghi vào index nhưng bản gốc chưa bị xóa: kiểm tra lại kích thước rồi mới xóa bản gốc.

**Khôi phục.** Đưa dữ liệu về chỗ cũ: đổi tên nếu cùng ổ, copy ngược nếu ở ổ khác (trước đó kiểm tra ổ C còn đủ chỗ). Nếu đường dẫn cũ đã có file mới (app đã tạo lại) thì giữ bản mới và báo xung đột; không ghi đè.

**Dọn khi hết hạn.**
- Chạy lúc mở app, và qua một tác vụ Task Scheduler hằng ngày.
  - Tác vụ được tạo khi lần đầu có dữ liệu cách ly.
  - Mục user: tác vụ chạy `dono-cli quarantine purge --expired` ở quyền thường.
  - Mục cấp máy: worker tạo tác vụ chạy dưới SYSTEM ngay trong phiên đã nâng quyền.
- Nếu ổ cách ly không truy cập được (bị rút, đổi ký tự ổ): giữ nguyên index, thông báo cho người dùng, thử lại lần sau. **Không bao giờ coi là "đã xóa".**
- Engine chỉ xóa trong khu cách ly những gì có trong index của chính nó.

**Gỡ cài đặt Dọn Ổ.** Hỏi người dùng muốn khôi phục hay xóa hẳn dữ liệu đang cách ly.

## B7. Process Guard

1. **Nguồn thông tin**:
   - `processes` và `services` khai báo trong rule.
   - **Restart Manager** (`RmStartSession` / `RmRegisterResources` / `RmGetList`), dùng theo hai cách:
     - Preflight: hỏi trên một mẫu các file mới nhất của mục.
     - Sau khi xóa: hỏi trên các file bị lỗi *sharing violation* để báo đúng tên tiến trình đang khóa.
2. **Chính sách theo mục** (`appRunning`):
   - `block`: app đang chạy thì không dọn. Mặc định cho Warning/Critical và cho cache có chỉ mục (trình duyệt, Electron), vì xóa khi app đang chạy dễ làm hỏng chỉ mục cache.
   - `skipLocked`: xóa file nào xóa được, bỏ qua file đang khóa. Mặc định cho temp/log.
3. **Đóng app**: nút "Đóng ứng dụng" gửi yêu cầu đóng cửa sổ chính (`CloseMainWindow`), chờ 10 giây rồi kiểm tra lại.
   - App thu nhỏ ở khay hệ thống (Zalo, Telegram…) thì hướng dẫn người dùng tự thoát.
   - Chỉ "Buộc đóng" khi người dùng bấm xác nhận riêng.
   - Không bao giờ đụng tới tiến trình hệ thống.
4. **Dịch vụ**: chỉ handler mới được dừng/khởi động dịch vụ đã khai báo, và luôn khởi động lại trong `finally`.
5. **Mục gom nhóm** (đa tài khoản): thư mục con có file đang bị mở được đánh dấu "Đang dùng" và khóa không cho chọn.

---

## B8. Thuật toán thực thi xóa

```text
với mỗi entry trong CleanupPlan:
  phân giải lại target → PathGuard. Lỗi → hủy entry, đánh dấu bất thường (I-08)
  mở thư mục target với OPEN_REPARSE_POINT | BACKUP_SEMANTICS
     → kiểm tra đó không phải reparse point
     → final path == đường dẫn mong đợi
  duyệt theo chiều sâu, xử lý từ dưới lên, liệt kê theo handle của thư mục cha:
     con là reparse point            → bỏ qua, báo cáo (I-03)
     con là file:
        áp filter (tuổi, include/exclude, tập keepNewest, đuôi cấm, thuộc tính System)
        read-only → chỉ xóa nếu rule cho phép (clearReadOnly)
        mở file theo handle (OPEN_REPARSE_POINT) → xác nhận vẫn nằm dưới target
        → xóa qua SetFileInformationByHandle(FileDispositionInfoEx,
                     DELETE | POSIX_SEMANTICS [| IGNORE_READONLY_ATTRIBUTE])
        sharing violation → đưa vào danh sách bị khóa
     con là thư mục: đệ quy; xong thì xóa nếu rỗng
        (không xóa chính target khi scope = contents)
  ghi kết quả: số file, bytes (allocated), bị bỏ qua (khóa / từ chối / lọc), lỗi
Hủy giữa chừng → dừng ở ranh giới file; journal ghi trạng thái "partial"
```

**Vì sao xóa theo handle:** `C:\Windows\Temp` là nơi *người dùng thường cũng ghi được*. Nếu worker admin xóa theo chuỗi đường dẫn, kẻ tấn công có thể tráo một thư mục thành junction trỏ vào `System32` đúng lúc giữa bước kiểm tra và bước xóa. Đây là lớp lỗ hổng "arbitrary file delete dẫn tới leo thang đặc quyền" đã gặp ở nhiều phần mềm dọn dẹp và antivirus. Kiểm tra trên handle đã mở rồi mới xóa đúng handle đó sẽ loại bỏ khe hở này.

---

## B9. Quyền admin & tiến trình worker

- Exe khai báo `asInvoker`. UI luôn chạy ở quyền thường.
- **Mục user-scope luôn do tiến trình thường xử lý.** Khi người dùng thường nhập tài khoản admin *khác* để qua UAC, tiến trình nâng quyền chạy dưới profile của tài khoản admin đó; nếu để nó xử lý `%LOCALAPPDATA%` thì sẽ dọn nhầm profile.
- Mục cấp máy: xin UAC **một lần** lúc thực thi, exe đang chạy (`DonO.exe` hoặc `dono-cli.exe`) tự chạy lại chính nó với tham số `--worker --pipe <tên>` qua `ShellExecute "runas"`.
  - Named pipe có ACL chỉ cho SID của người dùng đã khởi chạy.
  - Worker **chỉ nhận itemId** và tùy chọn. Worker tự nạp rule đã ký từ `%PROGRAMDATA%\DonO\rules\` (chỉ admin ghi được), tự xác minh chữ ký, rồi tự phân giải, quét, kiểm tra và thực thi.
  - Rule cục bộ không bao giờ được dùng cho mục cấp máy.
- Junction **không cần admin**, nên chuyển thư mục user sang ổ khác không phải xin UAC.
- **Đã có: tiến trình phụ đọc SMART** (`--worker read-disks`). Nó chỉ đọc thông tin thiết bị và trả về qua pipe; nhật ký, lịch sử và báo cáo vẫn ở tiến trình thường. ACL của pipe cho thêm nhóm Administrators vì tiến trình nâng quyền có thể chạy dưới tài khoản quản trị khác; bù lại, bên nhận kiểm PID của bên nối vào. Chi tiết ở docs/GUI.md §6.

---

## B10. Journal, lịch sử, phục hồi sau sự cố

- **Journal** `journal\<sessionId>.jsonl`: ghi theo thứ tự, mỗi dòng gọi `FlushFileBuffers`.

  ```json
  {"ts":"2026-12-05T10:00:01Z","op":"plan","session":"s_01","ruleset":2026120501,"items":["chrome.cache","npm.cache"]}
  {"ts":"2026-12-05T10:00:02Z","op":"start","item":"chrome.cache","disposal":"delete","path":"C:\\Users\\u\\AppData\\Local\\Google\\Chrome\\User Data\\Default\\Cache"}
  {"ts":"2026-12-05T10:00:05Z","op":"done","item":"chrome.cache","files":10233,"bytes":734003200,"skipped":12,"errors":0}
  ```

- **Khi khởi động**: phiên nào thiếu dòng `end` được báo là "Phiên trước bị gián đoạn". Với xóa/cách ly thì chỉ báo cáo (không cần sửa). Với chuyển dữ liệu sang ổ khác thì đề nghị tiếp tục hoặc rollback (§B11).
- **`history.jsonl`**: mỗi mục một dòng gồm thời gian, phiên, version bộ rule, itemId, đường dẫn, bytes, số file, cách xử lý, kết quả, số lỗi. Xoay vòng khi đạt 10 MB.
- **Xác minh giải phóng**: đo `GetDiskFreeSpaceEx` trước và sau phiên. Con số báo cho người dùng là con số *thực đo*. Con số ước tính chỉ để tham khảo.

---

## B11. Chuyển dữ liệu sang ổ khác (Relocate) an toàn

Trên giao diện gọi là **"Chuyển sang ổ khác"**; không dùng các từ junction hay symlink.

**Thứ tự ưu tiên phương pháp**

1. `appSetting`: dùng tính năng đổi thư mục của chính app (Docker Desktop "Disk image location", Adobe Media Cache location…). Dọn Ổ chỉ hướng dẫn.
2. `junction`: chỉ khi rule đã đánh dấu `relocate.method = "junction"` **và** có `testedVersions`. Một số app (bản MSIX, app có cơ chế tự kiểm tra đường dẫn, OneDrive) không chạy đúng với junction.

**Điều kiện trước (preflight)**

- App và dịch vụ liên quan đã tắt; Restart Manager không báo file nào đang mở.
- Nguồn chưa phải là reparse point.
- Ổ đích là ổ **cố định**, **NTFS**, không phải USB, còn trống ≥ 110% kích thước nguồn.
- Đích nằm trong `<ổ>:\DonO_Moved\<appId>\<itemId>\`.

**Các bước (mỗi bước ghi journal)**

| # | Trạng thái | Hành động | Rollback |
|---|---|---|---|
| 1 | `Copying` | Copy nguồn sang đích, giữ thuộc tính và thời gian, hỗ trợ đường dẫn dài | Xóa đích |
| 2 | `Verified` | So số file, tổng bytes, và hash một mẫu file | Xóa đích |
| 3 | `SourceRenamed` | Đổi tên nguồn thành `<tên>.dono-bak` (nguyên tử, cùng ổ) | Đổi tên lại |
| 4 | `Linked` | Tạo junction tại đường dẫn gốc trỏ tới đích | Xóa junction, đổi tên `.dono-bak` lại |
| 5 | `AwaitingConfirm` | Người dùng mở app, kiểm tra, rồi bấm "Hoạt động tốt" | Như bước 4 |
| 6 | `Committed` | Xóa `.dono-bak` (lúc này ổ C mới thực sự được giải phóng) | Copy ngược từ đích về |

- Ghi vào `relocations.json`: nguồn, đích, ngày, version app.
- **Kiểm tra sức khỏe khi khởi động**: junction trỏ tới đích không còn tồn tại (ổ D bị rút hoặc đổi ký tự) thì cảnh báo ngay, kèm cách sửa.
- **Hoàn tác** (`relocate --undo`): copy về C → xác minh → xóa junction → đổi tên → xóa bản trên ổ đích.
- **Gỡ Dọn Ổ** không ảnh hưởng tới các junction đã tạo, vì đây là tính năng của hệ điều hành. Trình gỡ cài đặt liệt kê các thư mục đã di chuyển để người dùng biết.

---

## B12. Quyền riêng tư

- Không có telemetry mặc định. Nếu sau này có thì chỉ opt-in.
- **Báo cáo "thư mục lạ"**:
  - Thay tên người dùng bằng `%USERPROFILE%`.
  - Chỉ gửi tối đa 3 cấp dưới AppData; không gửi tên file, chỉ gửi kích thước và số file.
  - Hiện **nguyên văn nội dung sẽ gửi** cho người dùng xem.
  - Gửi bằng cách mở GitHub Issue theo mẫu `bao-cao-thu-muc` đã điền sẵn để người dùng tự bấm gửi, hoặc copy vào clipboard.
- Log và lịch sử chỉ lưu trên máy. Chức năng "Xuất gói chẩn đoán" có tùy chọn ẩn đường dẫn.
- Không bao giờ đọc nội dung file của người dùng. Ngoại lệ duy nhất là các file cấu hình mà resolver khai báo rõ (`Local State` của Chrome…), và chỉ đọc trường cần thiết.

---

## B13. Phát hiện bất thường & thu hồi rule

Gặp bất thường thì engine **nâng rủi ro lên ít nhất Warning, bỏ tick, và giải thích lý do** cho người dùng:

- Có file với đuôi "dữ liệu người dùng" (§B4.3d) không nằm trong `expectedExtensions` của mục.
- Mục loại `backup`/`temp` có file vừa sửa trong 1 giờ gần đây, nhiều khả năng đang được dùng.
- Dung lượng hoặc số file vượt xa `typicalMaxGB` mà rule khai báo (nếu có).
- Target mở wildcard ra quá nhiều thư mục.

**Thu hồi (kill-switch)**: manifest có danh sách `revokedItems`. Engine từ chối chạy các mục bị thu hồi kể cả khi pack cũ còn trong máy. Khi máy không có mạng, danh sách thu hồi đã tải lần gần nhất vẫn có hiệu lực.

---

# PHẦN C — KIỂM THỬ

## C1. Chiến lược kiểm thử

1. **Unit** (`tests/DonO.Core.Tests`): PathGuard (bảng đối kháng ở §B4.8), resolver, filter (tuổi, keepNewest, include/exclude), tính rủi ro hiệu lực, mở rộng template.
2. **Fuzz / property test** cho bước chuẩn hóa đường dẫn: sinh đường dẫn ngẫu nhiên có `..`, dấu chấm/khoảng trắng ở cuối, tên 8.3, ADS, `\\?\`, Unicode. Bất biến cần giữ: không đường dẫn nào lọt vào vùng cấm.
3. **Tích hợp trên cây giả** (`tests/DonO.Integration.Tests`). Dựng một cây thư mục có:
   - junction trỏ ra ngoài, symlink;
   - file đang bị mở mà không chia sẻ;
   - file read-only / system;
   - đường dẫn dài hơn 260 ký tự;
   - tên tiếng Việt (cả NFC lẫn NFD);
   - 200k file.

   Executor chạy **thật** trên cây này. Chế độ "sandbox root" dùng cho test chỉ có trong bản build test (compile flag); **bản release không thể bật**.
4. **Test cho từng rule**: mỗi rule có fixture trong `rules/fixtures/<itemId>/` (cây mẫu) và kết quả mong đợi (file nào được chọn, file nào không). CI của repo chạy toàn bộ.
5. **E2E trên VM / Windows Sandbox**: cài app thật, sử dụng một thời gian, quét, dọn, rồi chạy checklist "app vẫn mở được, vẫn đăng nhập, dự án gần đây còn nguyên". Rule chỉ lên kênh `stable` sau bước này (ghi vào `lastVerified`).
6. **Hiệu năng**: cây tổng hợp 500k file, đo cả cache nóng và cache lạnh, trên cả SSD và HDD (NFR-01).
7. **Trước mỗi bản phát hành**: toàn bộ test xanh, PathGuard qua 100% test đối kháng, quét bản build bằng VirusTotal, công bố SHA256 (NFR-07).

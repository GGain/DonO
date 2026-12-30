# Dọn Ổ — ĐẶC TẢ YÊU CẦU (REQUIREMENTS.md)

| | |
|---|---|
| **Tên sản phẩm** | Dọn Ổ (mã kỹ thuật: `DonO`) |
| **Nền tảng** | Windows 10 22H2, Windows 11 (x64) |
| **Mô hình** | Mã nguồn mở (code GPL-3.0-or-later, rule CC0 1.0), miễn phí, nhận donate |
| **Trạng thái** | Đang thiết kế, chưa có bản phát hành |
| **Cập nhật** | 2026-12-06 |

Bộ tài liệu của dự án:

- **REQUIREMENTS.md** (tài liệu này): làm gì, cho ai, theo lộ trình nào.
- [**DESIGN.md**](DESIGN.md): kiến trúc kỹ thuật và mô hình an toàn dữ liệu.
- [**RULES.md**](RULES.md): đặc tả rule, cách viết và đóng góp rule.

---

## 1. Mục tiêu & phạm vi

**Vấn đề.** Ổ C đầy dần vì các ứng dụng tạo ra file tạm, cache, bản cập nhật, bản sao lưu và dữ liệu dự án. Người dùng không biết cái gì xóa được, cái gì không. Các công cụ dọn dẹp hiện có thường rơi vào một trong hai trường hợp: quá chung chung (chỉ dọn Temp và trình duyệt), hoặc dọn mạnh tay gây mất dữ liệu.

**Mục tiêu**

1. Cho thấy **cái gì đang chiếm ổ C**, theo từng ứng dụng, bằng lời dễ hiểu.
2. **Đề xuất dọn**, giải thích rõ tác động, và dọn **an toàn**: không làm mất dữ liệu người dùng.
3. **Mở rộng linh hoạt**: thêm phần mềm mới bằng file rule (JSON) mà không phải sửa engine, và cộng đồng đóng góp được.

**Nhóm phần mềm hướng tới**

- Lập trình: Visual Studio, VS Code, Android Studio, JetBrains, Docker, WSL, Node, .NET, Gradle…
- Thiết kế 3D / nội thất: 3ds Max, Chaos (Corona, V-Ray), D5 Render, SketchUp, AutoCAD, Revit, Lumion…
- Đồ họa / video: Adobe, CapCut, DaVinci Resolve…
- Nhắn tin (OTT): Zalo, Telegram, WeChat, WhatsApp, KakaoTalk, Viber, Discord, Teams…
- Văn phòng / kế toán: Office, OneDrive, MISA, HTKK…
- Trình duyệt, game / giả lập, và chính hệ thống Windows.

**Ngoài phạm vi**

- Không phải antivirus. Không "tăng tốc máy". Không dọn Registry.
- Không sửa ổ đĩa. Phần tình trạng ổ (FR-26) chỉ đọc và cảnh báo: không chạy chkdsk, không ghi lên ổ, không đổi cài đặt ổ hay card điều khiển.
- Không tìm và xóa file cá nhân (ảnh, video, tài liệu) hay file trùng lặp. Chế độ Khám phá chỉ liệt kê thư mục lớn để người dùng tự xem.
- Trọng tâm là ổ hệ thống (C:). Mục nằm ở ổ khác (app được cấu hình lưu sang D:, hoặc thư mục dự án người dùng chọn) vẫn được hiển thị nhưng ghi rõ ổ.

---

## 2. Người dùng

| Nhóm | Ai | Dùng gì |
|---|---|---|
| **Chính: người không rành kỹ thuật** | Văn phòng, kế toán, thiết kế nội thất/3D, dựng video, người dùng nhiều app chat | GUI, nút "Dọn an toàn" |
| Phụ: người dùng nâng cao | Lập trình viên, IT hỗ trợ | Chế độ Nâng cao trong GUI, CLI `dono-cli` |
| Người đóng góp | Người viết rule, sửa lỗi | Repo GitHub, `dono-cli rules test` |

**Nguyên tắc sản phẩm**

- **P-01 Mặc định an toàn.** Không bấm gì thì không mất gì. Mặc định chỉ tick các mục an toàn.
- **P-02 Một nút cho đa số.** "Dọn an toàn" giải quyết phần lớn nhu cầu. Phần còn lại nằm trong "Nâng cao".
- **P-03 Nói bằng lời thường.** Không dùng thuật ngữ kỹ thuật trên giao diện (DESIGN §A5.1).
- **P-04 Minh bạch.** Mỗi mục trả lời ba câu: *Đây là gì? Xóa thì sao? Lấy lại được không?* Số GB báo cho người dùng là số **đo thực tế**.
- **P-05 Thà bỏ sót còn hơn xóa nhầm.**

---

## 3. Quyết định đã chốt

| Mã | Quyết định | Ngày |
|---|---|---|
| D-01 | Tên chính thức là **"Dọn Ổ"**. Mã kỹ thuật `DonO` dùng cho exe, namespace và thư mục dữ liệu. | 2026-12-06 |
| D-02 | Người dùng chính là **người không rành kỹ thuật**, nên GUI là sản phẩm chính. **CLI cũng được phát hành** cho người dùng nâng cao. | 2026-12-06 |
| D-03 | **Mã nguồn mở**, nhận đóng góp code và rule qua GitHub. Mọi bản phát hành rule đều do maintainer ký. | 2026-12-06 |
| D-04 | **Miễn phí**, chỉ nhận donate. Không có bản Pro hay khóa tính năng, nên không cần cơ chế cấp phép. | 2026-12-06 |
| D-05 | Mục Safe mặc định **xóa hẳn**. Có tùy chọn **cách ly**, kể cả **sang ổ khác**. Người dùng đặt thời gian giữ; hết hạn thì xóa hẳn. | 2026-12-06 |
| D-06 | .NET 10 (LTS), WPF cho GUI, Spectre.Console cho CLI. | 2026-12-06 |
| D-07 | **Chưa ký số code.** Bản phát hành công khai đầu tiên là bản **chỉ gợi ý** (quét, không xóa) để giảm rủi ro bị antivirus gắn cờ (NFR-07). | 2026-12-06 |
| D-08 | Không dùng Thùng rác làm mặc định, vì Thùng rác của ổ C nằm trên chính ổ C nên không giải phóng được gì. | 2026-12-05 |
| D-09 | Rule là dữ liệu. Mọi hành động chạy lệnh nằm trong engine (handler). Bộ rule được ký Ed25519. | 2026-12-05 |
| D-10 | Giấy phép **GPL-3.0-or-later**. Ai phân phối bản sửa đổi đều phải công bố mã nguồn theo GPL, nên mọi cải tiến đều quay về cộng đồng hoặc được PR vào dự án. Không cần CLA; người đóng góp giữ bản quyền phần mình viết. | 2026-12-06 |
| D-11 | Mọi thứ trong `rules/` dùng **CC0 1.0** (`rules/LICENSE`), để các công cụ khác cũng dùng lại được tri thức "app nào để rác ở đâu". Người gửi PR rule đồng ý hiến tặng phần đóng góp vào miền công cộng. Khi đóng gói bộ rule vào bản phát hành, kèm `rules/LICENSE` theo. | 2026-12-06 |
| D-12 | Repo đặt ở **tài khoản GitHub cá nhân** của maintainer. URL đồng bộ rule, link báo cáo và trang ủng hộ đều trỏ về repo này. Sau khi phát hành v0.1 thì **không đổi tên tài khoản**: GitHub chỉ chuyển hướng URL cũ cho tới khi có người khác đăng ký lại tên đó. Nếu sau này chuyển repo sang tổ chức, phải phát hành bản app dùng URL mới trước rồi mới chuyển. | 2026-12-06 |
| D-13 | Nhận ủng hộ qua **mã QR chuyển khoản vào tài khoản ngân hàng cá nhân** của maintainer. Người ủng hộ tự quét và tự chuyển; app không xử lý tiền. Mã QR hiển thị trực tiếp trong ứng dụng (FR-25). | 2026-12-06 |

---

## 4. Yêu cầu chức năng

Ký hiệu *(GĐx)* là giai đoạn triển khai (mục 7).

### 4.1 Rule & nhận diện phần mềm

- **FR-01** Nạp rule từ ba nguồn:
  1. Bộ rule nhúng sẵn trong exe.
  2. Pack đã ký, đồng bộ từ GitHub.
  3. Rule cục bộ của người dùng trong `%LOCALAPPDATA%\DonO\rules.local\`.

  Thêm phần mềm mới không cần biên dịch lại. *(GĐ0; đồng bộ: GĐ3)* (RULES §1–2)
- **FR-02** Định vị đường dẫn bằng:
  - biến môi trường (danh sách trắng);
  - Known Folder (đúng cả khi Documents đã chuyển sang D: hoặc OneDrive);
  - Registry;
  - file cấu hình JSON/INI;
  - gói Microsoft Store;
  - thư mục dự án do người dùng chọn.

  Wildcard `*`/`?` dùng có giới hạn. Đường dẫn không phân giải được thì **bỏ qua mục**, không dùng giá trị thay thế. *(GĐ0: biến môi trường và Known Folder; GĐ3: còn lại)* (RULES §4)
- **FR-03** Phân loại theo nhóm ngành, loại dữ liệu (`kind`) và mức rủi ro (Safe/Warning/Critical). Engine tính **rủi ro hiệu lực**. Rule không thể hạ rủi ro xuống dưới sàn. *(GĐ0)* (DESIGN §B5, RULES §5)
- **FR-04** Template cho các họ phần mềm có cấu trúc giống nhau: Chromium/Electron, JetBrains, thư mục theo phiên bản. *(GĐ3)* (RULES §9)
- **FR-05** Nhận diện app đã cài để ẩn các mục không liên quan. Phát hiện dữ liệu sót lại của app đã gỡ. *(GĐ3)*
- **FR-06** Đồng bộ rule chạy nền theo kiểu offline-first: xác minh chữ ký, chống hạ cấp, thu hồi rule (kill-switch), rollback. *(GĐ3)* (RULES §2)

### 4.2 Quét & phân tích

- **FR-07** Quét song song (tự chọn số luồng theo SSD/HDD) và hiện kết quả dần. Mỗi mục có:
  - dung lượng **trên đĩa** và số file;
  - dung lượng đủ điều kiện dọn;
  - lần sửa gần nhất;
  - các file lớn nhất.

  *(GĐ0)* (DESIGN §A3)
- **FR-08** Không đi xuyên junction/symlink. Không đụng tới file "chỉ có trên mạng" của OneDrive. *(GĐ0)* (DESIGN §B4)
- **FR-09** Đa tài khoản / đa profile (Zalo, WeChat, Chrome…): liệt kê từng thư mục con kèm tên dễ hiểu, lần dùng gần nhất (tính trên cả cây con), và đánh dấu "Đang dùng". *(GĐ3)* (RULES §7)
- **FR-10** Khám phá: liệt kê các thư mục lớn chưa có rule (chỉ xem). Người dùng có thể mở thư mục trong Explorer, báo cáo lên GitHub, hoặc tạo rule cục bộ. *(GĐ1)*
- **FR-11** Quét dự án: tìm `node_modules`, `bin/obj`, `target`, `build`… trong thư mục người dùng chọn. Chỉ nhận khi có file đánh dấu dự án đi kèm. Gợi ý trước các dự án lâu không đụng tới. *(GĐ3)* (RULES §10)

### 4.3 Dọn dẹp an toàn

- **FR-12** Process Guard: kiểm tra tiến trình và dịch vụ liên quan. Dùng Restart Manager để biết chính xác app nào đang giữ file. Đề nghị người dùng tắt app; không tự kill. *(GĐ2)* (DESIGN §B7)
- **FR-13** Bộ lọc: tuổi file, giữ N bản mới nhất, include/exclude. *(GĐ2)* (RULES §6)
- **FR-14** Xử lý theo rủi ro *(GĐ2)* (DESIGN §B6):
  - Safe: **xóa hẳn** (mặc định).
  - Warning/Critical: **cách ly**. Người dùng chọn nơi cách ly (cùng ổ, hoặc **ổ khác**: cách này giải phóng ổ C ngay) và thời gian giữ. Hết hạn thì tự xóa hẳn hoặc hỏi trước, tùy cài đặt.
  - Tùy chọn "Cách ly cả mục an toàn" dành cho người muốn thận trọng.
  - Thùng rác chỉ là tùy chọn.
- **FR-15** Khôi phục từ khu cách ly. Gia hạn hoặc xóa hẳn ngay từng phiên. *(GĐ2)*
- **FR-16** Handler: dọn bằng lệnh của chính công cụ (Docker, WSL, npm, pnpm, NuGet, pip, DISM, Windows Update…). Rule chỉ gọi được handler có sẵn trong engine, không chạy lệnh tùy ý. *(GĐ3)* (RULES §12)
- **FR-17** Hướng dẫn: với mục nên dọn bằng chính app (Telegram, Outlook, Windows.old…), hiển thị các bước thao tác. *(GĐ1)* (RULES §8)
- **FR-18** Nhật ký:
  - journal ghi trước mỗi thao tác;
  - lịch sử dọn (`history.jsonl`);
  - phát hiện phiên bị gián đoạn;
  - dung lượng giải phóng **đo thực tế**.

  *(GĐ2)* (DESIGN §B10)
- **FR-19** Trước khi người dùng xác nhận, hiển thị:
  - giải thích và tác động;
  - có lấy lại được không;
  - giải phóng ngay hay sau khi hết hạn cách ly;
  - app nào cần tắt;
  - có cần quyền admin không.

  *(GĐ1–2)*

### 4.4 Chuyển dữ liệu sang ổ khác

- **FR-20** Chuyển thư mục dữ liệu lớn (Zalo, CapCut, Docker, máy ảo Android…) sang ổ D/E mà app vẫn chạy bình thường.
  - Ưu tiên tính năng đổi thư mục của chính app.
  - Nếu app không có tính năng đó thì dùng junction theo quy trình có giao dịch: copy → kiểm tra → chuyển → người dùng xác nhận → xóa bản gốc.
  - Hoàn tác được, và được kiểm tra định kỳ.
  - Chỉ áp dụng cho app đã được kiểm chứng.

  *(GĐ4)* (DESIGN §B11)

### 4.5 Giao diện & tích hợp

- **FR-21** GUI (sản phẩm chính) gồm các màn hình: Tổng quan với nút "Dọn an toàn", Chi tiết, Nâng cao, Xác nhận, Kết quả, Khu cách ly & Lịch sử, Cài đặt. *(GĐ1–2)* (DESIGN §A5)
- **FR-22** CLI `dono-cli` cho người dùng nâng cao và kịch bản tự động.
  - Lệnh: quét, dọn, khu cách ly, lịch sử, khám phá, quét dự án, kiểm thử rule.
  - Hỗ trợ `--json`, mã thoát rõ ràng, `--dry-run`.

  *(GĐ0–2)* (DESIGN §A5.3)
- **FR-23** Báo cáo thư mục lạ: mở một GitHub Issue điền sẵn, đã ẩn danh. Người dùng xem trước và tự bấm gửi. *(GĐ1)* (DESIGN §B12)
- **FR-24** Dọn định kỳ (tùy chọn, chỉ áp dụng cho mục Safe) qua Task Scheduler. *(GĐ4)*
- **FR-25** Cài đặt hiển thị phiên bản và giấy phép. Nút **Ủng hộ tôi** ở cuối thanh bên mở hộp thoại cảm ơn kèm mã QR, ngân hàng, tên và số tài khoản.
  - Đóng gói mã QR cùng ứng dụng. Kiểm tra thông tin người nhận trước khi phát hành.
  - Không có popup nhắc ủng hộ. Không khóa hay làm chậm tính năng nào (D-04).

### 4.6 Thông tin và tình trạng ổ đĩa

- **FR-26** Đọc thông tin và tình trạng từng ổ đĩa, đọc lỗi ổ trong nhật ký Windows, và cảnh báo bất thường, để người dùng biết ổ nào còn tin được trước khi dọn hay chuyển dữ liệu. (docs/disks/DISK-HEALTH.md)
  - Thông tin: model, serial, loại (HDD/SSD/NVMe, sau card SAS/RAID), dung lượng, phân vùng, nhiệt độ, giờ chạy, số lần bật/tắt, SMART hoặc NVMe health.
  - Lỗi: ổ mất kết nối, ổ không phản hồi, đọc/ghi lại, bad block, mất dữ liệu đang ghi, lỗi cấu trúc thư mục, card điều khiển reset, máy tắt đột ngột.
  - Cảnh báo bất thường: **số lần bật/tắt của ổ tăng nhiều hơn số lần máy khởi động hoặc thức dậy** (ổ mất điện chập chờn), sector hỏng tăng, lỗi CRC tăng, nhiệt độ cao, NVMe hao mòn hoặc có lỗi toàn vẹn dữ liệu.
  - Chỉ đọc. Không cần admin, trừ SMART của ổ sau card SAS/RAID. Không đọc sector hay file trên ổ.
  - Lưu lịch sử số liệu của DonO để thấy xu hướng. Dùng thêm lịch sử của CrystalDiskInfo nếu có.
  - Mỗi cảnh báo nói rõ cái gì, bao nhiêu lần, lúc nào và nên làm gì.
  - Mức của ổ: Tốt, Lưu ý, Cần theo dõi, Nguy hiểm, và Chưa rõ khi không có số liệu. Mức là đánh giá của riêng DonO từ các dấu hiệu đọc được, có ghi lý do; số liệu của các hãng chỉ để tham khảo. Mọi chỗ hiện mức đều nói rõ: mức không khẳng định ổ sẽ hỏng, cũng không bảo đảm ổ sẽ không hỏng. Điều kiện, ngưỡng và mức nằm trong file rule, đổi được mà không sửa mã. (docs/disks/HEALTH-RULES.md)

  - Báo cáo HTML: trang tổng quan trước, rồi chi tiết từng ổ; màu cảnh báo luôn kèm biểu tượng và chữ; biểu đồ có bảng số liệu đi kèm; mọi thuật ngữ có tooltip và phần giải thích đầy đủ.

  *(GĐ1: CLI `dono-cli disks` và báo cáo HTML `--html`; GUI: màn hình Ổ đĩa của `DonO.exe`)* (DESIGN §A5.3, docs/GUI.md §3)

---

## 5. Yêu cầu phi chức năng

- **NFR-01 Hiệu năng.** Thời gian quét phụ thuộc **số file**, không phụ thuộc số GB. Mục tiêu dưới đây cần benchmark xác nhận:
  - Bộ rule mặc định (~300k file) trên SSD NVMe: ≤ 5 s khi cache nóng, ≤ 15 s khi cache lạnh.
  - Kết quả đầu tiên hiện trong ≤ 1 s.
  - Trên HDD, tự giảm số luồng.
- **NFR-02 Phản hồi.** UI không bao giờ treo quá 100 ms. Luôn có nút Hủy. Tác vụ dài hiển thị đang làm gì. Hủy thì dừng ở ranh giới file.
- **NFR-03 Quyền hạn.** Chạy ở quyền thường. Chỉ xin UAC **một lần lúc thực thi**, và chỉ cho mục cấp máy (Windows Temp, Windows Update…). Mục trong thư mục người dùng luôn chạy ở quyền thường. (DESIGN §B9)
- **NFR-04 An toàn.** Tuân thủ các bất biến ở DESIGN §B2. PathGuard phải qua 100% bộ test đối kháng trước mỗi bản phát hành.
- **NFR-05 Riêng tư.** Không có telemetry. Kết nối mạng chỉ dùng để tải rule và kiểm tra bản mới của app. (DESIGN §B12)
- **NFR-06 Đóng gói.**
  - Mỗi exe là single-file self-contained, x64, không cần cài .NET.
  - GUI là `DonO.exe`, CLI là `dono-cli.exe`. Không đặt tên CLI là `dono.exe` vì Windows không phân biệt hoa thường, sẽ trùng với `DonO.exe`.
  - Phát hành qua GitHub Releases, sau đó thêm winget.
- **NFR-07 Phân phối & độ tin cậy.**
  - **SmartScreen** ("Windows đã bảo vệ máy tính của bạn") xét theo chữ ký và độ phổ biến của file tải về, **không xét hành vi**. Vì vậy bản chỉ gợi ý vẫn bị cảnh báo khi chưa ký và chưa có nhiều lượt tải.
  - **Antivirus** xét hành vi. Bản chỉ quét/đọc ít bị gắn cờ hơn nhiều so với bản xóa hàng loạt, xin admin, tạo junction hay tắt tiến trình.
  - Kế hoạch:
    - GĐ1 phát hành bản chỉ gợi ý, chưa ký.
    - Build bằng GitHub Actions để ai cũng kiểm tra được. Công bố SHA256. Quét VirusTotal trước khi phát hành. Gửi báo cáo nhận nhầm (false positive) cho các hãng antivirus khi cần.
    - Hướng dẫn người dùng bấm "More info → Run anyway".
    - Trước GĐ2/GĐ3 (bản có xóa và xin admin): đăng ký chương trình ký số miễn phí cho dự án mã nguồn mở (ví dụ SignPath Foundation; cần kiểm tra điều kiện lúc đăng ký), hoặc mua chứng chỉ.
  - Chữ ký rule (Ed25519) độc lập với chứng chỉ ký code và miễn phí: chỉ cần tự tạo cặp khóa.
- **NFR-08 Tương thích.**
  - Windows 10 22H2 và Windows 11, x64 (ARM64 tính sau).
  - NTFS và ReFS.
  - Đường dẫn dài hơn 260 ký tự, tên file Unicode/tiếng Việt.
  - Documents/Desktop đã chuyển sang ổ khác hoặc OneDrive.
- **NFR-09 Ngôn ngữ.** Tiếng Việt mặc định, có tiếng Anh. Chuỗi giao diện nằm trong resource. Văn bản trong rule bắt buộc có bản `vi`.
- **NFR-10 Bảo trì & đóng góp.**
  - Engine và rule tách rời.
  - CI chạy build và test cho mọi PR.
  - Mỗi rule có fixture test và lint tự động.
  - Có tài liệu cho người đóng góp ([`CONTRIBUTING.md`](../CONTRIBUTING.md)).

---

## 6. Công nghệ

| Hạng mục | Lựa chọn |
|---|---|
| Ngôn ngữ / runtime | C#, .NET 10 (LTS) |
| GUI | WPF |
| CLI | Spectre.Console, Spectre.Console.Cli |
| Gọi Win32 | Microsoft.Windows.CsWin32 (sinh P/Invoke từ `NativeMethods.txt`) |
| Test | xUnit v3 |
| Ký rule | Ed25519 (chọn thư viện khi làm GĐ3) |
| **Không dùng** | `Microsoft.VisualBasic.FileIO`: hiện hộp thoại, chậm, lỗi với đường dẫn dài. Thay bằng xóa theo handle (DESIGN §B8). |

---

## 7. Lộ trình

| GĐ | Tên | Phạm vi | Phát hành | Xong khi |
|---|---|---|---|---|
| **0** | Nền móng | Model và loader rule v2, lint. Resolver biến môi trường và Known Folder. PathGuard và bộ test đối kháng. Scanner (kích thước trên đĩa, bỏ qua reparse point, stream). `dono-cli scan --json`. ~20 rule. | Nội bộ | PathGuard qua 100% test đối kháng. Kết quả quét trên 3 máy thật lệch ≤ 2% so với "Size on disk" của Explorer. |
| **1** | Bản gợi ý (v0.1) | GUI WPF **chỉ quét**: Tổng quan, giải thích, "Mở thư mục", hướng dẫn (guide), Khám phá và báo cáo GitHub. ~50 rule nhúng sẵn. | **Công khai lần đầu.** Không xóa, không cần admin. | 5 người không rành kỹ thuật hiểu được kết quả mà không cần hướng dẫn. |
| **2** | Dọn an toàn (v0.5) | Delete executor. Khu cách ly (cùng ổ hoặc ổ khác), khôi phục. Process Guard. Journal, lịch sử. Dry-run. Rule cục bộ. **Chỉ mục user-scope.** | Công khai | Test cây bẫy (junction trỏ vào thư mục "quý", file đang khóa, đường dẫn > 260 ký tự) không xóa nhầm. Kill tiến trình giữa phiên rồi chạy lại thì báo đúng trạng thái. Dọn trên VM có app thật, app vẫn chạy. |
| **3** | Mở rộng (v1.0) | Worker admin (Windows Temp, Windows Update, dump). Handler. Resolver Registry/JSON/Store. Template. Đa tài khoản. Quét dự án. Đồng bộ rule đã ký. Phát hiện app đã gỡ. | v1.0, nên có ký số code | Không có mục Critical nào bị tick sẵn. Rule mới chỉ lên kênh stable sau khi qua E2E trên VM. |
| **4** | Nâng cao | Chuyển dữ liệu sang ổ khác (junction có giao dịch). Compact vhdx. Dọn định kỳ. Phát hiện bất thường. Quét MFT. OneDrive "Free up space". ARM64. | | Rút điện giữa lúc chuyển dữ liệu, khởi động lại thì rollback hoặc tiếp tục được, không mất file. |

---

## 8. Câu hỏi còn mở

Hiện không còn câu hỏi mở. Câu hỏi mới đánh số tiếp từ Q-11; khi chốt thì chuyển thành một dòng D-xx ở §3.

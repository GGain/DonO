# Dọn Ổ — Ứng dụng chiếm ổ (APPS.md)

| | |
|---|---|
| **Trạng thái** | Kế hoạch. Chưa có mã. |
| **Cập nhật** | 2026-12-14 |
| **Liên quan** | REQUIREMENTS FR-05, FR-07, FR-10, D-07 · DESIGN §A3, §A5 · [DUPES.md](../dupscan/DUPES.md) · [DISK-HEALTH.md](../disks/DISK-HEALTH.md) |

Tài liệu này phân tích mục tiêu, cách làm và kế hoạch phát triển chức năng **liệt kê các ứng dụng và thư mục của chúng đang chiếm ổ**, trước hết là ổ C, để người dùng biết nên giải phóng ở đâu. Chức năng chỉ đọc và gợi ý, giống `disks` và `dupes`.

---

## 1. Vấn đề

- Ổ C đầy dần nhưng người dùng không biết **ứng dụng nào** chiếm bao nhiêu.
- Windows (Cài đặt › Ứng dụng) chỉ cho thấy dung lượng **cài đặt**, lấy từ `EstimatedSize` do bộ cài tự khai. Con số này thường sai hoặc trống, và không tính dữ liệu, cache trong `AppData`, `ProgramData`.
- Các công cụ kiểu cây thư mục (TreeSize, WinDirStat) cho thấy thư mục lớn nhưng không nói thư mục đó **của app nào**, cũng không gộp các thư mục rải rác của cùng một app.
- Dữ liệu của một app thường nằm ở nhiều nơi: `Program Files`, `%LOCALAPPDATA%`, `%APPDATA%`, `LocalLow`, `ProgramData`, `%LOCALAPPDATA%\Packages\<gói>`, thư mục ẩn trong hồ sơ người dùng (`.gradle`, `.nuget`, `.android`), `ProgramData\Package Cache`.
- App **cài sang D:** nhưng vẫn để dữ liệu và cache ở C:. Người dùng tưởng đã "chuyển app sang D" mà C vẫn đầy.
- Gỡ app xong, dữ liệu trong `AppData` thường **còn lại** mà không ai biết.

## 2. Mục tiêu và ngoài phạm vi

**Mục tiêu**

| Mã | Mục tiêu | Xong khi |
|---|---|---|
| G1 | Trả lời: **ứng dụng nào chiếm ổ bao nhiêu, ở những thư mục nào**. Gộp mọi thư mục của một app, chia theo ổ. | Mỗi app có tổng dung lượng thật, danh sách thư mục kèm vai trò (cài đặt, dữ liệu, gói cài) và ổ. |
| G2 | **Giải thích toàn bộ dung lượng đã dùng** của ổ: Windows, file hệ thống, ứng dụng, dữ liệu cá nhân, chưa nhận ra, không đọc được. | Tổng các nhóm bằng dung lượng đã dùng của ổ. Phần chênh nằm trong nhóm "Không đọc được", kèm lý do. |
| G3 | **Gợi ý hướng giải phóng** cho từng app, chỉ gợi ý: gỡ app lâu không dùng, dữ liệu sót lại của app đã gỡ, file hệ thống thu nhỏ được, thư mục lớn chưa nhận ra. Mỗi gợi ý ghi rõ mức chắc chắn. | Không gợi ý nào dựa trên phỏng đoán theo tên mà lại nói như chắc chắn. |
| G4 | **Làm nền cho quét theo rule** (FR-07) và Khám phá (FR-10). Scanner viết một lần, dùng chung. | Quét theo rule sau này gọi lại đúng scanner này, không viết scanner thứ hai. |

**Ngoài phạm vi (giai đoạn này)**

- Không xoá, không gỡ app, không chuyển dữ liệu (REQUIREMENTS D-07). Người dùng xem báo cáo rồi tự quyết định. Nút "Gỡ" chỉ mở trang Ứng dụng của Windows.
- Không mở hay đọc nội dung file. Chỉ đọc thông tin thư mục và Registry.
- Không cần quyền quản trị ở bản đầu. Phần không đọc được thì ghi rõ (§5.8).
- Không vẽ treemap toàn ổ bằng đọc MFT (DESIGN §A3, GĐ4).

## 3. Nguyên tắc

- **Chỉ đọc metadata.** Liệt kê thư mục theo lô (`DirectoryReader`), không mở file, không đi theo junction hay symlink, không tải file "chỉ có trên mạng" của OneDrive.
- **Số đo thực tế.** Dung lượng là **AllocationSize** (dung lượng trên đĩa, đã tính file nén NTFS và file sparse), không phải kích thước file.
- **Không đếm hai lần.** File có nhiều hardlink chỉ được tính một lần, theo `FileId` (§5.2).
- **Nói rõ mức chắc chắn** khi gán một thư mục cho một app (§5.5).
- **Nhẹ cho ổ yếu.** Đọc từng ổ một. Ổ ngừng phản hồi thì dừng ngay. Ổ đang nguy hiểm xử lý theo §5.9.

## 4. Người dùng thấy gì

### 4.1 Tổng quan một ổ

Một thanh dung lượng chia nhóm, tổng bằng dung lượng đã dùng:

| Nhóm | Gồm | Ghi chú |
|---|---|---|
| Windows | `%WINDIR%`, trừ phần đã gán cho app | `WinSxS` dùng hardlink nhiều nên ghi "ước tính" |
| File hệ thống | `pagefile.sys`, `hiberfil.sys`, `swapfile.sys`, `$Recycle.Bin` | Có hướng dẫn thu nhỏ (§4.4) |
| Ứng dụng | Mọi thư mục đã gán cho một app | Chi tiết ở §4.2 |
| Dữ liệu cá nhân | Known Folder: Documents, Desktop, Downloads, Pictures, Videos, Music | Chỉ hiện tổng và thư mục lớn, không gợi ý xoá |
| Chưa nhận ra | Thư mục lớn không gán được cho app nào | Danh sách ở §4.3 |
| Không đọc được | Dung lượng đã dùng trừ tổng đã đếm | Thư mục bị từ chối quyền, System Volume Information (bản sao bóng), siêu dữ liệu NTFS, tài khoản khác |

### 4.2 Danh sách ứng dụng

Xếp theo dung lượng trên ổ đang xem, lớn nhất trước.

| Cột | Nội dung |
|---|---|
| Ứng dụng | Tên hiển thị, nhà phát hành, biểu tượng nếu có |
| Trên ổ này | Tổng dung lượng các thư mục của app trên ổ đang xem |
| Ở ổ khác | Phần nằm ở ổ khác. Ví dụ: cài ở D: nhưng dữ liệu ở C: |
| Trạng thái | Đã cài · Đã gỡ (dữ liệu sót lại) · Gói Store · Không rõ |
| Lần dùng gần nhất | Lần chạy cuối theo UserAssist (§5.4) nếu Windows có ghi. Không có thì lấy file mới nhất trong thư mục dữ liệu, ghi là "gần đúng" |
| Mức chắc chắn | Chắc chắn · Theo tên (§5.5) |
| Gợi ý | §4.4 |

Mở rộng một app để thấy từng thư mục: đường dẫn, vai trò (Cài đặt · Dữ liệu · Dữ liệu chung của máy · Gói cài đặt · Gói Store), dung lượng, số file, lần ghi gần nhất, 5 file lớn nhất, nút **Mở thư mục**.

### 4.3 Thư mục lớn chưa nhận ra

Đây là phần Khám phá (FR-10) khi chưa có rule. Liệt kê các thư mục trên ngưỡng (mặc định 500 MB) không thuộc app, Windows hay dữ liệu cá nhân, sâu nhất có thể mà vẫn trên ngưỡng. Mỗi dòng có nút Mở thư mục. Ví dụ: `C:\Android`, `C:\xampp`, `C:\Python311`, `C:\Users\<tên>\.ollama`.

### 4.4 Gợi ý

Chỉ là lời gợi ý kèm cách tự làm. Không có nút thực hiện.

| Gợi ý | Khi nào | Mức chắc chắn | Người dùng tự làm |
|---|---|---|---|
| Cân nhắc gỡ app | App đã cài, lớn hơn ngưỡng (mặc định 1 GB), không có ghi mới trong N tháng (mặc định 6) | Chắc chắn về dung lượng, gần đúng về "không dùng" | Mở Cài đặt › Ứng dụng |
| Dữ liệu sót lại | Thư mục dữ liệu khớp một app **đã gỡ** | Chỉ khi gán được chắc chắn, hoặc theo tên **và** app đó không còn trong danh sách đã cài | Mở thư mục, tự xem |
| Dữ liệu của app nằm ở C: dù app cài ở ổ khác | Có thư mục ở C: và thư mục cài ở ổ khác | Chắc chắn | Xem cài đặt của app để đổi chỗ lưu |
| File ngủ đông (`hiberfil.sys`) | Lớn hơn 1 GB | Chắc chắn | Hướng dẫn `powercfg /h off` hoặc `/h /type reduced`, nói rõ mất tính năng gì |
| Bản Windows cũ (`Windows.old`), kho thành phần (`WinSxS`) | Có và lớn | Chắc chắn | Hướng dẫn Cài đặt › Lưu trữ › Tệp tạm thời |
| Thư mục lớn chưa nhận ra | §4.3 | Không rõ app | Mở thư mục, tự xem |

Phần "dọn cache an toàn trong app" và "chuyển dữ liệu sang ổ khác" cần biết cấu trúc từng app nên chỉ có khi có rule (§8: M4 cho phần cache; chuyển sang ổ khác lên kế hoạch riêng).

## 5. Cách làm

### 5.1 Các bước

Một lần chạy đi từ chọn ổ tới báo cáo. Mọi nguồn (Windows, quét, rule) chỉ đưa ra lời nhận; việc quyết định thư mục thuộc app nào nằm ở một chỗ (§5.6).

```mermaid
flowchart TD
    chon["Chọn ổ<br/>mặc định: ổ hệ thống"]
    kiemtra["Kiểm tra ổ<br/>DiskHealthCheck, không lưu lịch sử"]
    nguyhiem{"Ổ đang nguy hiểm?"}
    boqua["Bỏ qua ổ này"]
    motluong["Quét 1 luồng,<br/>đầu báo cáo nhắc sao lưu (§5.9)"]
    danhmuc["Danh mục app (§5.4)<br/>Uninstall, gói Store, Package Cache,<br/>App Paths, Start Menu, UserAssist, tiến trình"]
    quet["Quét kích thước (§5.2)<br/>cả ổ, chỉ metadata, khử hardlink"]
    rule["Rule (từ M4)"]
    loinhan["Lời nhận: thư mục X thuộc app A (§5.5)"]
    quyetdinh["Quyết định khi không khớp<br/>K1–K6 (§5.6)"]
    nhom["Chia nhóm toàn ổ (§5.7)<br/>Windows · File hệ thống · Ứng dụng ·<br/>Dữ liệu cá nhân · Chưa nhận ra · Không đọc được"]
    goiy["Gợi ý (§4.4)"]
    ketqua["Bảng CLI · --json ·<br/>báo cáo ung-dung_#lt;giờ#gt;.html · màn hình GUI"]

    chon --> kiemtra --> nguyhiem
    nguyhiem -- "Có, với --skip-failing-disks" --> boqua
    nguyhiem -- "Có" --> motluong --> danhmuc
    nguyhiem -- "Không" --> danhmuc
    danhmuc --> quet --> loinhan
    rule -.-> loinhan
    loinhan --> quyetdinh --> nhom --> goiy --> ketqua
```

### 5.2 Quét kích thước (`DonO.Core/Scanning/FolderScanner`)

- Liệt kê bằng `DirectoryReader.Read` (DonO.Native): `GetFileInformationByHandleEx(FileIdBothDirectoryInfo)`, đường dẫn `\\?\`, đọc được đường dẫn dài.
- Bỏ qua: reparse point (junction, symlink; ví dụ `AppData\Local\Application Data` trỏ vòng), file chỉ có trên mạng (tính dung lượng đang chiếm trên đĩa, thường bằng 0).
- **Khử hardlink:** nhớ `(volume, FileId)` của mọi file đã đếm; gặp lại thì không cộng. Bộ nhớ khoảng 40 MB cho một triệu file. Thư mục nào có file bị bỏ vì trùng `FileId` thì đánh dấu "có hardlink", dung lượng ghi "ước tính".
- **Song song theo đĩa vật lý** (như `IndexBuilder` của DupScan): SSD `min(ProcessorCount, 8)` luồng, HDD 2 luồng, ổ đang nguy hiểm 1 luồng. Các phân vùng trên cùng một đĩa dùng chung hàng đợi. Mặc định quét từng ổ một.
- **Kết quả giữ gọn:** không giữ danh sách file. Mỗi thư mục giữ: cha, tên, dung lượng trên đĩa, kích thước, số file, số thư mục, lần ghi mới nhất trong cây con, cờ (có link bị bỏ qua, có hardlink, không đọc được). Năm file lớn nhất chỉ giữ cho các thư mục mà về sau có thể hiện ra (app và thư mục chưa nhận ra).
- **Không đọc được:** lỗi từ chối quyền ghi lại theo thư mục, kèm mã lỗi. Lỗi thiết bị (`ERROR_NOT_READY`, `ERROR_IO_DEVICE`, …) thì dừng toàn bộ lần quét, như `DiskAccess.IsDeviceFailure` của DupScan.
- **Đối chiếu:** `GetDiskFreeSpaceEx` cho dung lượng đã dùng; phần chênh với tổng đã đếm là nhóm "Không đọc được".
- Có tiến độ (số thư mục, số file, dung lượng đã đếm) và Hủy được.

### 5.3 Windows biết gì về thư mục của app

**Windows không ghi lại thư mục nào thuộc app nào**, trừ app đóng gói (Store/MSIX). Một app thường (Win32) cứ tự ghi vào `%LOCALAPPDATA%\<tên nó chọn>`; đó chỉ là thói quen, không phải đăng ký. Trên NTFS, chủ của file là **tài khoản người dùng**, không phải app. Nhật ký thay đổi của NTFS (USN) ghi file nào đổi nhưng không ghi app nào đổi. Chính trang Cài đặt › Lưu trữ của Windows cũng xếp phần không biết của ai vào mục "Khác".

Những gì Windows có ghi:

| Windows ghi | Biết được | Không biết | Quyền |
|---|---|---|---|
| Registry Uninstall | Tên, nhà phát hành, đôi khi thư mục cài đặt | Thư mục dữ liệu. App không có bộ cài (chép vào là chạy) thì không có mục nào | Thường |
| Gói Store/MSIX | **Mọi** thư mục của gói. Windows còn chuyển chỗ ghi `AppData` của gói vào `Packages\<gói>` | — | Thường |
| App Paths, shortcut trong Start Menu | Đường dẫn file chạy (exe), tức là thư mục cài đặt | Thư mục dữ liệu | Thường |
| UserAssist (HKCU) | Exe đã được mở từ Explorer, số lần chạy, **lần chạy cuối** | Thư mục dữ liệu; chương trình mở từ dòng lệnh | Thường |
| Tiến trình đang chạy | Đường dẫn exe | Chỉ lúc app đang chạy | Thường |
| Restart Manager | App nào **đang mở** một file cụ thể | File đã đóng; không liệt kê được "app này dùng những thư mục nào" | Thường |
| BAM, Prefetch, Amcache | Exe đã chạy, lần chạy; Prefetch có một phần file app chạm tới lúc khởi động | Không đầy đủ, định dạng nén, đọc khó | **Quản trị** |

Hai điều cần biết về những gì Windows ghi:

- **`InstallLocation` không phải lúc nào cũng có.** Với gói Windows Installer, giá trị này lấy từ thuộc tính `ARPINSTALLLOCATION`, và gói phải tự đặt thuộc tính đó. Bộ cài loại khác thì tự quyết định ghi gì vào khoá Uninstall. Windows không kiểm tra các giá trị này. Vì vậy mục thiếu `InstallLocation` phải suy thư mục từ `DisplayIcon` và `UninstallString`, và mục có `InstallLocation` cũng có thể sai (§5.5).
- **App không có bộ cài thì không có mục Uninstall, App Paths hay shortcut trong Start Menu.** Ví dụ: DonO phát hành dạng exe đơn lẻ, không có bộ cài (REQUIREMENTS NFR-06). Người dùng chép DonO vào `D:\Tools\DonO` rồi mở `DonO.exe` từ Explorer, thì UserAssist có một mục cho exe này. Như vậy Windows biết **exe ở đâu**, nhưng không biết DonO ghi vào `%LOCALAPPDATA%\DonO` và `Documents\DonO`.

Kết luận: **thư mục cài đặt** tìm được khá đầy đủ một cách tự động. **Thư mục dữ liệu** của app thường thì chỉ đoán theo tên (§5.5), hoặc phải có người biết app đó ghi lại (rule).

### 5.4 Danh mục app (`DonO.Core/Apps/AppInventory`)

| Nguồn | Đọc gì | Dùng để |
|---|---|---|
| Registry `…\CurrentVersion\Uninstall` (HKLM 64-bit, 32-bit, HKCU) | `DisplayName`, `Publisher`, `InstallLocation`, `DisplayIcon`, `UninstallString`, `InstallDate`, `EstimatedSize` | Thư mục cài đặt; tên và nhà phát hành để khớp theo tên |
| Như trên, lọc | Bỏ `SystemComponent=1`, mục có `ParentKeyName` (bản cập nhật), `ReleaseType` là Update/Hotfix | Không liệt kê bản vá như một app |
| `ProgramData\Package Cache\{GUID}` | Tên thư mục là mã sản phẩm, trùng tên khoá Uninstall | Gán gói cài đặt đã lưu cho đúng app |
| Gói Store: `HKCU\Software\Classes\Local Settings\Software\Microsoft\Windows\CurrentVersion\AppModel\Repository\Packages` | Tên gói, tên hiển thị, thư mục gói | Gán `%LOCALAPPDATA%\Packages\<PackageFamilyName>` |
| `%LOCALAPPDATA%\Programs\*` | App cài cho riêng người dùng không đăng ký Uninstall đầy đủ | Bổ sung thư mục cài đặt |
| App Paths (HKLM, HKCU) | Đường dẫn exe | Thư mục cài đặt của app không có mục Uninstall |
| Shortcut `.lnk` trong Start Menu (của người dùng và của máy) | Đích của shortcut. Phải mở các file `.lnk` nhỏ: ngoại lệ duy nhất của "không mở file" | Như trên |
| UserAssist (HKCU, tên giá trị mã hoá ROT13) | Exe đã mở từ Explorer, số lần chạy, lần chạy cuối | Tìm app chép vào là chạy (như DonO, §5.3); cột "Lần dùng gần nhất" |
| Tiến trình đang chạy | Đường dẫn exe | Như trên, cho app đang mở lúc quét |

Thư mục cài đặt suy từ đường dẫn exe (App Paths, Start Menu, UserAssist, tiến trình):

- Bắt đầu từ thư mục chứa exe. Tên thư mục là `bin`, `x64`, `x86` hay số phiên bản (`app-1.2.3`) thì lên một cấp.
- Không bao giờ lên tới chính gốc chương trình (`Program Files`, `%LOCALAPPDATA%\Programs`, gốc ổ) hay thư mục cấp nhà phát hành (§5.5).
- Exe nằm trong Windows, Temp, Downloads, Desktop hay thư mục cá nhân khác thì không cho thư mục cài đặt nào.

Ví dụ: `D:\Tools\DonO\DonO.exe` cho `D:\Tools\DonO`; `C:\Program Files\Google\Chrome\Application\chrome.exe` cho `…\Chrome\Application`; một `setup.exe` trong Downloads thì không cho gì.

- Đường dẫn trong Registry còn giữ chữ ổ cũ khi người dùng đã đổi chữ ổ: thử tìm cùng thư mục ở các ổ khác, như `ZoneClassifier.Locate` đang làm. Phần đọc Registry này chuyển từ DupScan sang Core để hai chức năng dùng chung (§6).
- Gộp các mục Uninstall của cùng một sản phẩm (ví dụ nhiều thành phần của Visual Studio) theo thư mục cài đặt chung hoặc nhà phát hành và tên gốc.

### 5.5 Gán thư mục cho app

Mỗi bước đưa ra **lời nhận**: "thư mục X thuộc app A", kèm nguồn và mức chắc chắn. Mọi lời nhận được gom lại rồi mới quyết định, theo §5.6. Thứ tự trong bảng là thứ tự tin cậy.

| Bước | Cách gán | Mức chắc chắn |
|---|---|---|
| 1 | Thư mục cài đặt: từ Registry Uninstall (`InstallLocation`, thư mục của `DisplayIcon`, `UninstallString`), và thư mục exe từ App Paths, Start Menu, UserAssist, tiến trình đang chạy (§5.4) | Chắc chắn |
| 2 | `ProgramData\Package Cache\{GUID}` theo mã sản phẩm | Chắc chắn |
| 3 | `%LOCALAPPDATA%\Packages\<PackageFamilyName>` theo gói Store | Chắc chắn |
| 4 | Target của rule (từ M4) | Chắc chắn |
| 5 | **Theo tên** trong các vùng dữ liệu: `%LOCALAPPDATA%`, `%APPDATA%`, `LocalLow`, `%PROGRAMDATA%`, thư mục ẩn trong hồ sơ, thư mục ở gốc ổ, thư mục con của Documents. Khớp tên thư mục (một hoặc hai cấp: `<Nhà phát hành>\<Sản phẩm>`) với tên app, tên thư mục cài đặt và tên exe, đã chuẩn hoá (bỏ số phiên bản, `x64`, `Inc.`, `Corporation`, khoảng trắng, dấu). | Theo tên |
| 6 | **Gộp cùng tên khi không biết app:** thư mục cùng tên nằm ở từ hai vùng trở lên (ví dụ `%LOCALAPPDATA%\Foo` và `%APPDATA%\Foo`) thành một nhóm "Foo (không có trong danh sách app)" | Theo tên |
| 7 | Còn lại: thư mục lớn trên ngưỡng vào "Chưa nhận ra" | — |

Bước 1, 5 và 6 chạy tự động với mọi app, kể cả app chưa ai biết. Chỉ bước 4 cần người viết sẵn cho từng app.

Quy tắc tránh gán nhầm:

- Điều Windows ghi cũng có thể sai, vì bộ cài tự khai. Thư mục cài đặt trỏ vào thư mục chung thì bỏ: gốc ổ, `Program Files`, `Program Files (x86)`, `Windows`, hồ sơ người dùng, `AppData`, `ProgramData`, các thư mục cá nhân (dùng chung danh sách với DESIGN §B4.3b). Ví dụ: người dùng chọn cài một app vào gốc ổ `E:\`, hoặc bộ cài ghi thư mục cha thay vì thư mục của app, thì `InstallLocation` là `E:\`. Tin theo thì cả ổ E: bị tính là của app đó.
- Thư mục cấp nhà phát hành (`AppData\Local\Microsoft`, `Google`, `Adobe`) không gán cả khối cho một app. Đi xuống một cấp và gán từng thư mục con. Phần còn lại ghi là "Dữ liệu chung của <nhà phát hành>".
- Một thư mục khớp theo tên với nhiều app thì không gán, đưa vào "Chưa nhận ra" kèm các app có thể là chủ.
- Thư mục khớp theo tên với một app **không còn cài** chỉ được gọi là "có thể là dữ liệu sót lại".
- Vùng cấm của PathGuard (DESIGN §B4.3) không bao giờ bị gán là dữ liệu sót lại.
- Thư mục trong Documents (và các thư mục cá nhân khác) gán cho app thì có vai trò "Trong Documents: có thể có file của bạn". Không có gợi ý nào cho các thư mục này, trừ mục rule đã khai (§5.6).

**Ví dụ** (đường dẫn mặc định, có thể khác trên từng máy):

| Thư mục | Gán bằng | Kết quả khi chỉ có Registry và khớp tên |
|---|---|---|
| `C:\Program Files\Google\Chrome\Application` | Bước 1: `InstallLocation` của mục Uninstall "Google Chrome" | Google Chrome · Chắc chắn |
| `%LOCALAPPDATA%\Google\Chrome\User Data` | Bước 5: hai cấp `Google\Chrome` khớp nhà phát hành "Google" và tên "Chrome" | Google Chrome · Theo tên |
| `%LOCALAPPDATA%\Packages\MSTeams_8wekyb3d8bbwe` | Bước 3: gói Store | Microsoft Teams · Chắc chắn |
| `%LOCALAPPDATA%\Docker` | Bước 5: "Docker" khớp từ đầu của "Docker Desktop" | Docker Desktop · Theo tên |
| `%LOCALAPPDATA%\Android\Sdk`, `%USERPROFILE%\.android` | Bước 5: "Android" khớp từ đầu của "Android Studio" | Android Studio · Theo tên |
| `D:\Tools\DonO` | Bước 1: UserAssist ghi `D:\Tools\DonO\DonO.exe` đã chạy (không có mục Uninstall) | DonO · Chắc chắn |
| `%LOCALAPPDATA%\DonO`, `Documents\DonO` | Bước 5: cùng tên với thư mục cài đặt `D:\Tools\DonO` | DonO · Theo tên. Phần trong Documents ghi "có thể có file của bạn" |
| `%USERPROFILE%\.gradle` | Tên không liên quan tới app nào đã cài | **Chưa nhận ra** (vẫn hiện, kèm dung lượng) |
| `%LOCALAPPDATA%\npm-cache` | "npm-cache" không khớp tên "Node.js" | **Chưa nhận ra** |
| `%USERPROFILE%\.nuget\packages` | "nuget" không khớp "Visual Studio" hay ".NET SDK" | **Chưa nhận ra** |

Ba dòng cuối là loại thư mục mà không cách tự động nào gán được, vì Windows không ghi thư mục nào của app nào (§5.3). Chỉ tri thức riêng về từng app (rule) mới gán được (Q-14).

### 5.6 Khi rule và tự phát hiện không khớp

Hai tầng (Q-14) sẽ có lúc nói khác nhau: rule viết cho bản app cũ, bộ cài khai sai, hai app dùng chung thư mục, hoặc một thư mục trông như cache mà lại có file của người dùng. Nguyên tắc chung giữ đúng REQUIREMENTS P-05: **thà bỏ sót còn hơn xoá nhầm**. Khi các nguồn không khớp thì chọn cách hiểu dẫn tới **ít gợi ý dọn hơn**, và **cho người dùng thấy chỗ không khớp**, không giấu đi.

**Sáu quy tắc**

| Mã | Quy tắc | Vì sao |
|---|---|---|
| K1 | **Ai là chủ thư mục:** nguồn chắc chắn (Windows ghi, đã qua lọc §5.5; target của rule) thắng khớp tên; khớp tên thắng gộp cùng tên. Lời nhận yếu hơn bị bỏ, không coi là xung đột. | Rule là tri thức người đã kiểm chứng, đoán theo tên thì không |
| K2 | **Thư mục sâu hơn thắng trong phần của nó.** Lời nhận cho thư mục con chỉ lấy phần con; thư mục cha giữ phần còn lại. Mỗi byte chỉ được tính ở một chỗ. | Rule thường chia nhỏ bên trong thư mục mà tầng tự động gán cả khối |
| K3 | **Rủi ro chỉ đi lên.** Tầng tự động không bao giờ hạ rủi ro rule đã khai. Nó chỉ thêm dấu hiệu bất thường vào công thức rủi ro hiệu lực (DESIGN §B5, §B13). Phần không có rule nào phủ thì **không có mức rủi ro**, nên không có gợi ý dọn, chỉ có "Mở thư mục". | Tự động biết "của ai", không biết "xoá được không" |
| K4 | **Hai nguồn chắc chắn nói khác nhau:** hiện cả hai, tính dung lượng một lần, ghi "Dùng chung: A, B", và **không gợi ý gì** cho thư mục đó. | Không đủ căn cứ để chọn bên nào |
| K5 | **Đã cài hay đã gỡ: còn nghi thì coi là đang cài.** Chỉ gọi "dữ liệu sót lại" khi mọi nguồn cùng nói không còn cài. Một nguồn nói còn cài là đủ để không gợi ý. | Gọi nhầm app đang dùng là "sót lại" thì người dùng có thể mất dữ liệu thật |
| K6 | **Rule lệch thực tế:** target của rule không còn, mà tầng tự động thấy thư mục của cùng app ở chỗ khác, thì dùng kết quả tự động (mức "theo tên"), ghi "rule có thể đã cũ". Không bao giờ coi thư mục mới là an toàn như thư mục trong rule cũ. | App đổi cấu trúc ở bản mới là chuyện thường; rule chưa kịp sửa |

Với mỗi thư mục, ai là chủ và có được gợi ý dọn hay không được quyết định như sau. K2 áp dụng trước: thư mục con có lời nhận riêng thì được xét riêng.

```mermaid
flowchart TD
    batdau["Các lời nhận cho một thư mục<br/>(phần thư mục con có lời nhận riêng được xét riêng, K2)"]
    chacchan{"Có nguồn chắc chắn?<br/>Windows ghi (đã lọc) hoặc rule"}
    cungapp{"Các nguồn chắc chắn<br/>cùng chỉ một app?"}
    dungchung["Dùng chung: A, B (K4)<br/>tính một lần, không gợi ý,<br/>ghi vào Chỗ chưa khớp"]
    corule{"Có rule phủ thư mục này?"}
    chixem["Gán chắc chắn, không có mức rủi ro<br/>chỉ có Mở thư mục (K3)"]
    ruiro["Rủi ro hiệu lực = max(rule, kind, vị trí, bất thường)<br/>K3, DESIGN §B5, §B13"]
    goiy["Gợi ý theo rủi ro hiệu lực"]
    theoten{"Khớp tên hoặc<br/>cùng tên ở nhiều vùng?"}
    ganten["Gán theo tên<br/>không gợi ý dọn"]
    chuanhanra["Chưa nhận ra (nếu trên ngưỡng)"]

    batdau --> chacchan
    chacchan -- "Có" --> cungapp
    cungapp -- "Không" --> dungchung
    cungapp -- "Có" --> corule
    corule -- "Không" --> chixem
    corule -- "Có" --> ruiro --> goiy
    chacchan -- "Không" --> theoten
    theoten -- "Có" --> ganten
    theoten -- "Không" --> chuanhanra
```

"Dữ liệu sót lại" (K5) và "rule có thể đã cũ" (K6) được xét riêng cho từng app:

```mermaid
flowchart TD
    app["Một app có thư mục dữ liệu"]
    concai{"Có nguồn nào nói app còn cài?<br/>Uninstall, gói Store, App Paths, Start Menu,<br/>tiến trình, detect của rule theo bản cài"}
    dangcai["Coi là đang cài (K5)"]
    sotlai["Có thể là dữ liệu sót lại<br/>chỉ gợi ý mở thư mục để xem"]
    targetcon{"Target của rule còn tồn tại?"}
    cu["Rule có thể đã cũ (K6)<br/>thư mục mới chỉ ở mức theo tên"]
    binhthuong["Theo rule"]

    app --> concai
    concai -- "Có" --> dangcai --> targetcon
    concai -- "Không" --> sotlai
    targetcon -- "Có" --> binhthuong
    targetcon -- "Không, nhưng thấy thư mục cùng app chỗ khác" --> cu
```

**Các trường hợp cụ thể**

| Trường hợp | Ví dụ | Theo quy tắc | Kết quả |
|---|---|---|---|
| Rule chia nhỏ thư mục mà tự động gán cả khối | Tự động: `%LOCALAPPDATA%\Google\Chrome` của Chrome (theo tên). Rule Chrome: `…\User Data\<hồ sơ>\Cache` là cache (Safe), `…\User Data\<hồ sơ>` là dữ liệu người dùng (Critical) | K2 | Ba phần: cache (gợi ý được), dữ liệu người dùng (chỉ xem), "dữ liệu khác của Chrome, chưa phân loại" (chỉ xem) |
| Rule gán thư mục mà tự động đoán app khác | Tự động: `%LOCALAPPDATA%\Android` của Android Studio (theo tên). Rule: `%LOCALAPPDATA%\Android\Sdk` của "Android SDK", dùng chung cho Android Studio và Flutter | K1, K2 | `Sdk` theo rule; phần còn lại của `Android` vẫn của Android Studio |
| Rule gán thư mục tên lạ | `%USERPROFILE%\.gradle`: tự động "chưa nhận ra"; rule: Gradle | K1 | Gradle, chắc chắn. Rời khỏi danh sách "Chưa nhận ra" |
| Windows ghi sai | Một app khai `InstallLocation` là gốc ổ `E:\` | Lọc §5.5 | Bỏ lời nhận này; app đó chỉ còn các thư mục tìm được bằng cách khác |
| Nhiều mục Uninstall cùng một thư mục | Một bộ sản phẩm cài nhiều gói (gói chính, gói ngôn ngữ, công cụ kèm theo), mỗi gói một mục Uninstall, cùng thư mục cài đặt | K4 (hợp lệ) | Gộp thành một app nếu cùng nhà phát hành và tên gốc (§5.4); không thì "Dùng chung" |
| Target của rule trùng thư mục cài đặt của app khác | Rule của app A nhận đúng thư mục Windows ghi là của app B | K4 | "Dùng chung: A, B", không gợi ý. Ghi vào phần "Chỗ chưa khớp" |
| Hai rule của hai app cùng nhận một thư mục | Hai pack cùng khai một target | K4 | Như trên. `DonO.RuleLint` cảnh báo ngay khi viết rule, để ít khi gặp ở máy người dùng |
| Rule nói "có cài", tự động không thấy bản cài | `detect` của rule VS Code là `pathExists %APPDATA%/Code`; app đã gỡ nhưng thư mục dữ liệu còn, nên `detect` vẫn đúng | K5 | Không gọi là "sót lại" khi còn nguồn nào nói có cài. Muốn phát hiện được dữ liệu sót lại thì `detect` phải dựa vào dấu hiệu **bản cài** (mục Uninstall, gói Store, exe), không dựa vào thư mục dữ liệu (cập nhật RULES §3.1 và lint ở M4) |
| Tự động thấy bản cài, rule nói không có | Rule `detect` theo mục Uninstall tên cũ; app bản mới đổi tên | K5, K6 | Coi là đang cài; ghi "rule có thể đã cũ" |
| Rule nói cache, nhưng thư mục có dấu hiệu dữ liệu người dùng | Mục cache có file `.docx`, `.psd` (đuôi "dữ liệu người dùng", DESIGN §B4.3d) không nằm trong `expectedExtensions`, hoặc lớn vượt xa `typicalMaxGB` | K3 (DESIGN §B13) | Nâng rủi ro lên ít nhất Warning, bỏ tick, giải thích lý do |
| Thư mục của rule nằm trong Documents hay thư mục cá nhân | Rule 3ds Max có target `{Documents}/3ds Max 20??/autoback` (RULES §11.2) | K3 | Gợi ý được vì có rule, nhưng rủi ro ít nhất Warning (sàn theo vị trí, DESIGN §B4.2). Thư mục trong Documents mà chỉ gán theo tên thì không có gợi ý |
| Target của rule không còn, app có thư mục ở chỗ khác | App bản mới chuyển cache sang thư mục khác | K6 | Thư mục mới: "theo tên", không gợi ý. `dono-cli rules test` và báo cáo đều ghi "rule có thể đã cũ" |

**Người dùng thấy gì**

- Mỗi thư mục ghi **nguồn**: "Windows ghi", "Rule `<itemId>`", "Theo tên", hoặc "Dùng chung".
- Báo cáo có phần **Chỗ chưa khớp**, liệt kê các trường hợp K4, K5, K6 và lý do. Phần này cũng là đầu vào để sửa rule: nút báo cáo lên GitHub (FR-23) có thể điền sẵn.
- Không gợi ý dọn nào dựa trên thư mục đang "Dùng chung", "Theo tên" hay "rule có thể đã cũ".

**Cách làm trong mã**

- Mỗi nguồn trả về danh sách `FolderClaim(Path, App, Source, Certainty, ItemId?, Kind?, Risk?)`.
- `AppAttribution.Resolve(claims, tree)` gom lời nhận theo thư mục, áp K1–K6, trả về gán cuối cùng của từng thư mục và danh sách `AttributionConflict`. Đây là hàm thuần, không đọc ổ hay Registry, nên mỗi dòng của bảng trên là một test.
- Rủi ro hiệu lực vẫn tính ở một chỗ duy nhất (risk engine, DESIGN §B5). `AppAttribution` chỉ chuyển cho nó các dấu hiệu bất thường.

### 5.7 Phân nhóm Windows và file hệ thống

- `%WINDIR%` là nhóm Windows. Phần trong đó đã gán cho app ở bước 1–4 (hiếm) thì tính cho app.
- `pagefile.sys`, `hiberfil.sys`, `swapfile.sys` đọc từ danh sách thư mục gốc, không cần mở file.
- `C:\Windows\Installer`, `SoftwareDistribution` thuộc Windows, kèm hướng dẫn chứ không gợi ý xoá tay.

### 5.8 Không có quyền quản trị

- Không đọc được: `Program Files\WindowsApps`, `System Volume Information`, hồ sơ của tài khoản khác, một số thư mục trong `Windows`. Các phần này vào nhóm "Không đọc được", kèm danh sách thư mục bị từ chối.
- Hồ sơ của tài khoản khác: chỉ hiện "Tài khoản khác: không đọc được" khi không có quyền.
- Về sau có thể đọc thêm bằng tiến trình phụ có quyền quản trị, như cách đọc SMART (GUI.md §6). Không nằm trong kế hoạch này.

### 5.9 Ổ đang nguy hiểm

Đã chốt (Q-11, 2026-12-14). Ổ cần giải phóng nhất thường là ổ hệ thống (G1), và đó cũng có thể là ổ `disks` đánh giá **Nguy hiểm**. Từ chối quét thì người dùng không có công cụ đúng lúc cần dọn.

Khác với tìm trùng (đọc nội dung rất nhiều file), chức năng này chỉ đọc danh mục thư mục, tải nhỏ hơn nhiều. Vì vậy:

- Vẫn quét ổ nguy hiểm, nhưng một luồng, dừng ngay khi có lỗi thiết bị.
- Đầu báo cáo có lời nhắc: "DonO xếp ổ này ở mức Nguy hiểm; ổ chưa chắc sẽ hỏng. Giải phóng dung lượng không làm đổi mức này; hãy sao lưu dữ liệu quan trọng trước."
- Có `--skip-failing-disks` cho ai muốn từ chối như `dupes`.

## 6. Kiến trúc và mã nguồn

Các phần mới nằm trong DonO.Core và DonO.Workflows, giữ đúng quy tắc phụ thuộc của DESIGN §A2. DupScan vẫn không tham chiếu Core; nó nhận danh sách thư mục cài đặt từ Workflows.

```mermaid
flowchart LR
    app["DonO.App<br/>DonO.exe"]
    cli["DonO.Cli<br/>dono-cli.exe"]
    subgraph wf["DonO.Workflows"]
        usage["Apps/AppUsage (mới)"]
    end
    subgraph core["DonO.Core"]
        scanner["Scanning/FolderScanner (mới)<br/>dùng chung với quét theo rule"]
        inventory["Apps/AppInventory (mới)<br/>chuyển phần đọc Uninstall từ DupScan"]
        attribution["Apps/AppAttribution (mới)"]
        disks["Disks/ (có sẵn)"]
    end
    dupscan["DonO.DupScan"]
    native["DonO.Native"]

    app --> wf
    cli --> wf
    wf --> core
    wf -- "thư mục cài đặt qua DupScanOptions" --> dupscan
    core --> native
    dupscan --> native
```

- `FolderScanner` và `AppInventory` nằm ở **DonO.Core**, đúng chỗ DESIGN §A2 để dành cho `Scanning/` và phần "phát hiện app đã cài". Quét theo rule sau này dùng lại.
- **DonO.Workflows/Apps**: `AppUsage` ghép kiểm tra ổ, danh mục app, quét, gán, gợi ý, ghi báo cáo. Kèm `AppText` (câu chữ), `AppHtmlReport` và khuôn `apps-report.html`. Cả CLI và GUI dùng phần này.
- **DupScan** vẫn không tham chiếu Core. Thay vì tự đọc Registry, nó nhận danh sách thư mục cài đặt từ Workflows qua `DupScanOptions` (đổi nhỏ, làm ở M2).
- Phần dừng khi ổ ngừng phản hồi: Core có bản riêng, cùng danh sách mã lỗi với `DiskAccess` của DupScan. Chấp nhận trùng nhỏ này để giữ quy tắc phụ thuộc.

Giao diện module dự kiến:

| Kiểu | Vai trò |
|---|---|
| `FolderScanner.Scan(roots, FolderScanOptions, progress, ct) → FolderScanResult` | Cây thư mục đã cộng dồn, thư mục không đọc được, dung lượng đã dùng của từng ổ |
| `AppInventory.Read() → IReadOnlyList<InstalledApp>` | App đã cài, gói Store, Package Cache, exe từ App Paths, Start Menu, UserAssist, tiến trình. Đọc Registry và các shortcut `.lnk` |
| `AppAttribution.Claims(scan, apps, knownFolders, rules) → IReadOnlyList<FolderClaim>` | Lời nhận của mọi nguồn (§5.5) |
| `AppAttribution.Resolve(claims, scan) → AppUsageModel` | Áp K1–K6 (§5.6): app → thư mục (vai trò, nguồn, mức chắc chắn), nhóm toàn ổ, chưa nhận ra, chỗ chưa khớp. Hàm thuần |
| `AppSuggestions.For(model, options) → IReadOnlyList<AppSuggestion>` | Gợi ý §4.4 |
| `AppUsage.Run(drives, AppUsageOptions, progress, ct) → AppUsageResult` (Workflows) | Toàn bộ quy trình, ghi `ung-dung_<giờ>.html` vào `Documents\DonO` qua `ReportTarget` |

## 7. Lệnh và màn hình

### 7.1 `dono-cli apps`

```text
dono-cli apps [ổ...] [--top 30] [--min-size 500MB] [--json] [--html <path> | --no-html] [--skip-failing-disks]
```

- Không ghi ổ thì quét ổ hệ thống. Ghi chữ ổ thì quét các ổ đó, từng ổ một.
- In ra: thanh nhóm của từng ổ, bảng app lớn nhất (`--top`), thư mục lớn chưa nhận ra, gợi ý, đường dẫn báo cáo.
- `--json` xuất `AppUsageResult`. Mã thoát 0 cả khi có cảnh báo. Mã khác 0 khi không quét được ổ nào.
- Lệnh `discover` ở DESIGN §A5.3 trở thành phần "Thư mục lớn chưa nhận ra" của lệnh này (đã chốt, Q-13).

### 7.2 Màn hình "Ứng dụng chiếm ổ"

- Nằm trong nhóm **Ổ đĩa và dữ liệu**, cạnh Ổ đĩa và Dữ liệu trùng, cùng bố cục hai cột: chọn ổ bên trái với nút Quét và Hủy, kết quả bên phải gồm tóm tắt, thẻ, lời nhắc, báo cáo nhúng.
- Nút **Mở thư mục** (Explorer chọn sẵn) và **Mở trang Ứng dụng của Windows** (`ms-settings:appsfeatures`). Không có nút xoá hay gỡ.
- Khi các màn hình dọn dẹp (Tổng quan, Chi tiết) có chức năng, chúng dùng lại cùng dữ liệu.

## 8. Kế hoạch phát triển

Mỗi mốc là một thay đổi nhỏ, build và test được riêng, và chỉ đọc. Mốc nào có thay đổi ở CLI hay App thì chạy thử bản publish theo kịch bản ở §9.

| Mốc | Nội dung | Kết quả dùng được | Xong khi |
|---|---|---|---|
| **M0** Chốt thiết kế | Q-11…Q-14 đã chốt 2026-12-14 (§11). Cập nhật REQUIREMENTS (thêm FR-27, chuyển câu hỏi đã chốt thành D-xx), DESIGN §A2, §A5.2, §A5.3, GUI.md §2. | Tài liệu thống nhất | Không còn câu hỏi mở cho M1–M3 |
| **M1** Scanner | `Core/Scanning/FolderScanner` (§5.2): hàng đợi theo đĩa, khử hardlink, bỏ link, ghi thư mục không đọc được, dừng khi lỗi thiết bị, tiến độ, Hủy. Lệnh tạm `dono-cli apps --folders-only`: thư mục lớn nhất và phần chênh "Không đọc được". | Biết ngay thư mục nào lớn nhất trên C: | Test cây giả qua. Dung lượng `Program Files` và `%LOCALAPPDATA%` lệch ≤ 2% so với "Size on disk" của Explorer. Đo thời gian quét cả ổ C |
| **M2** Danh mục app và gán thư mục (tầng tự động) | `Core/Apps/AppInventory` (§5.4: Uninstall, gói Store, Package Cache, App Paths, Start Menu, UserAssist, tiến trình đang chạy), lọc thư mục cài đặt sai (§5.5). `AppAttribution` theo mô hình lời nhận: `FolderClaim`, `Resolve` với K1, K2, K4, K5 (§5.6), `AttributionConflict`. Chia nhóm toàn ổ (§5.7). DupScan nhận danh sách thư mục cài đặt qua `DupScanOptions` thay vì tự đọc Registry. | Danh sách app kèm thư mục, nguồn, mức chắc chắn và chỗ chưa khớp (dạng `--json`) | Test gán với danh mục giả và cây giả: đúng nguồn, đúng mức chắc chắn, không gán thư mục nhà phát hành cho một app, bỏ `InstallLocation` là gốc ổ, gộp các mục Uninstall của cùng một bộ sản phẩm. Chạy thử theo kịch bản §9 |
| **M3** Lệnh `apps` và báo cáo HTML | `Workflows/Apps/AppUsage`, kiểm tra ổ trước khi quét (§5.9), `AppText`, `AppHtmlReport`, `apps-report.html` (có phần "Chỗ chưa khớp"), `AppsCommand`, trợ giúp, ví dụ | `dono-cli apps` in bảng và ghi `ung-dung_<giờ>.html` | Test tùy chọn CLI, test báo cáo HTML. Tổng các nhóm khớp dung lượng đã dùng |
| **M4** Rule tối giản (tầng rule) | Một phần GĐ0: model rule v2 (RULES §3–5) chỉ gồm `appId`, `appName`, `detect`, `targets`, `kind`, `risk`, `protect`; bộ nạp rule nhúng trong exe (chưa đồng bộ, chưa ký); resolver biến môi trường và Known Folder; PathGuard tĩnh cho target. Rule thành nguồn lời nhận ở bước 4 (§5.5) với K1–K6 đủ. `DonO.RuleLint`: cảnh báo hai app cùng nhận một target, `detect` chỉ dựa vào thư mục dữ liệu. Viết lại rule cho app phổ biến theo quy trình §12.4, tham khảo winapp2 và BleachBit, bắt đầu với các app mục tiêu ở §12.5; lập bảng độ phủ winapp2 đầy đủ (§12.5) | Thư mục tên lạ (`.gradle`, `npm-cache`, `.nuget`) gộp đúng app; mỗi app tách được phần cache theo `kind` | Mỗi dòng của bảng §5.6 là một test. Lint chạy trong CI |
| **M5** Màn hình GUI | `AppsPage`, `AppsView`, mục trong `Shell`, nút Mở thư mục và Mở trang Ứng dụng | Dùng được trong `DonO.exe` | Test trang (PagesTests). Chạy thử theo kịch bản §9 |
| **M6** Gợi ý | `AppSuggestions` (§4.4): app lâu không dùng, dữ liệu sót lại, dữ liệu ở C: của app cài ở ổ khác, file ngủ đông, Windows.old, WinSxS, và phần cache theo rule. Câu chữ trả lời: Đây là gì? Bỏ thì sao? Lấy lại được không? | Báo cáo có phần "Nên xem" | Test từng loại gợi ý. Không gợi ý nào dựa trên thư mục "Theo tên", "Dùng chung" hay "rule có thể đã cũ" |

```mermaid
flowchart LR
    m0["M0<br/>Chốt thiết kế"]
    m1["M1<br/>Scanner"]
    m2["M2<br/>Tầng tự động"]
    m3["M3<br/>Lệnh apps, báo cáo HTML"]
    m4["M4<br/>Rule tối giản"]
    m5["M5<br/>Màn hình GUI"]
    m6["M6<br/>Gợi ý"]

    m0 --> m1 --> m2 --> m3
    m3 --> m4 --> m6
    m3 --> m5 --> m6
```

Thứ tự này cho kết quả dùng được ngay từ M1. M1–M3 không cần rule. M4 làm sớm một phần GĐ0 (bộ nạp rule) nhưng chưa có đồng bộ, chữ ký hay dọn dẹp; các phần đó vẫn theo lộ trình GĐ0–3. Hướng dẫn chuyển sang ổ khác (`relocate`) và các trường rule còn lại lên kế hoạch riêng.

## 9. Kiểm thử

**Test tự động**

- `DonO.Core.Tests/Scanning`: cây thư mục giả (kiểu `TempTree` của DupScan.Tests): cộng dồn đúng, junction không bị đi theo, hardlink chỉ tính một lần, thư mục bị từ chối quyền vào danh sách không đọc được, Hủy giữa chừng, ổ ngừng phản hồi (thay `ListDirectory` bằng hàm giả, như `IndexBuilder`).
- `DonO.Core.Tests/Apps`: đọc Uninstall từ dữ liệu giả (không đọc Registry thật trong test), lọc bản vá, gộp mục cùng sản phẩm, tìm lại thư mục khi chữ ổ đã đổi, bỏ thư mục cài đặt là thư mục chung; gán thư mục theo từng bước và mức chắc chắn. `AppAttribution.Resolve`: mỗi dòng của bảng "Các trường hợp cụ thể" ở §5.6 là một test, kể cả kiểm tra mỗi byte chỉ được tính ở một chỗ.
- `DonO.Workflows.Tests`: báo cáo HTML, câu chữ, chính sách ổ nguy hiểm.
- `DonO.Cli.Tests`: tùy chọn và trợ giúp của `apps`.
- `DonO.App.Tests`: màn hình mới trong điều hướng, đọc lựa chọn ổ.

**Kịch bản chạy thử**

Cấu hình: Windows 10 hoặc 11 (máy thử hoặc máy ảo), tài khoản không có quyền quản trị. Trên máy có ít nhất:
- một app cài bằng bộ cài;
- một app Store;
- một app chép vào là chạy, đã mở từ Explorer;
- một app đã gỡ nhưng còn thư mục dữ liệu;
- một app cài vào ổ khác ổ hệ thống.

Các bước và kết quả mong đợi:

| Bước | Mong đợi |
|---|---|
| `dono-cli apps C` | Dung lượng `Program Files` và `%LOCALAPPDATA%` lệch ≤ 2% so với "Size on disk" của Explorer. Tổng các nhóm khớp dung lượng đã dùng trong Cài đặt › Lưu trữ; phần chênh nằm ở nhóm "Không đọc được" |
| Xem danh sách app | App có bộ cài và app Store ở mức "Chắc chắn". App chép vào là chạy được nhận qua UserAssist. Thư mục của app đã gỡ chỉ được gọi là "có thể là dữ liệu sót lại". Không thư mục cấp nhà phát hành nào bị gán cả khối cho một app |
| Xem tay 20 app lớn nhất | Gán đúng app; không gán nhầm thư mục chung |
| App cài ở ổ khác | Thư mục dữ liệu của nó trên ổ hệ thống vẫn được gán đúng app |
| Đo thời gian quét cả ổ hệ thống | Dưới 1 phút với SSD NVMe khoảng một triệu file |
| So file lịch sử ổ đĩa trước và sau khi chạy | Không đổi (so SHA-256): kiểm tra ổ trước khi quét không lưu lịch sử, như `dupes` |

## 10. Rủi ro

| Rủi ro | Cách giảm |
|---|---|
| Gán nhầm thư mục cho app, người dùng xoá nhầm | Ghi nguồn và mức chắc chắn. Không gợi ý "dữ liệu sót lại" khi còn nguồn nào nói app còn cài (K5). Không có nút xoá |
| Rule và tầng tự động nói khác nhau | Sáu quy tắc K1–K6 (§5.6): chọn cách hiểu ít gợi ý dọn hơn, rủi ro chỉ đi lên, hiện chỗ chưa khớp trong báo cáo |
| Bộ cài khai sai thư mục cài đặt (ví dụ cả ổ `E:\`) | Bỏ thư mục cài đặt là thư mục chung (§5.5) |
| Quét làm ổ yếu tệ hơn | Chỉ đọc metadata, một ổ một lúc, ổ nguy hiểm một luồng, dừng ngay khi lỗi thiết bị |
| Đếm hai lần (hardlink, `WinSxS`, pnpm) | Khử theo `FileId`; ghi "ước tính" ở thư mục có hardlink |
| Tổng không khớp dung lượng đã dùng | Nhóm "Không đọc được" là phần chênh, kèm danh sách thư mục bị từ chối và lý do |
| "Lần dùng gần nhất" không chính xác | Ưu tiên lần chạy cuối trong UserAssist. Không có thì dùng lần ghi mới nhất trong thư mục dữ liệu (app tự cập nhật, ghi log cũng làm đổi), ghi rõ là gần đúng |
| Tốn bộ nhớ với ổ rất lớn | Không giữ danh sách file; chỉ giữ năm file lớn nhất cho thư mục có thể hiện ra |

## 11. Quyết định và câu hỏi

Khi làm M0, các quyết định đã chốt chuyển thành dòng D-xx ở REQUIREMENTS §3.

| Mã | Câu hỏi | Trạng thái |
|---|---|---|
| Q-11 | Ổ đang được `disks` đánh giá nguy hiểm có được quét danh mục không? | **Đã chốt 2026-12-14:** có, một luồng, dừng khi lỗi thiết bị, kèm lời nhắc sao lưu; `--skip-failing-disks` để từ chối (§5.9) |
| Q-12 | Quét cả ổ hay chỉ các vùng ứng dụng? | **Đã chốt 2026-12-14:** cả ổ, để tổng khớp dung lượng đã dùng (G2) |
| Q-13 | Tên lệnh và chỗ của màn hình | **Đã chốt 2026-12-14:** `dono-cli apps`; màn hình "Ứng dụng chiếm ổ" trong nhóm Ổ đĩa và dữ liệu; `discover` gộp vào lệnh này |
| Q-14 | Nhận diện app: tự động tới đâu, và tri thức riêng từng app để ở đâu? | **Đã chốt 2026-12-14:** hai tầng cùng chạy, tự động và rule; khi không khớp thì theo K1–K6 (§5.6); rule tối giản làm ở M4; không lập bảng tên riêng |
| Q-15 | Tận dụng gì từ các công cụ dọn dẹp khác (CCleaner, BleachBit, BCU, Revo, Disk Cleanup của Windows)? | **Đã chốt 2026-12-14:** chỉ tham khảo. Học cách họ xây bộ rule, dùng rule của họ làm tài liệu để tự kiểm chứng và viết lại rule cho app phổ biến; không chép, không nạp khi chạy (§12.2–12.4) |

**Q-14: hai tầng, không phải chọn một**

Windows không ghi thư mục dữ liệu của app thường (§5.3), nên không có cách tự động nào biết chắc mọi thư mục. Các công cụ gỡ app khác (tìm "dữ liệu sót lại") cũng chỉ đoán theo tên, hoặc dựa vào danh sách do cộng đồng viết. Vì vậy cần hai tầng chạy cùng lúc:

| Tầng | Là gì | Áp dụng cho | Cho biết |
|---|---|---|---|
| **Tự động** (bước 1–3, 5, 6 của §5.5) | Registry, gói Store, App Paths, Start Menu, UserAssist, tiến trình đang chạy, khớp tên, gộp cùng tên | **Mọi app**, kể cả app chưa ai biết như DonO | App ở đâu, chiếm bao nhiêu. Thư mục dữ liệu chỉ ở mức "theo tên" |
| **Rule** (bước 4) | Người hiểu app viết sẵn: thư mục nào, là gì (`kind`), xoá có sao không | Chỉ các app đã có rule | Gán chắc chắn cả thư mục tên lạ (`.gradle`, `npm-cache`); phần nào là cache dọn được, phần nào là dữ liệu quý |

Rule **không thay** tầng tự động, chỉ làm sâu thêm cho app phổ biến. App không có rule vẫn hiện đủ qua tầng tự động và "Chưa nhận ra". Kể cả khi gán đúng một thư mục cho app, chỉ rule mới nói được trong đó cái gì xoá được an toàn.

Cách đưa tri thức riêng từng app vào:

| Cách | Làm gì | Được | Mất |
|---|---|---|---|
| B. Bảng tên nhúng trong exe | Một file nhỏ: tên thư mục → app | Gộp đúng ngay các app phổ biến | Nơi thứ hai giữ cùng loại tri thức với rule pack (RULES §3 đã có `detect` và `targets`). Không biết phần nào xoá được. Sau phải chuyển sang rule rồi bỏ bảng |
| C. Rule pack tối giản | Làm sớm một phần GĐ0: bộ nạp rule nhúng sẵn, đọc `appId`, `appName`, `detect`, `targets`, `kind`; resolver biến môi trường và Known Folder | Không phải làm lại; biết luôn phần nào là cache; chính là M4 | Thêm việc: model, bộ nạp, kiểm tra rule cơ bản |

Đã chốt: **M2 làm đủ tầng tự động** (kể cả App Paths, Start Menu, UserAssist, gộp cùng tên), rồi làm **C ở M4**, ngay sau M3, bắt đầu với các app mục tiêu (§12.5). Bỏ cách B. Khi hai tầng nói khác nhau thì xử lý theo §5.6.

## 12. Công cụ khác làm việc này thế nào, và tận dụng được gì

Tìm hiểu ngày 2026-12-14 (Q-15). Nguồn ở cuối mục.

### 12.1 Các công cụ đang làm thế nào

| Công cụ | Biết thư mục nào của app nào bằng cách | Ghi chú |
|---|---|---|
| **CCleaner** | Danh sách viết tay: định nghĩa có sẵn của hãng (đóng), cộng với **winapp2.ini** do cộng đồng viết | Mỗi mục winapp2 gồm: điều kiện nhận app (`Detect` khoá Registry, `DetectFile` đường dẫn), thư mục và mẫu file cần xoá (`FileKey`, cờ `RECURSE`, `REMOVESELF`), loại trừ (`ExcludeKey`), lời cảnh báo (`Warning`). Mục đích là **xoá**: chỉ liệt kê phần dọn được, không liệt kê toàn bộ thư mục của app. Hãng không hỗ trợ chính thức các mục cộng đồng. Bản winapp2 của BleachBit ghi là chưa tương thích CCleaner 7 |
| **BleachBit** (mã nguồn mở) | Danh sách viết tay theo định dạng riêng **CleanerML**; đọc thêm được winapp2.ini (tài liệu ghi hơn 2.400 mục) | Hãng làm CCleaner từng đề nghị BleachBit bỏ tính năng nhập winapp2 |
| **Revo Uninstaller** (đóng) | (1) Sau khi chạy bộ gỡ của app, **dò theo tên** trong Registry và ổ đĩa, ba mức: An toàn, Vừa, Kỹ. (2) **Ghi lại lúc cài**: theo dõi mọi file, thư mục, khoá Registry mà bộ cài tạo ra. (3) Kho log do hãng tự ghi sẵn cho nhiều app | Cách (2) là cách duy nhất biết **chính xác** thư mục của app, nhưng phải theo dõi ngay từ lúc cài. App đã cài từ trước thì không có |
| **Bulk Crap Uninstaller** (BCU, mã nguồn mở, viết bằng C#) | Dò dữ liệu sót lại **theo tên**, mỗi mục có **điểm tin cậy**. Từ bản 4.15 có kiểm tra thư mục có thể thuộc một app khác tên gần giống | Giống hệt tầng tự động của DonO (§5.5) và K4, K5 (§5.6) |
| **Disk Cleanup / Storage Sense của Windows** | App tự **đăng ký bộ dọn** trong `HKLM\…\Explorer\VolumeCaches`. Có hai loại: bộ dọn theo dữ liệu (khai thư mục và mẫu file ngay trong Registry), và bộ dọn bằng mã (COM) | Mỗi bộ dọn là một khoá con. Windows có sẵn bộ dọn theo dữ liệu (DataDrivenCleaner), nên một bộ dọn chỉ cần khai thư mục và mẫu file mà không cần viết mã. Bài học: Windows 10 bản 1809 thêm mục dọn cả thư mục Downloads vào Disk Cleanup; người dùng tick hết các mục và mất file, nên Microsoft bỏ mục này khỏi Disk Cleanup ở bản 2004 |
| **WinDirStat, WizTree, TreeSize** | Không gán cho app, chỉ đo kích thước thư mục | WizTree nhanh vì đọc thẳng MFT (cần quản trị), như DESIGN §A3 dự định cho GĐ4 |

Kết luận: **không công cụ nào tự biết chính xác** thư mục của app. Tất cả đều dùng đúng hai tầng như DonO (Q-14): danh sách viết tay cho phần "xoá được", và đoán theo tên cho phần "sót lại". Ngoại lệ là Revo ghi lại lúc cài, nhưng chỉ có tác dụng với app cài sau khi đã bật theo dõi.

### 12.2 Quyết định (Q-15, 2026-12-14)

**Chỉ tham khảo.** DonO không nạp, không đóng gói, không gọi công cụ hay bộ rule của bên khác khi chạy. Hai thứ được tham khảo:

1. **Cách họ xây dựng và giữ bộ rule** qua nhiều năm (§12.3), để áp vào RULES.md và `DonO.RuleLint`.
2. **Nội dung rule của họ cho các app phổ biến**, làm tài liệu để **viết lại** rule của DonO (§12.4). Rule đã được hàng triệu máy dùng nhiều năm là bằng chứng tốt rằng xoá thư mục đó không làm hỏng app, nên đáng tin hơn một rule viết từ đầu.

Giới hạn về giấy phép: mã của DonO là **GPL-3.0-or-later**, mọi thứ trong `rules/` là **CC0** (REQUIREMENTS D-10, D-11). winapp2.ini dùng **CC BY-SA 4.0**, CleanerML dùng **GPL-3.0-or-later**; cả hai đều buộc bản phái sinh giữ giấy phép cũ, nên không thể thành CC0. Vì vậy:

- **Được:** đọc mục của họ để biết app để cache ở đâu, thư mục nào tạo lại được, cần loại trừ gì; rồi tự kiểm chứng và tự viết rule theo schema của DonO. Vị trí thư mục và việc "đây là cache" là sự thật kỹ thuật, ai kiểm chứng cũng ra như nhau.
- **Không được:** chép nguyên mục, chuyển đổi tự động cả file (viết script đổi winapp2 sang rule DonO), chép câu chữ cảnh báo hay chú thích của họ.
- Nếu sau này muốn chuyển thẳng cả bộ thì có hai cách, đều phải quyết định riêng: một pack riêng dùng CC BY-SA 4.0 (phải sửa D-11), hoặc xin phép người giữ bản quyền winapp2. Đây không phải ý kiến pháp lý; cần thì hỏi người có chuyên môn.

Các nguồn khác:

| Nguồn | Dùng thế nào |
|---|---|
| Bộ dọn VolumeCaches của Windows | Là dữ liệu của chính Windows, không phải rule của bên thứ ba. Đọc ở M2 thành lời nhận nguồn "Windows ghi" (nhóm Windows, có tên bộ dọn). Bộ dọn bằng mã thì không gọi, chỉ hướng dẫn mở Cài đặt › Lưu trữ › Tệp tạm thời. Bỏ "DownloadsFolder": Downloads là dữ liệu cá nhân |
| BCU (Apache-2.0) | Tham khảo cách chấm điểm tin cậy và cách tránh nhầm app tên gần giống, cho `AppAttribution` ở M2. Không chép mã |
| Định nghĩa có sẵn của CCleaner, kho log của Revo | Đóng, không dùng |
| Gọi CCleaner hay BleachBit chạy thay DonO | Không. Hai công cụ đó xoá thật, DonO không xem trước được theo cách của mình |
| Ghi lại lúc cài như Revo | Ngoài phạm vi |

### 12.3 Học gì từ cách họ xây bộ rule

| Họ làm | Ở đâu | DonO áp dụng |
|---|---|---|
| Mỗi mục bắt buộc có điều kiện nhận app (`Detect`, `DetectFile`) và một nhóm (`LangSecRef`, `Section`) | winapp2 `CONTRIBUTING.md` | Đã có `detect` và pack theo ngành. Thêm: `detect` phải dựa vào dấu hiệu bản cài (§5.6, K5) |
| Chỉ nhắm vào **dữ liệu tạm, tạo lại được**; không nhắm vào cài đặt | winapp2 `CONTRIBUTING.md` | Khớp với `kind` và sàn rủi ro (RULES §5). Mục quyền riêng tư (lịch sử, cookie, danh sách file gần đây) không giải phóng được bao nhiêu mà làm mất trạng thái của app: không viết rule cho các mục này |
| Mục nguy hiểm có `Warning`; mục rất mạnh tay tách sang file riêng (Winapp3) cho người dùng rành | winapp2 README | Đã có Safe/Warning/Critical, màn hình Nâng cao, kênh beta (DESIGN §B4.7) |
| Loại trừ trong từng mục (`ExcludeKey`) | winapp2 | Đã có `filters` và `protect` (RULES §6, DESIGN §B4.6) |
| Công cụ kiểm tra tĩnh cú pháp và quy ước (`winapp2ool` › WinappDebug); CI dựng lại file và so từng byte với bản đã commit | winapp2 README | `DonO.RuleLint` chạy trong CI. Thêm: lint báo hai app cùng nhận một target, `detect` chỉ dựa vào thư mục dữ liệu |
| Lọc bỏ mục của app không có trên máy (Trim) | winapp2ool | Đã có: app không qua `detect` thì ẩn (FR-05) |
| Mỗi cleaner có tùy chọn riêng, lời cảnh báo, kiểm tra app đang chạy, nhãn đa ngôn ngữ | BleachBit CleanerML | Đã có `processes`, `explain`/`impact` vi/en, Process Guard (DESIGN §B7) |
| Điểm tin cậy cho dữ liệu sót lại, kiểm tra app tên gần giống | BCU | Mức chắc chắn và K4 (§5.5, §5.6) |
| Hạn chế đã biết: đường dẫn giả định Windows tiếng Anh, không hỗ trợ app chép vào là chạy, một số mục lâu không cập nhật | Tài liệu winapp2 của BleachBit, README winapp2 | Dùng Known Folder và resolver (RULES §4); ghi `testedVersions`, `lastVerified` cho từng app |

### 12.4 Quy trình viết lại rule cho app phổ biến

Mỗi rule đi qua cùng một đường: tham khảo, kiểm chứng trên một bản cài thật của app, tự viết theo schema của DonO, rồi lint và review. Rule không kiểm chứng được thì không vào bộ rule; app đó vẫn hiện qua tầng tự động.

```mermaid
flowchart TD
    chon["Chọn app<br/>danh sách app mục tiêu (REQUIREMENTS §1, §12.5)"]
    thamkhao["Đọc tham khảo<br/>mục winapp2, cleaner BleachBit,<br/>tài liệu chính thức của app"]
    loc["Bỏ phần ngoài mục tiêu<br/>lịch sử, cookie, cài đặt, dữ liệu người dùng"]
    kiemchung["Kiểm chứng trên bản cài thật<br/>máy thử hoặc VM: thư mục có thật,<br/>đúng phiên bản, xoá xong app vẫn chạy"]
    dat{"Kiểm chứng được?"}
    khong["Chưa viết rule<br/>app vẫn hiện qua tầng tự động"]
    viet["Tự viết rule theo schema DonO<br/>kind, risk, explain và impact tiếng Việt,<br/>filters, protect, detect theo bản cài"]
    meta["Ghi meta<br/>references, testedVersions, lastVerified"]
    lint["DonO.RuleLint và fixture"]
    review["Review rồi đưa vào pack"]

    chon --> thamkhao --> loc --> kiemchung --> dat
    dat -- "Không" --> khong
    dat -- "Có" --> viet --> meta --> lint --> review
```

Quy tắc khi viết:

- `kind` và `risk` do DonO tự xếp. winapp2 không có mức rủi ro, chỉ có `Warning` tùy chọn.
- Mục được nhiều năm dùng không lỗi là lý do để xếp Safe khi `kind` cho phép, không phải lý do để bỏ bước kiểm chứng.
- `meta.references` ưu tiên tài liệu chính thức của app; ghi thêm là đã tham khảo winapp2 hay BleachBit (chỉ ghi nguồn, không chép nội dung).

### 12.5 Độ phủ của winapp2 và BleachBit với các app mục tiêu

Khảo sát ngày 2026-12-14. Một phần chưa kiểm được: file winapp2.ini dài khoảng 1,8 MB, đầu file ghi 4.068 mục (bản 261121), mà mỗi lần đọc qua web chỉ được khoảng 40 nghìn ký tự.

| Nhóm app | BleachBit có cleaner (theo tên file) | winapp2 |
|---|---|---|
| Lập trình | VS Code, Android Studio, Docker, Python | Chưa kiểm |
| Thiết kế 3D, đồ hoạ, video | Không (chỉ Acrobat Reader) | Có mục Adobe Creative Cloud (chỉ log của Media Encoder), các app Adobe khác; còn lại chưa kiểm |
| Nhắn tin | Discord | Chưa kiểm |
| Văn phòng | Microsoft Office | Chưa kiểm |
| Trình duyệt | Chrome, Edge, Firefox | Có Chrome, Edge, Brave, Vivaldi; Firefox chưa kiểm |
| Không có ở BleachBit | Visual Studio, JetBrains, npm, NuGet, Gradle, 3ds Max, V-Ray, Corona, D5, SketchUp, AutoCAD, Revit, Lumion, Photoshop, Premiere, CapCut, DaVinci, Zalo, Telegram, WeChat, WhatsApp, KakaoTalk, Viber, Teams, OneDrive, MISA, HTKK, Cốc Cốc, Steam, BlueStacks, LDPlayer, NoxPlayer | Chưa kiểm |

Nhận xét: BleachBit thiên về app mã nguồn mở và Linux, gần như không có app 3D hay app phổ biến ở Việt Nam. winapp2 lớn hơn nhiều nhưng cần đọc hết file mới biết độ phủ. Ở M4: tải winapp2.ini (khoảng 1,8 MB) để lập bảng độ phủ đầy đủ. App nào không có ở cả hai nguồn (nhiều khả năng là Zalo, MISA, HTKK, Cốc Cốc, các app 3D) thì DonO tự khảo sát và viết từ đầu.

### 12.6 Nguồn

- winapp2: https://github.com/MoscaDotTo/Winapp2 (giấy phép: `License.md`; định dạng mục: `CONTRIBUTING.md`); bản cho BleachBit: https://github.com/bleachbit/winapp2.ini
- BleachBit, CleanerML và winapp2: https://docs.bleachbit.org/cml/cleanerml.html, https://docs.bleachbit.org/doc/winapp2ini.html, https://www.bleachbit.org/node/899
- BCU: https://github.com/BCUninstaller/Bulk-Crap-Uninstaller (giấy phép: `Licence.txt`)
- Revo: https://www.ghacks.net/2012/07/10/monitor-software-installations-for-thorough-uninstalling/, https://windowsreport.com/revo-uninstaller-pro-review/
- Bộ dọn của Windows: https://learn.microsoft.com/windows/win32/lwef/disk-cleanup (đăng ký trong `VolumeCaches`, DataDrivenCleaner); mục Downloads trong Disk Cleanup: https://www.windowslatest.com/2018/10/08/disk-cleanup-can-now-wipe-your-downloads-folder-in-windows-10-version-1809/, https://www.ghacks.net/2019/11/09/microsoft-will-remove-option-to-clear-downloads-folder-using-disk-cleanup
- Khoá Uninstall và `InstallLocation`: https://learn.microsoft.com/windows/win32/msi/uninstall-registry-key, https://learn.microsoft.com/windows/win32/msi/arpinstalllocation

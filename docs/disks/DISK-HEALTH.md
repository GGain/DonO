# Dọn Ổ — Thông tin và tình trạng ổ đĩa (DISK-HEALTH.md)

> Thiết kế phần đọc thông tin ổ, đọc lỗi ổ trong nhật ký Windows và cảnh báo bất thường: lệnh `dono-cli disks`, mã trong `src/DonO.Core/Disks` và `src/DonO.Native/PhysicalDiskReader.cs`.
> Nghĩa của từng chỉ số SMART theo hãng: [SMART-ATTRIBUTES.md](SMART-ATTRIBUTES.md). Số đo trên ổ thật và kịch bản chạy thử: §9.2, §9.3.
> Yêu cầu: [REQUIREMENTS FR-26](../REQUIREMENTS.md). Kiến trúc: [DESIGN §A2, §A5.3](../DESIGN.md).

---

## 1. Vấn đề

Trước khi dọn hay chuyển dữ liệu giữa các ổ, người dùng cần biết ổ nào còn tin được. Một lỗi hay gặp là ổ thỉnh thoảng mất điện vài giây (dây nguồn, bộ chia, đầu cắm lỏng):

- Ổ biến mất khỏi Windows rồi xuất hiện lại. Lúc đó dữ liệu đang ghi dở bị mất (Windows ghi "Delayed Write Failed").
- Bộ đếm bật/tắt của ổ tăng nhanh hơn số lần máy khởi động, trong khi các ổ khác của cùng máy tăng đúng theo máy.
- Không có thông báo nào hiện ra cho người dùng. Phải mở Event Viewer và một công cụ đọc SMART, rồi tự đối chiếu thời gian, mới thấy.

Các công cụ hiện có chỉ đọc SMART và so với ngưỡng của hãng. Không công cụ nào đối chiếu bộ đếm bật/tắt với nhật ký khởi động, nên không phát hiện được một ổ "tự tắt bật" khi các thuộc tính SMART vẫn "Tốt".

## 2. Mục tiêu và nguyên tắc

- **Chỉ đọc.** Chỉ gửi truy vấn thiết bị (IOCTL) và đọc nhật ký Windows. Không đọc sector, không đọc file nào trên ổ, không ghi gì lên ổ được kiểm tra. Thứ duy nhất được ghi là file lịch sử của DonO trong `%LOCALAPPDATA%\DonO` (DESIGN I-12).
- **Không cần quyền admin** cho phần lớn thông tin. Quyền admin chỉ thêm SMART của ổ nằm sau card SAS/RAID (§3.2).
- **Nhẹ cho ổ yếu.** Không có thao tác nào bắt ổ quay hay đọc dữ liệu. Phần lớn thời gian chạy là đọc nhật ký Windows (§3.3).
- **Giải thích được.** Mỗi cảnh báo nói *cái gì*, *bao nhiêu lần*, *lúc nào*, và *nên làm gì*, bằng lời của người không rành kỹ thuật.
- **Không báo động thừa.** Ổ cắm rút (USB, thẻ nhớ, ổ ảo) được phép xuất hiện và biến mất. Lần khởi động lại không tính là mất điện. Thông tin "nguồn số liệu" chỉ ở mức Info, không làm ổ đổi màu.
- **Không quyết định thay người dùng.** Lệnh chỉ báo cáo. Việc sao lưu, thay cáp hay chạy chkdsk là của người dùng.

## 3. Nguồn dữ liệu

### 3.1 Thiết bị (DonO.Native)

`PhysicalDiskReader.ReadAll` thử `\\.\PhysicalDrive0` đến `63`, mở với quyền truy cập 0 (không đọc, không ghi).

| Truy vấn | Cho biết | Không cần admin | Ghi chú |
|---|---|---|---|
| `IOCTL_STORAGE_QUERY_PROPERTY` (device descriptor) | Model, serial, firmware, loại bus, ổ tháo rời | ✓ | Bỏ vendor "ATA" khỏi tên model. |
| `IOCTL_STORAGE_QUERY_PROPERTY` (seek penalty) | HDD hay SSD | ✓ | |
| `IOCTL_DISK_GET_DRIVE_GEOMETRY_EX` | Dung lượng | ✓ | |
| `IOCTL_STORAGE_PREDICT_FAILURE` | Cờ dự báo hỏng và bảng SMART 512 byte | ✓ | Chỉ có dữ liệu với ổ SATA qua driver AHCI. Ổ sau card SAS trả về bảng toàn số 0. |
| Protocol-specific property, ATA log 04h trang 1 | Số lần bật/tắt và giờ chạy (Device Statistics) | ✓ | Dùng để điền khi SMART thiếu hai số này. |
| Protocol-specific property, NVMe log 02h | Nhiệt độ, % hao mòn, lỗi toàn vẹn dữ liệu, số lần tắt đột ngột… | ✓ | |
| SAT ATA PASS-THROUGH(16) qua `IOCTL_SCSI_PASS_THROUGH` | SMART và ngưỡng của ổ sau card SAS | Cần admin | Đã kiểm với HBA Avago/LSI SAS3 (§9.2). |

Cách giải mã SMART (`SmartTable`):
- Mỗi thuộc tính dài 12 byte, bắt đầu ở offset 2. Byte 0 là ID, byte 3 là giá trị hiện tại, byte 4 là giá trị tệ nhất, byte 5–10 là giá trị thô (little-endian).
- Chỉ dùng 32 bit thấp của giá trị thô, vì nhiều hãng để thêm số liệu vào phần cao (Seagate để số mili giây vào phần cao của "giờ chạy"). Nhiệt độ lấy byte thấp, vì phần cao chứa nhiệt độ thấp nhất và cao nhất.
- Thuộc tính "đang hỏng" là khi ngưỡng của hãng nằm trong khoảng 1 đến 0xFD và giá trị hiện tại ≤ ngưỡng.
- Mỗi bộ đếm đọc từ thuộc tính mà **dòng ổ đó** dùng, theo bộ dữ liệu ở §3.4. Bảng dưới là nghĩa chung, áp cho ổ chưa có trong bộ dữ liệu.

| ID (nghĩa chung) | Ý nghĩa | Trường trong `DiskCounters` |
|---|---|---|
| 0C | Số lần bật/tắt | `PowerCycles` |
| 09 | Giờ chạy (vài dòng ổ đếm phút: bộ dữ liệu ghi `minutes`, DonO đổi ra giờ) | `PowerOnHours` |
| 05 | Sector hỏng đã thay thế (SSD: khối nhớ) | `Reallocated` |
| C5 | Sector chờ thay thế | `Pending` |
| C6 | Sector không đọc được (quét offline) | `OfflineUncorrectable` |
| BB | Lỗi không sửa được đã báo | `ReportedUncorrectable` |
| C7 | Lỗi truyền dữ liệu (CRC); một số SSD dùng DA | `CrcErrors` |
| C0 (ổ cứng cơ); AE rồi C0 (SSD); dòng ổ có thể đổi, ví dụ Samsung AE rồi EB | Mất điện không báo trước | `PowerOffRetracts` |
| C2, hoặc BE | Nhiệt độ | `TemperatureC` |

Với NVMe, `UnsafeShutdowns` được đưa vào `PowerOffRetracts`, vì cùng ý nghĩa "mất điện không báo trước". Chuẩn NVMe cho phép `Power On Hours` không tính lúc ổ ở chế độ tiết kiệm điện, nên số giờ của NVMe có thể thấp hơn nhiều so với thời gian máy chạy; có hãng vẫn đếm (Kingston ghi như vậy cho KC1000).

**Kiểm tra chéo bộ đếm mất điện** (`SmartProfile.PowerLoss`). Dù bộ dữ liệu nói gì, một giá trị không thể là số lần mất điện thì không được dùng:
- ổ cứng cơ có C0 bằng đúng C1 (số lần nạp/thu đầu đọc) và lớn hơn 0: ổ dùng C0 để đếm lần thu đầu đọc (`SameAsLoadCycles`);
- số lần mất điện lớn hơn số lần bật/tắt (`MoreThanPowerCycles`).

Khi đó `PowerOffRetracts` để trống, và báo cáo ghi lý do ngay ở dòng của chỉ số. Ổ như vậy (`DiskReading.CountsPowerLoss` = false) cũng bị bỏ các giá trị `PowerOffRetracts` cũ trong lịch sử, vì bản DonO trước từng lưu C0 cho mọi ổ.

### 3.2 Không có quyền admin thì đọc được gì

- **Ổ SATA cắm mainboard** (driver AHCI): đủ SMART và Device Statistics.
- **NVMe**: đủ health log.
- **Ổ sau card SAS/RAID**: chỉ có model, serial và dung lượng. Mở ổ với quyền đọc/ghi để gửi lệnh pass-through thì bị từ chối (lỗi 5). Tên model qua card SAS bị cắt còn 16 ký tự (trường product của SCSI INQUIRY), nên mẫu nhận dòng ổ ở §3.4 phải khớp được cả tên đã cắt.

Với ổ sau card SAS, DonO dùng lịch sử của CrystalDiskInfo nếu có (§7.2) và ghi rõ nguồn: dấu `*` trong bảng, kèm một dòng Info.

Chạy với quyền admin thì SAT pass-through đọc được SMART của ổ sau card SAS; ổ SATA cắm mainboard cũng đọc qua đường này. Kết quả đối chiếu với CrystalDiskInfo ở §9.

### 3.3 Nhật ký Windows (đọc được không cần admin)

`DiskEventLog.Read(since)` chỉ dùng mã sự kiện và các trường có cấu trúc, không dùng nội dung thông báo, nên chạy được với Windows mọi ngôn ngữ.

**System log**, đọc từ đầu khoảng xét:

| Nguồn | Mã | Loại | Trường dùng |
|---|---|---|---|
| `disk` | 7 | `BadBlock` | `\Device\HarddiskN\DRm` → số ổ N |
| `disk` | 11 | `ControllerError` | như trên |
| `disk` | 15 | `NotReady` (ổ không phản hồi) | như trên |
| `disk` | 51 | `PagingError` | như trên |
| `disk` | 153 | `Retried` (phải đọc/ghi lại) | như trên |
| `disk` | 154 | `HardwareFailure` | như trên |
| `disk` | 157 | `SurpriseRemoval` (ổ bị rút đột ngột) | trường 1 là số ổ |
| `Ntfs` | 50, 141 | `DelayedWriteFailed` (mất dữ liệu đang ghi) | đường dẫn: chữ ổ hoặc `\Device\HarddiskVolumeN` |
| `Ntfs` | 55, 130, 131, 137 | `FileSystemDamaged` | chữ ổ |
| `Microsoft-Windows-Ntfs` | 55, 140 | `FileSystemDamaged` | 140 có serial của ổ ở trường 13 |
| `Microsoft-Windows-Ntfs` | 98 | gắn volume | `\Device\HarddiskVolumeN` ↔ chữ ổ |
| miniport (`LSI_SAS3i`, `storahci`…) | 129 | `ControllerReset` | `\Device\RaidPortN`. W32Time cũng dùng mã 129, nên lọc theo `\Device\RaidPort` hoặc `\Device\Scsi`. |
| `Kernel-General` | 12 / 13 | khởi động (`Boot` hoặc `Restart`) / tắt máy | |
| `Kernel-Power` | 109 | bắt đầu tắt: trường đầu `ShutdownActionType` | Chỉ dùng để phân loại lần khởi động sau đó (§5.3). 5 = khởi động lại (Reboot), 4 và 6 = tắt hẳn. Là số, nên đúng với mọi ngôn ngữ Windows. |
| `Kernel-Power` | 42 / 41 | ngủ / tắt đột ngột | Không dùng Kernel-Power 107: thời gian của nó là lúc đi ngủ. |
| `Power-Troubleshooter` | 1 | thức dậy | ghi đúng lúc thức dậy |

**Microsoft-Windows-Partition/Diagnostic**, mã 1006, đọc từ 60 ngày trước đầu khoảng xét:
- Mỗi lần một ổ "đến" (lúc khởi động, lúc cắm vào, lúc xuất hiện lại), Windows ghi số ổ, serial, model, bus và số phân vùng.
- **Ổ mất kết nối hiện ra là một lần "đến" với 0 phân vùng**, ngay sau đó là một lần "đến" có phân vùng. Lần khởi động ghi mỗi ổ một lần, có phân vùng. Thức dậy từ chế độ ngủ thì không ghi gì.
- Đọc lùi 60 ngày để biết số ổ nào là của ổ nào vào thời điểm có lỗi (§6).
- Log này giữ lâu (thường hơn một năm) và nhỏ (khoảng chục MB).

System log quay vòng, nên phần cũ bị mất; với kích thước mặc định, log thường chỉ giữ vài tuần. Thời điểm sự kiện cũ nhất được ghi vào `SystemLogStart` để không đánh giá những gì xảy ra trước đó.

### 3.4 Bộ dữ liệu chỉ số SMART theo hãng

Ngoài vài chỉ số các hãng thống nhất, mỗi hãng tự đặt nghĩa và cách ghi giá trị thô. Cùng ID C0 là "tắt nguồn đột ngột" trên ổ Seagate, nhưng là số lần nạp/thu đầu đọc trên ổ HGST/WD Ultrastar; F1 là số khối 512 byte trên ổ cứng cơ, nhưng là GiB hay 32 MiB tuỳ SSD. Đọc theo một bảng chung thì sai.

DonO dùng một bộ dữ liệu (`src/DonO.Core/Disks/smart-attributes.json`, nhúng vào DonO.Core): nghĩa chung, phần khác theo loại ổ (ổ cứng cơ, SSD), rồi từng dòng ổ nhận theo tên model. Mỗi mục ghi mức tin cậy và nguồn; chỉ số không có trong bộ dữ liệu được ghi là "chưa có trong dữ liệu". Cách tổ chức, các mức tin cậy, nguồn đã dùng và cách thêm một dòng ổ: [SMART-ATTRIBUTES.md](SMART-ATTRIBUTES.md).

- `SmartCatalog.Resolve(model, kind)` trả về `SmartProfile` của ổ: nghĩa từng chỉ số và danh sách thuộc tính cho từng bộ đếm (`SmartRole`).
- `SmartTable.ToCounters(profile)` đọc bộ đếm theo danh sách đó, nên phân tích ở §5 không phụ thuộc ID cụ thể.
- Báo cáo HTML nhận nghĩa của từng chỉ số trên chính ổ đó (`info`), và cả bộ dữ liệu cho phần giải thích thuật ngữ.

## 4. Mô hình dữ liệu

```text
PhysicalDiskData (Native)  ──FromNative──>  DiskReading     một ổ lúc này: định danh, phân vùng, SMART/NVMe, DiskCounters
DiskEventLog.Read          ─────────────>  DiskLog         Power, Arrivals, Storage, Mounts, SystemLogStart
DiskHistoryStore + CDI     ─────────────>  DiskSnapshot[]  (Time, Serial, Source, DiskCounters)
                                   │
                      DiskHealthAnalyzer.Analyze (hàm thuần, không I/O)
                                   │
                                   v
DiskHealthReport ── Disks: DiskHealth(Disk, Level, Findings, Latest)
                 │          + History, PowerCycleSteps, DailyEvents   (cho biểu đồ của báo cáo HTML)
                 ├─ MachineFindings: DiskFinding[]
                 └─ PowerEvents, MachineDailyEvents
```

- `DiskCounters`: các bộ đếm DonO theo dõi, tất cả đều nullable vì mỗi ổ có một phần.
- `PowerEvent(Time, Kind)`: `Boot` (bật máy sau khi tắt, hoặc chưa rõ), `Restart` (khởi động lại), `Shutdown`, `Sleep`, `Resume`, `UnexpectedShutdown`. `DiskEventLog.MarkRestarts` đổi `Boot` thành `Restart` theo Kernel-Power 109 (§5.3).
- `PowerCycleStep(From, To, Before, After, MachineStarts, Judged)` cùng `Restarts`: một khoảng giữa hai lần đọc bộ đếm bật/tắt (§5.3). `MachineStarts` đếm mọi lần khởi động (kể cả khởi động lại) và thức dậy; `Restarts` là số lần khởi động lại trong đó. `Unexplained` là số lần ổ chắc chắn tự tắt bật; `AtRestart` là số lần tăng chỉ khớp với lần khởi động lại; `TellsRestarts` cho biết khoảng đó có dùng được để xét khởi động lại hay không. Khoảng không xét được (`Judged` = false) có cả hai bằng 0. Phát hiện `PowerCycledAlone` và `PowerCycledAtRestart` là tổng của các khoảng này.
- `DailyEventCount(Day, Kind, Count)`: số sự kiện lỗi mỗi ngày theo loại. Với một ổ, `SurpriseRemoval` đếm các lần mất kết nối. `MachineDailyEvents` đếm các lần card điều khiển reset.
- `DiskFinding(Code, Severity)` cùng `Detail`, `Count`, `Before`, `After`, `Expected`, `Since`, `Until`, `Times`. Lõi chỉ trả về mã và số liệu. Lời giải thích tiếng Việt nằm ở lớp giao diện (`DiskText`).
- `Severity`: `Info`, `Warning`, `Critical`. Mức của ổ (`HealthLevel`) là mức cao nhất trong các phát hiện, trừ `Info`.
- Analyzer nhận `now` từ ngoài vào, nên test được với thời gian cố định.

## 5. Quy tắc cảnh báo

### 5.1 Từng ổ

| Mã | Điều kiện | Mức | Vì sao |
|---|---|---|---|
| `Disconnected` | Có lần "đến" 0 phân vùng trong khoảng xét. Nếu không có sự kiện 1006 nào thì dùng `disk` 157. | Critical | Ổ đang chạy mà biến mất thì dữ liệu ghi dở bị mất. Bỏ qua ổ cắm rút và ổ trắng chưa phân vùng. |
| `PowerCycledAlone` | Bộ đếm bật/tắt tăng nhiều hơn mọi lần máy khởi động (kể cả khởi động lại) và thức dậy (§5.3). | Warning từ 2 lần thừa, Critical từ 4 | Ổ mất điện chập chờn: dây nguồn, bộ chia, đầu cắm. |
| `PowerCycledAtRestart` | Bộ đếm tăng nhiều hơn số lần bật máy và thức dậy, phần dư không quá số lần khởi động lại (§5.3). | Info; Warning khi dư từ 2 lần mà có lần khởi động lại không làm tăng | Ổ có thể tự mất điện, đúng lúc có lần khởi động lại. Nếu lần khởi động lại nào cũng làm tăng thì đó là cách máy hoạt động (Info). |
| `DataLost` | Ntfs 50/141 | Critical | Windows đã bỏ phần dữ liệu không ghi được. |
| `IoErrors` | `disk` 7, 154 | Critical | Bad block, lỗi phần cứng. |
| `IoErrors` | `disk` 11, 15, 51, 153 | Warning | Lỗi bộ điều khiển, không phản hồi, đọc/ghi lại. Nhóm theo loại, kèm số lần và lần gần nhất. |
| `FileSystemDamaged` | Ntfs 55/130/131/137/140 | Warning | Kèm các chữ ổ *hiện tại* của ổ có lỗi. |
| `SectorsGrowing` | Sector hỏng/chờ/không đọc được tăng so với lần đọc cuối trước khoảng xét | Critical | Bề mặt đĩa đang xấu đi. |
| `SectorsGrowing` | Tăng trước khoảng xét, từ đó tới nay giữ nguyên | Warning | Từng xấu đi, cần theo dõi. |
| `SectorsPresent` | Lớn hơn 0 nhưng không có lịch sử để so | Warning | |
| `CrcErrorsGrowing` | C7 tăng | Warning | Thường do cáp dữ liệu, không phải do mặt đĩa. |
| `PowerLossGrowing` | Bộ đếm mất điện của ổ (C0, AE hoặc EB theo §3.4; NVMe: unsafe shutdowns) tăng hơn số lần cả máy bị tắt đột ngột, từ 2 lần trở lên | Warning | Ổ không có bộ đếm này, hoặc có nhưng không qua được kiểm tra chéo (§3.1), không được xét. |
| `PredictsFailure`, `AttributeFailing` | Cờ dự báo hỏng, hoặc thuộc tính ≤ ngưỡng hãng | Critical | |
| `NvmeCriticalWarning` | Byte cảnh báo của NVMe khác 0 | Critical | |
| `NvmeWearing` | Đã dùng ≥ 90 % (Warning), ≥ 100 % (Critical) | | |
| `NvmeMediaErrors` | Lỗi toàn vẹn dữ liệu > 0 (Warning); đang tăng (Critical) | | |
| `HighTemperature` | HDD ≥ 55 °C (Warning), ≥ 60 °C (Critical). SSD/NVMe ≥ 70 / 80 °C. | | |
| `SmartNeedsElevation`, `UsingCrystalDiskInfo` | Ổ sau card SAS khi không có quyền admin | Info | Nói nguồn của số liệu. |

### 5.2 Toàn máy

| Mã | Điều kiện | Mức |
|---|---|---|
| `ControllerResets` | Miniport 129, nhóm theo card (ví dụ `LSI_SAS3i \Device\RaidPort2`) | Warning |
| `UnexpectedShutdowns` | Kernel-Power 41. Một lần là Info, nhiều lần là Warning. | Info / Warning |
| `UnknownDiskErrors` | Lỗi mang số ổ không gán được cho ổ nào đang có | Warning |
| `ShortLog` | System log bắt đầu sau đầu khoảng xét | Info |
| `NoHistory` | Chưa có lịch sử nào (lần chạy đầu, không có CrystalDiskInfo) | Info |

### 5.3 Ổ tự tắt bật: cách tính

Bộ đếm bật/tắt của ổ (SMART 0C) tăng khi ổ được cấp điện lại:
- **Tăng** khi máy bật từ trạng thái tắt hoặc thức dậy từ chế độ ngủ.
- **Thường không tăng** khi khởi động lại (restart), vì nguồn máy không bị cắt. Trên một số máy (BIOS, card điều khiển, hộp ổ USB) ổ vẫn bị ngắt điện.

**Phân biệt khởi động lại với bật máy.** Trước khi tắt hay khởi động lại, Windows ghi Kernel-Power 109 với `ShutdownActionType`: 5 là khởi động lại, 4 và 6 là tắt hẳn. Một lần Kernel-General 12 là `Restart` khi lần 109 cuối cùng kể từ lần khởi động hoặc thức dậy trước đó là 5, và sau nó không có Kernel-Power 41 (Windows ghi 41 ngay sau lần khởi động kế tiếp nếu phiên trước kết thúc không đúng cách, ví dụ máy treo lúc khởi động lại rồi bị tắt nguồn). Thiếu 109, hoặc có điều gì không chắc, thì giữ `Boot`: tính là ổ có thể đã mất điện. Ví dụ: 00:23:34 có 109 = 5 rồi 00:24:19 khởi động, đó là `Restart`; 00:25:06 có 109 = 4 rồi 09:17:16 khởi động, đó là `Boot`. Một ổ tăng 1 trong khoảng này là khớp với một lần bật máy.

Với mỗi cặp lần đọc liên tiếp (t₁, v₁) → (t₂, v₂) của một ổ, đếm trong (t₁, t₂] số lần bật máy và thức dậy *b*, số lần khởi động lại *r*:

```text
tăng         = v₂ − v₁
thừa         = max(0, tăng − (b + r))                       → PowerCycledAlone
khớp khởi động lại = thừa > 0 ? 0 : min(r, max(0, tăng − b))   → PowerCycledAtRestart
```

*b + r* là **giới hạn trên** của mức tăng hợp lệ, nên `PowerCycledAlone` không báo nhầm ở máy ngắt điện ổ khi khởi động lại. Phần tăng nằm giữa *b* và *b + r* thì chưa chắc chắn, nên được báo riêng:
- lần khởi động lại nào (xét được) cũng làm bộ đếm tăng, từ 2 lần trở lên: máy ngắt điện ổ khi khởi động lại, Info;
- có lần làm tăng, có lần không, và dư từ 2 lần: Warning, vì cùng một máy thì khởi động lại phải giống nhau, nên nhiều khả năng ổ tự mất điện;
- chỉ dư 1 lần: Info.

Khoảng đã có thừa thì không dùng để xét khởi động lại: ổ đã tự mất điện trong khoảng đó, nên mức tăng không cho biết lần khởi động lại có ngắt điện ổ hay không. Nếu không bỏ các khoảng này, một ổ tự mất điện rất nhiều sẽ bị kết luận nhầm là "máy ngắt điện ổ mỗi lần khởi động lại".

Chỉ xét cặp có t₁ nằm trong khoảng xét và sau `SystemLogStart`. Lý do: sự kiện khởi động chỉ được đọc từ đầu khoảng xét, và trước `SystemLogStart` thì không còn sự kiện nào. Tính riêng từng cặp, để một đợt khởi động lại liên tục không "che" cho một lần mất điện ở cặp khác.

Ví dụ, ba lần đọc liên tiếp của một ổ mất điện chập chờn:

| Khoảng | Bộ đếm tăng | Khởi động/thức dậy | Thừa |
|---|---|---|---|
| 1 (2 ngày) | 17 | 6 (3 lần bật/thức, 3 lần khởi động lại) | 11 |
| 2 (3 giờ) | 2 | 0 | 2 |
| 3 (15 giờ) | 1 | 1 | 0 |

Tổng thừa 13 lần: Critical.

**Bộ đếm cho biết số lần, không cho biết lúc nào.** Ổ mất điện vào lúc nào đó trong (t₁, t₂]; điểm t₂ chỉ là lần đọc. Vì vậy, với mỗi khoảng có thừa hoặc có phần chỉ khớp với khởi động lại, DonO gắn kèm các sự kiện của chính ổ đó trong khoảng (`PowerCycleStep.Events`): mỗi loại sự kiện được gom thành đợt, hai sự kiện cách nhau không quá 2 phút thì chung một đợt; giữ tối đa 12 đợt, phần còn lại chỉ đếm (`EventsLeftOut`).

Liên hệ giữa ổ tự tắt bật và các sự kiện khác:

| Điều xảy ra | Bộ đếm bật/tắt của ổ | Nhật ký Windows |
|---|---|---|
| Ổ mất điện đủ lâu để Windows thấy ổ biến mất | tăng, không có lần bật máy bù | Mất kết nối (Partition 1006 với 0 phân vùng, disk 157), thường kèm mất dữ liệu đang ghi |
| Ổ mất điện rất ngắn, ổ vẫn trong danh sách của Windows | tăng | chỉ "không phản hồi" (disk 15) dồn trong vài giây lúc đĩa quay lên lại, có thể kèm đọc/ghi lại và lỗi NTFS; hoặc không có gì nếu lúc đó không đọc ghi |
| Ổ mất kết nối nhưng vẫn có điện (cáp dữ liệu, cổng, card) | không tăng | mất kết nối |
| Cả máy mất điện (máy tắt đột ngột) | tăng, lần bật máy sau đó bù vào | Kernel-Power 41 |

Bộ đếm mất điện đột ngột của ổ (C0 và tương đương, nếu ổ có) tăng ở cả hai trường hợp mất điện của ổ lẫn máy tắt đột ngột. Nhiều ổ cùng tự tắt bật trong cùng khoảng, hoặc máy cũng hay tắt đột ngột, thì nghi bộ nguồn hay dây nguồn chung; chỉ một ổ thì nghi dây, đầu cắm của ổ đó, hoặc chính ổ.

## 6. Gán sự kiện cho ổ (`DiskResolver`)

Sự kiện trong nhật ký nói về ổ theo nhiều cách. Gán theo thứ tự:

1. **Có serial** (Ntfs 140): dùng luôn, nếu serial đó là một ổ đang có.
2. **Có số ổ** (`\Device\HarddiskN`, `disk` 157):
   - Windows đánh lại số ổ ở mỗi lần "đến". Ổ đứng sau một card SAS bị reset có thể đổi số.
   - Dùng sự kiện 1006 gần nhất mang số đó, xảy ra trước sự kiện lỗi, cộng 10 giây dung sai.
   - Không có thì dùng số ổ hiện tại, nhưng chỉ khi lỗi xảy ra sau lần khởi động cuối.
   - Vẫn không gán được thì đưa vào `UnknownDiskErrors`.
3. **Có chữ ổ** (`X:\…`) hoặc **thiết bị volume** (`\Device\HarddiskVolumeN\…`):
   - Thiết bị volume được đổi ra chữ ổ qua sự kiện Ntfs 98 gần nhất trước đó.
   - Chữ ổ được gán cho ổ *đang* mang chữ đó.
   - **Chữ ổ không tính ngược về trước khi ổ đó xuất hiện lần đầu.** Ví dụ: một ổ mới lắp nhận chữ D: hôm nay. Lỗi "D:" từ tuần trước là của ổ khác đang mang chữ D: lúc đó, nên không bị tính cho ổ mới.

Khoảng xét mặc định là 30 ngày, nên số ổ và chữ ổ cũ đã đổi nhiều lần. Đây là lý do phải đọc sự kiện 1006 lùi thêm 60 ngày.

## 7. Lịch sử số liệu

Một lần đọc chỉ cho biết giá trị hiện tại. Muốn biết "đang tăng" thì cần lịch sử.

### 7.1 Lịch sử của DonO

- File `%LOCALAPPDATA%\DonO\disks\history.jsonl`. Mỗi dòng là một `DiskSnapshot` dạng JSON camelCase. Đổi được bằng `--history`.
- Mỗi lần chạy lệnh, một lần đọc chỉ được ghi thêm khi:
  - ổ chưa có trong lịch sử;
  - có bộ đếm thay đổi (không tính nhiệt độ);
  - hoặc đã hơn 12 giờ kể từ dòng cuối (`KeepAliveInterval`).
  Nhờ vậy file nhỏ, mà vẫn biết được bộ đếm đứng yên từ lúc nào.
- Dòng hỏng (ví dụ ghi dở khi mất điện) bị bỏ qua khi đọc.
- `--no-save` không ghi gì.
- **Không đọc hoặc không ghi được lịch sử thì lệnh vẫn chạy.** Bảng (hoặc JSON) và báo cáo HTML vẫn đủ, kèm một cảnh báo nói file nào, vì sao, và nên làm gì. Lý do được xếp thành: không có quyền (kể cả Controlled folder access chặn), không thấy ổ hoặc thư mục, ổ đầy, file đang bị chương trình khác mở (`FileProblem` trong DonO.Core); lỗi khác thì in nguyên thông báo của hệ thống. Lệnh vẫn trả mã 0.
  - Không đọc được: lần này chỉ so được với lịch sử CrystalDiskInfo (§7.2), nên có thể bỏ sót thay đổi của bộ đếm kể từ lần chạy trước. Lần đọc này cũng không được ghi thêm vào file đó, vì DonO không ghi vào file mà nó không đọc được.
  - Không ghi được: kết quả lần này vẫn đầy đủ, chỉ lần đọc này không được lưu.
  - **Không ghi sang chỗ khác.** Ghi sang file khác sẽ tách lịch sử làm hai, và lần sau DonO chỉ đọc một trong hai. DonO cũng không tạo thư mục dữ liệu nào cạnh file chạy.
  - Báo cáo HTML chỉ ghi lý do, không ghi đường dẫn, vì trang có thể được gửi cho người khác. `--json` có `historyPath`, `historyReadProblem` và `historyWriteProblem`.
- Sau bảng, lệnh in đường dẫn file lịch sử đang dùng, để người dùng biết file nằm ở đâu.

### 7.2 Nhập lịch sử của CrystalDiskInfo

CrystalDiskInfo (nếu đã cài và từng chạy) lưu lịch sử ở `<thư mục cài>\Smart\<model><serial>\`:
- Mỗi bộ đếm là một file CSV, mỗi dòng có dạng `yyyy/MM/dd HH:mm:ss,giá trị` (giờ máy).
- Chỉ ghi khi giá trị đổi.
- DonO đọc `PowerOnCount`, `PowerOnHours`, `ReallocatedSectorsCount`, `CurrentPendingSectorCount`, `UncorrectableSectorCount` và `Temperature`. Các file theo ID thuộc tính (`0C.csv`…) chỉ có giá trị chuẩn hoá, nên không dùng.
- Thư mục được ghép với ổ khi tên thư mục kết thúc bằng serial.
- Các mốc thời gian của mọi file được gộp lại. Mỗi mốc mang giá trị cuối cùng đã biết của từng bộ đếm.
- Dữ liệu này chỉ được đọc, không chép vào lịch sử của DonO.
- File CSV nào không đọc được (ví dụ CrystalDiskInfo đang giữ file) thì bị bỏ qua ở lần chạy này; lệnh không dừng.

Nhờ lịch sử này, DonO thấy được sector hỏng tăng qua nhiều năm ngay ở lần chạy đầu, kể cả với ổ sau card SAS khi chưa có quyền admin.

## 8. Lệnh `dono-cli disks`

```text
dono-cli disks [DRIVES...] [--days <N>] [--json] [--html <PATH> | --no-html] [--history <FILE>] [--no-save]
```

| Tuỳ chọn | Ý nghĩa |
|---|---|
| `[DRIVES...]` | Ổ cần kiểm tra, có thể ghi nhiều ổ: chữ ổ (`J`, `J:` hay `J:\`) chọn ổ chứa phân vùng đó, số ổ (`3`, cột Số của bảng) chọn đúng ổ đó, kể cả ổ không có chữ ổ như ổ thành viên của Storage Pool. Không ghi thì kiểm tra mọi ổ. Xem §8.2. |
| `--days <N>` | Xét N ngày gần nhất, 1–3650, mặc định 30. |
| `--json` | Xuất `DiskHealthReport` dạng JSON (camelCase, enum dạng chữ) thay vì bảng. Khi đó báo cáo HTML chỉ được ghi nếu có `--html`, để kịch bản chạy nhiều lần không để lại file. |
| `--html <PATH>` | Chỗ ghi báo cáo HTML (§8.1). Mỗi lần chạy đều ghi báo cáo; không có `--html` thì ghi vào `Documents\DonO`. `PATH` là thư mục khi nó đã là thư mục, kết thúc bằng `\`, hoặc không có đuôi; khi đó tên báo cáo kèm thời gian bắt đầu chạy: `o-dia_2026-12-13_14-30-05.html`. `PATH` có đuôi (`o-dia.html`) thì ghi đúng file đó, lần sau ghi đè. Thư mục chưa có thì tự tạo. Bảng hoặc JSON vẫn in ra như thường; với `--json`, dòng "Đã ghi báo cáo HTML" đi ra stderr. |
| `--no-html` | Không ghi báo cáo HTML. Không dùng cùng `--html`. |
| `--history <FILE>` | Đường dẫn file lịch sử (§7.1). Chỉ ghi tên file (`history.jsonl`) thì file nằm ở thư mục đang đứng. Đường dẫn không hợp lệ thì báo lỗi và trả mã 1. |
| `--no-save` | Không ghi lần đọc này vào lịch sử. |

`dono-cli --help`, `dono-cli disks --help` và `dono-cli help disks` in các tuỳ chọn kèm ví dụ.

Bảng in ra gồm các cột Số, Phân vùng, Model, Serial, Loại, Dung lượng, Nhiệt độ, Giờ chạy, Bật/tắt, Tình trạng.
- Loại ghi "(card SAS)" khi ổ nằm sau card SAS/RAID.
- Dấu `*` đánh dấu số liệu lấy từ CrystalDiskInfo.
- Serial dài hơn 20 ký tự được rút gọn.

Sau bảng là phần giải thích theo từng ổ (✖ Critical, ! Warning, i Info), rồi phần "Toàn máy", rồi một dòng kết luận. Mỗi lỗi kèm tối đa 5 thời điểm gần nhất.

Lệnh trả mã 0 cả khi có cảnh báo. Cảnh báo là kết quả, không phải lỗi; kịch bản tự động đọc mức của từng ổ trong `--json`. Lịch sử không đọc hay không ghi được cũng chỉ là cảnh báo, mã vẫn là 0 (§7.1). Mã 1 khi không ghi được file HTML, hoặc khi không thấy ổ nào trong số đã chọn (DESIGN §A5.3). Chỗ ghi báo cáo được kiểm tra trước khi đọc ổ: đường dẫn sai thì lệnh dừng ngay, chưa ghi gì vào lịch sử. Lỗi được nói kèm lý do (không có quyền, không thấy ổ hoặc thư mục, ổ đầy, file đang bị mở). Nhật ký không đọc được thì lệnh vẫn chạy, chỉ thiếu phần lỗi trong nhật ký.

### 8.1 Báo cáo HTML

Một file HTML duy nhất, mở được khi không có mạng. Template `src/DonO.Workflows/Disks/disks-report.html` được nhúng vào DonO.Workflows, nên `dono-cli` và `DonO.exe` ghi cùng một trang; `DiskHtmlReport` thay chỗ `/*REPORT-DATA*/` bằng dữ liệu JSON.

- **An toàn.** CSP `default-src 'none'`: trang không tải gì từ bên ngoài. Dấu `<` trong dữ liệu được viết thành `\u003c`, nên tên model hay serial lạ không đóng được thẻ script. Mọi chữ lấy từ thiết bị đều được đưa vào trang dưới dạng text, không phải HTML.
- **Câu chữ do chương trình sinh ra, không có AI.** Mỗi loại phát hiện (`FindingCode`) có một mẫu câu cố định trong `DiskText.Describe`, được điền số liệu và thời điểm của máy đang chạy. `DiskText.Title` cho tên ngắn, `DiskText.Term` cho khoá thuật ngữ. `DiskText.Rules` liệt kê mọi loại cảnh báo DonO có thể đưa ra, với điều kiện và các mức; trang in danh sách này ở phần giải thích thuật ngữ, nên máy khác có lỗi khác vẫn có mục giải thích tương ứng.
- **Cách gọi tên ổ thống nhất trên cả trang:** "Model – Serial", rồi các chữ ổ trên nó (ví dụ `ST1000LM035-1RK1 – ABCD1234 · G: K:`). Ổ không đọc được model thì gọi "Ổ số N".
- **Tổng quan đứng đầu**, để thấy toàn cảnh rồi mới đi vào chi tiết:
  - dòng kết luận: mức tệ nhất, những ổ nào (bấm để mở ổ đó), nên làm gì;
  - các ô số: số ổ theo từng mức, số lần máy tắt đột ngột, số lần card điều khiển reset;
  - thẻ từng ổ, xếp ổ cần chú ý nhất lên trước: mức, tên ổ, dung lượng · loại · cổng nối, rồi từng phân vùng với "còn 84 / 108 GB". Thanh của phân vùng dài theo phần nó chiếm trên ổ, nên phân vùng lớn có thanh dài hơn; phần tô là phần đã dùng, tô vàng khi đã dùng hơn 95 %. Sau đó là 3 phát hiện chính, nhiệt độ, giờ chạy, số lần bật/tắt;
  - bảng chỉ số, mỗi hàng một ổ: mất kết nối, tự tắt bật, mất dữ liệu ghi, lỗi đọc/ghi, lỗi cấu trúc thư mục, sector hỏng (NVMe: lỗi toàn vẹn), lỗi CRC, nhiệt độ, giờ chạy. Ô tô đỏ kèm ✖ là nguy hiểm, ô tô vàng kèm ! là nên xem lại, "–" là không có số liệu (rê chuột để biết vì sao);
  - lưới lỗi theo ngày: mỗi hàng một ổ, thêm hàng card điều khiển reset và hàng máy tắt đột ngột. Chấm đỏ là ngày có mất kết nối, mất dữ liệu hoặc tắt đột ngột.
- **Thang màu của lưới lỗi tự co giãn theo số liệu** (`heatScale`): ít sự kiện là màu nhạt, nhiều là màu đậm, chia 5 bậc từ 1 đến ngày nhiều nhất của chính biểu đồ đó, theo thang lũy thừa rồi làm tròn (ví dụ 1–7 · 8–50 · 51–350 · 351–2.500 · 2.501–18.969). Ngày nhiều nhất không quá 5 sự kiện thì mỗi số một bậc. Ở chế độ tối, bậc thấp là xanh xám mờ, bậc cao là xanh rực nhất. Loại sự kiện mà trang chưa biết tên vẫn hiện, dưới đúng mã của nó.
- **Chi tiết ổ: chọn ổ trong danh sách thả xuống**, không trải dài mọi ổ. Mặc định mở ổ cần chú ý nhất. Liên kết `#disk-<số>` (từ thẻ, bảng chỉ số, dòng kết luận) chọn ổ đó. Phần chi tiết gồm tên ổ, firmware, nguồn số liệu, lần đọc, rồi các mục gập/mở được:
  - **Phát hiện**: tiêu đề mang màu và biểu tượng của phát hiện nặng nhất, mở sẵn; mỗi phát hiện kèm mọi thời điểm;
  - **Phân vùng**: các thanh như ở thẻ, và bảng chữ ổ, nhãn, hệ thống file, dung lượng;
  - **Chỉ số chính**: nhiệt độ so với ngưỡng, giờ chạy (cộng dồn mọi lần có điện, quy ra năm; không phải tuổi của ổ), số lần bật/tắt, sector, CRC; NVMe thì hao mòn và dự phòng. Cả ô chỉ tô màu khi chính con số là vấn đề (nhiệt độ, sector lớn hơn 0). Bộ đếm cộng dồn (bật/tắt, CRC, tắt nguồn đột ngột) thì luôn lớn ở ổ cũ, nên ô giữ màu thường và chỉ dòng nói phần tăng trong khoảng xét được tô, kèm biểu tượng (ví dụ "Tự tắt bật **18** lần trong khoảng xét"), để không ai đọc nhầm con số cộng dồn là số lần lỗi;
  - **Biểu đồ**: bộ đếm bật/tắt qua các lần đọc trong khoảng xét. Mỗi lần bật máy hoặc thức dậy là một vạch xám liền cao hết biểu đồ, mỗi lần khởi động lại là một vạch đứt. Chấm đỏ kèm "+N" là chỗ ổ tự tắt bật, chấm vàng kèm "+N?" là chỗ chỉ khớp nếu ổ mất điện lúc khởi động lại (§5.3). Chấm nằm ở lần đọc, nên cả khoảng từ lần đọc trước tới nó được tô nhạt (đỏ hoặc vàng): ổ mất điện vào lúc nào đó trong vùng này. Tam giác ở mép trên là lúc ổ có lỗi trong nhật ký trong vùng đó. Tooltip và bảng tách số lần bật/thức với số lần khởi động lại, và liệt kê các lúc đó kèm loại lỗi, số lần, máy đang làm gì (đang tắt để khởi động lại, vừa khởi động, vừa thức dậy); không có lỗi nào thì nói rõ là mất điện rất ngắn lúc không đọc ghi thì Windows không thấy. Lưới lỗi theo ngày của riêng ổ, mỗi hàng một loại sự kiện; khi ổ có tự tắt bật, lời dẫn nói thêm rằng không phải lần nào cũng có "Mất kết nối". Sector hỏng, lỗi CRC, lỗi toàn vẹn qua toàn bộ lịch sử, chỉ vẽ khi từng lớn hơn 0 và có thay đổi;
  - **Bảng SMART**, mở đầu bằng một dòng nói ổ được đọc theo dữ liệu của dòng ổ nào và mức tin cậy (hoặc "chưa có dữ liệu riêng cho dòng ổ này"), rồi mục "Cách đọc bảng SMART": Hiện tại, Tệ nhất, Ngưỡng là điểm ổ tự chấm (thường từ 100, càng cao càng tốt; không phải số đo); giá trị thô là số đo thật trong 6 byte, cách ghi do hãng định. Mục này có ví dụ lấy từ chính số liệu của ổ, chỉ nói điều số liệu cho phép (ví dụ "điểm = 100 − nhiệt độ" chỉ khi đúng là vậy), kèm hình 6 byte có ghi tên từng phần. Cột của bảng: ID, tên tiếng Việt theo bộ dữ liệu (kèm nhãn "cần chú ý" hoặc "chưa có trong dữ liệu" khi nghĩa chưa chắc; rê chuột để xem nghĩa, ghi chú, mức tin cậy và nguồn), **Số đo** (giải mã từ giá trị thô, có đơn vị), Hiện tại (thanh điểm, vạch xám là tệ nhất, vạch đỏ là ngưỡng), Tệ nhất, Ngưỡng, Đánh giá, rồi giá trị thô ở hai cột DEC và HEX (12 chữ số, như CrystalDiskInfo; byte được dùng in đậm). Dòng có vấn đề được tô (đỏ hoặc vàng, có biểu tượng) và cột Đánh giá ghi lý do: chạm ngưỡng hỏng; từng chạm ngưỡng (tệ nhất đã xuống tới ngưỡng, như "In_the_past" của smartctl); hoặc phát hiện trên bộ đếm DonO đọc từ chỉ số đó (`role` trong dữ liệu, lấy từ `SmartTable.CounterSources`), ví dụ 0C "Tự tắt bật 18 lần trong khoảng xét", 05 "Tăng từ 12 lên 17". Tiêu đề mục mang màu của dòng nặng nhất và ghi số dòng cần xem. Bảng giữ đủ mọi chỉ số ổ báo, theo thứ tự ID như CrystalDiskInfo;
  - cách giải mã giá trị thô (`readRaw`) theo định dạng (`format`) bộ dữ liệu ghi cho chỉ số trên dòng ổ đó; mỗi cách chỉ dùng khi các byte khớp với nó, không khớp thì để nguyên. Danh sách định dạng: [SMART-ATTRIBUTES.md §4](SMART-ATTRIBUTES.md#4-định-dạng-giá-trị-thô).

  - **NVMe health log**.
- **Ngưỡng SMART chỉ có khi chạy với quyền quản trị.** Windows chỉ trả ngưỡng hỏng qua lệnh SMART READ THRESHOLDS bằng pass-through, lệnh này cần quyền quản trị; đường không cần quyền (`IOCTL_STORAGE_PREDICT_FAILURE`) chỉ có giá trị. `smartThresholdsRead` trong dữ liệu cho biết đã đọc được chưa; chưa thì cột ngưỡng là "–" kèm một dòng giải thích. CrystalDiskInfo luôn chạy với quyền quản trị nên luôn có ngưỡng.
- **Toàn máy:** các phát hiện chung (gập/mở được, mang màu phát hiện nặng nhất) và lịch bật/tắt máy: trục ngang là ngày, trục dọc là giờ trong ngày (0h ở dưới, 24h ở trên). Mỗi sự kiện có màu và hình riêng: bật máy ▲ xanh dương, khởi động lại △ xanh dương rỗng, thức dậy ● xanh ngọc, ngủ ◆ vàng, tắt máy ■ màu chữ, tắt đột ngột ✖ đỏ. Ở dạng bảng, hàng tắt đột ngột được tô đỏ và in đậm. Bộ màu đã qua kiểm tra mù màu cho mọi cặp ở cả hai chế độ.
- **Giải thích thuật ngữ, gập sẵn:** mọi chữ có gạch chân chấm đều có tooltip ngắn khi rê chuột hoặc tab tới; bấm vào thì trang mở phần giải thích (và nhóm chứa nó) rồi nhảy tới mục đó (`#g-<khoá>`). Gồm danh sách các loại cảnh báo (`#rule-<mã>`), các nhóm thuật ngữ, bảng các chỉ số SMART thường gặp (`#smart-<ID>`), chỉ số SMART theo hãng và dòng ổ (`#smart-family-<id>`) và nguồn tài liệu, mỗi phần là một mục gập riêng. Bảng chỉ số đi kèm chú thích các mức tin cậy.
- **Biểu đồ không chỉ dựa vào chuột.** Mỗi biểu đồ có tooltip, và có "Xem dạng bảng" với cùng số liệu. Màu trạng thái luôn đi kèm biểu tượng và chữ. Có chế độ tối theo cài đặt của Windows, và vẽ lại khi đổi cỡ cửa sổ hoặc khi mở một mục đang gập.

### 8.2 Chỉ kiểm tra một số ổ

`dono-cli disks J F 3` chỉ kiểm tra các ổ đó:
- **Chỉ ổ được chọn bị hỏi SMART**, thống kê ATA và nhật ký sức khoẻ NVMe. Các ổ khác chỉ được lấy thông tin nhận dạng (model, serial, loại kết nối, dung lượng): Windows giữ sẵn các thông tin này, nên chính ổ không bị hỏi gì (`PhysicalDiskReader.ReadAll` với `readHealth`).
- Các ổ khác vẫn có trong lúc phân tích, rồi mới bị bỏ ra khỏi kết quả. Nhờ vậy lỗi của chúng trong nhật ký Windows vẫn được gán đúng ổ (§6), không bị tính thành "lỗi của ổ không rõ" ở phần toàn máy.
- Phần toàn máy (máy tắt đột ngột, card điều khiển reset) vẫn tính cho cả máy.
- Chỉ lần đọc của ổ được chọn được ghi vào lịch sử.
- Tiêu đề bảng ghi "Ổ đĩa đã chọn (J:, F:, ổ số 3)". Báo cáo HTML ghi các ổ đã chọn ở dòng đầu và trong phần ghi chú.
- Chữ ổ hay số ổ không có trong máy (chữ ổ chưa dùng, ổ mạng, ổ chưa sẵn sàng) thì được báo, còn các ổ khác vẫn được kiểm tra. Không thấy ổ nào thì lệnh trả mã 1 và chưa ghi gì.
- Viết sai (`JF`, `J:\Anh`) thì báo lỗi tham số ngay.

`dono-cli dupes` dùng cùng cơ chế: phần kiểm tra ổ trước khi quét chỉ hỏi SMART của các ổ sẽ được đọc (docs/dupscan/DUPES.md §5).

## 9. Kiểm thử

### 9.1 Test tự động

`tests/DonO.Core.Tests/Disks`, `tests/DonO.Workflows.Tests` và `tests/DonO.Cli.Tests`:

- **`DeviceFixtures`**: câu trả lời thật của thiết bị, ghi theo model ổ, không có serial (§9.2).
  - Bảng SMART và Device Statistics của Seagate ST2000DM008: 50 lần bật/tắt, 8.796 giờ, 38 °C, 20 lần rút đầu đọc.
  - Device Statistics của SSD TEAM T253LE120G: 1.192 lần, 41.227 giờ.
  - Health log NVMe của ADATA SX8100NP: 9 % hao mòn, 2.887 lần bật/tắt, 105 lần tắt đột ngột, 292 lỗi toàn vẹn dữ liệu.
- **`DeviceDataTests`** kiểm tra:
  - giải mã các khối trên; phần cao của giá trị thô được bỏ qua;
  - ngưỡng hãng; khối rỗng (ổ sau card SAS);
  - điền bộ đếm thiếu từ Device Statistics; phân loại HDD/SSD/NVMe/ổ cắm rút;
  - tách số ổ và chữ ổ từ trường sự kiện.
- **`SmartCatalogTests`** kiểm tra bộ dữ liệu SMART (§3.4):
  - bộ dữ liệu nhúng đọc được, mọi mục có tên, định dạng hợp lệ, mức tin cậy và nguồn có thật; bộ dữ liệu thiếu nguồn hoặc định dạng lạ bị từ chối;
  - nhận đúng dòng ổ từ tên model, kể cả tên bị cắt còn 16 ký tự; dòng ổ của loại khác không khớp (Samsung NVMe không nhận nghĩa của Samsung SATA);
  - Ultrastar không có bộ đếm mất điện; Seagate có, và 01 được tách số lỗi; Crucial đọc AE, Samsung đọc EB khi không có AE; dòng ổ đếm phút được đổi ra giờ;
  - kiểm tra chéo: ổ cứng cơ lạ có C0 = C1 bị gạt, số mất điện lớn hơn số lần bật/tắt bị gạt; SSD Phison có C1 bằng C0 vẫn giữ C0 (C1 của Phison không phải số lần nạp/thu đầu đọc);
  - mỗi bộ đếm được đọc từ chỉ số nào (`CounterSources`): Seagate có C0 là mất điện, Ultrastar thì không, TEAM đọc CRC ở DA.
- **`DiskHistoryTests`** kiểm tra:
  - ghi và đọc lại lịch sử, bỏ dòng ghi dở; chỉ ghi tên file (`history.jsonl`) thì file nằm ở thư mục đang đứng;
  - quy tắc giữ lần đọc;
  - gộp các file CSV của CrystalDiskInfo, ghép thư mục theo serial; file CSV đang bị giữ thì bị bỏ qua;
  - file lịch sử đang bị chương trình khác giữ: đọc và ghi đều trả lý do "đang bị mở" thay vì dừng, file không đổi; chỗ của file là một thư mục: ghi trả "không có quyền" và không có file nào được tạo ở chỗ khác.
- **`FileProblemTests`** (DonO.Core.Tests): lỗi file được xếp theo lý do (không có quyền, không thấy ổ hoặc thư mục kể cả ổ chưa sẵn sàng, ổ đầy, file đang bị mở, lỗi khác) theo loại lỗi và mã lỗi Win32.
- **`DiskSelectionTests`** (DonO.Core.Tests): đọc `j`, `F:`, `e:\`, `3` (trùng thì bỏ); từ chối `JF`, `J:\Anh`, số âm hay quá lớn và chỉ ra mục sai; không chọn gì là mọi ổ; ổ được chọn theo bất kỳ chữ ổ nào của nó hoặc theo số ổ; cái đã chọn mà máy không có; chữ ổ của các thư mục cho `dupes`.
- **`DiskEventLogTests`**: phân loại khởi động lại theo Kernel-Power 109: khởi động lại rồi tắt hẳn; tắt hẳn; khởi động lại bị treo (có Kernel-Power 41); 109 chỉ áp cho lần khởi động ngay sau nó; lần 109 cuối cùng quyết định.
- **`DiskHealthAnalyzerTests`**: mọi quy tắc ở §5–§6, dùng thời gian và bộ đếm theo mẫu nhật ký thật, gồm:
  - ổ mất điện chập chờn ở §5.3;
  - ổ tăng bình thường theo máy, kể cả qua 3 lần khởi động lại;
  - một lần khởi động lại giữ điện; phần tăng chỉ khớp với khởi động lại: một lần (Info), mọi lần (Info, máy ngắt điện), chỉ vài lần (Warning), và bỏ qua khoảng ổ đã tự tắt bật;
  - ổ đổi số sau khi card SAS reset;
  - chữ ổ của ổ khác trước khi ổ hiện tại xuất hiện;
  - khoảng đọc bắt đầu trước khoảng xét;
  - C0 tăng trong lịch sử của một ổ Ultrastar không thành cảnh báo mất điện, và bị bỏ khỏi lịch sử của báo cáo;
  - từng khoảng bật/tắt cho biểu đồ (khoảng nào được xét, mỗi khoảng thừa bao nhiêu) và số sự kiện theo ngày;
  - lỗi của ổ trong khoảng ổ tự tắt bật, gom thành đợt: một lần khởi động lại mà ổ trả lời "không phản hồi" 14 lần trong một giây, NTFS không ghi được nhật ký; đợt cách nhau quá 2 phút thì tách, giữ tối đa 12 đợt.
- **`DiskHtmlReportTests`** (DonO.Workflows.Tests) kiểm tra:
  - dữ liệu được nhúng vào trang và trang không tải gì từ bên ngoài: khuôn trang không có địa chỉ nào, dữ liệu chỉ chứa địa chỉ của nguồn tài liệu trong bộ dữ liệu SMART (liên kết để bấm);
  - serial chứa `</script>` không phá được trang;
  - mỗi chỉ số SMART mang nghĩa trên chính ổ đó: C0 = C1 được ghi là số lần thu đầu đọc kèm lý do; chỉ số lạ là "chưa có trong dữ liệu";
  - mọi phát hiện đều có tên ngắn và có mục trong phần giải thích thuật ngữ;
  - danh sách các loại cảnh báo (`DiskText.Rules`) có đúng một mục cho mỗi `FindingCode`, có điều kiện, có mức, có mục giải thích, và được nhúng vào trang;
  - không có pass-through thì dữ liệu ghi rõ là chưa đọc được ngưỡng SMART;
  - số lần khởi động lại của từng khoảng, các đợt lỗi trong khoảng, và sự kiện `Restart` có trong dữ liệu của trang;
  - mỗi dòng SMART mang tên bộ đếm DonO đọc từ nó (`role`), để trang tô đúng dòng có phát hiện;
  - mọi thuật ngữ trang dùng đều có trong phần giải thích;
  - lịch sử không đọc được đi vào trang dưới dạng lý do, không kèm đường dẫn hay thông báo của hệ thống.
- **`HelpTests`** (DonO.Cli.Tests): `disks --help` có mục "CẦN NHẬP GÌ" (`[DRIVES]`, nên dùng, tuỳ chọn nào cần giá trị, chỗ ghi báo cáo mặc định `Documents\DonO`) và ví dụ; trợ giúp chung liệt kê `disks` và chỉ tới `dono-cli disks --help`; `dono-cli help disks` chạy như `disks --help`.
- **`DisksSettingsTests`** (DonO.Cli.Tests): báo cáo HTML được ghi mặc định; với `--json` chỉ khi có `--html`; `--no-html` không ghi và không dùng được cùng `--html`; `[DRIVES]` nhận chữ ổ hoặc số ổ, không ghi là mọi ổ, viết sai thì báo lỗi; ổ đã chọn mà không thấy được báo trước phần lịch sử.
- **`DiskCheckNotesTests`** (DonO.Workflows.Tests, CLI và GUI dùng chung): lịch sử không đọc được thì nói file nào, lý do, và lần đọc này chưa được lưu (trừ khi `--no-save`), kèm chi tiết và cách sửa; không ghi được thì nói kết quả vẫn đủ; lỗi khác dùng nguyên thông báo của hệ thống; không có lỗi thì chỉ in đường dẫn file lịch sử, với `--no-save` thêm "(lần này không lưu)"; file bị chương trình khác mở thì gợi ý có thể Dọn Ổ đang chạy ở một cửa sổ khác.
- **`ReportTargetTests`** (DonO.Core.Tests): không có đường dẫn thì ghi vào `Documents\DonO`; thư mục (đã có, kết thúc bằng `\` hay `/`, không có đuôi, kể cả thư mục có dấu chấm trong tên) thì tên báo cáo kèm thời gian; file có đuôi, hoặc file đã có dù không có đuôi, thì dùng đúng file đó, báo cáo đi kèm đặt tên theo nó; thời gian trong tên là giờ máy, dạng `2026-12-13_14-30-05`.

### 9.2 Số đo trên ổ thật

Các điều dưới đây đọc được từ thiết bị thật, ghi theo loại và model ổ. Chúng là căn cứ của một số quy tắc và của nguồn `dono-observed` trong bộ dữ liệu (SMART-ATTRIBUTES.md).

| Loại hay model | Điều đọc được | Dùng ở |
|---|---|---|
| Ổ SATA cắm mainboard (driver AHCI) | Không cần quyền admin vẫn có đủ SMART và Device Statistics | §3.2 |
| SSD NVMe | Không cần quyền admin vẫn có đủ health log | §3.2 |
| Ổ cứng SATA sau HBA Avago/LSI SAS3 | Không có quyền admin: chỉ có model, serial, dung lượng. Có quyền admin: SAT ATA PASS-THROUGH(16) đọc được SMART, khớp với CrystalDiskInfo (số lần bật/tắt, sector đã thay thế) | §3.1, §3.2 |
| Toshiba DT01ACA100 | C0 bằng đúng C1 và lớn hơn nhiều so với số lần bật/tắt: C0 là số lần nạp/thu đầu đọc, không phải số lần mất điện | Kiểm tra chéo ở §3.1 |
| HGST Ultrastar HUS728T8TALE6L4, WD Ultrastar WUH721818ALE6L4 | Cũng có C0 bằng đúng C1. Bản DonO trước hiểu C0 là "tắt nguồn đột ngột" nên hiện sai | Lý do có bộ dữ liệu theo hãng (§3.4) |
| SSD NVMe dùng chế độ tiết kiệm điện | Giờ chạy thấp hơn nhiều so với thời gian máy đã dùng, trong khi số lần bật/tắt cao: đúng với ghi chú của chuẩn NVMe | §3.1 |

### 9.3 Kịch bản chạy thử

Cấu hình: Windows 10 hoặc 11, khoảng xét 30 ngày. Càng có nhiều loại ổ sau càng tốt:
- ổ cứng cơ và SSD SATA cắm mainboard;
- SSD NVMe;
- ổ sau card SAS/RAID;
- ổ USB;
- Storage Pool của Windows (Storage Spaces);
- CrystalDiskInfo đã cài và từng chạy.

| Bước | Mong đợi |
|---|---|
| `dono-cli disks` không có quyền admin | Ổ SATA có SMART và Device Statistics; NVMe có health log; ổ sau card SAS chỉ có model, serial, dung lượng, kèm lời giải thích cần quyền admin |
| Chạy lại có quyền admin, hoặc từ màn hình Ổ đĩa của `DonO.exe` qua tiến trình phụ | Ổ sau card SAS có SMART; số lần bật/tắt và sector đã thay thế khớp với CrystalDiskInfo |
| Máy có lịch sử CrystalDiskInfo | Lịch sử hiện ngay ở lần chạy đầu (§7.2), kể cả với ổ sau card SAS khi chưa có quyền admin |
| Ổ có C0 bằng C1 | Không có cảnh báo mất điện; báo cáo ghi C0 là số lần thu đầu đọc, kèm lý do |
| Storage Pool | Volume của pool được đánh giá theo ổ ảo; báo cáo chưa cho thấy ổ ảo gồm những ổ thật nào (§11) |
| So với kiểm tra thủ công (CrystalDiskInfo, Event Viewer) | Ổ có sector đã thay thế tăng, hay có lỗi mất kết nối và không phản hồi trong nhật ký, nhận đúng mức cảnh báo theo §5 |
| Chạy với `--no-save` | File lịch sử không đổi (so SHA-256 trước và sau) |

## 11. Giới hạn và việc còn lại

- **SMART qua card SAS cần quyền admin** (đã kiểm chứng, §3.2). Không có quyền admin thì chỉ có số liệu của CrystalDiskInfo, mà CrystalDiskInfo không lưu giá trị thô của C7 (lỗi CRC).
- **Bộ đếm cộng dồn chỉ được cảnh báo khi tăng.** Một ổ có sẵn hàng trăm lỗi CRC ở lần chạy đầu chưa có cảnh báo, vì chưa có lần đọc trước để biết lỗi xảy ra khi nào. Lần chạy đầu có lưu lịch sử sẽ làm mốc.
- **Cảnh báo "lỗi cấu trúc thư mục" chưa nói file nào.** Sự kiện Ntfs 130 có trường `RepairDetail` ghi tên mục NTFS đã xoá khi tự sửa (tên file, thư mục). DonO chưa đọc trường này.
- **Lỗi chỉ có chữ ổ, xảy ra trước khi ổ hiện tại xuất hiện,** không được gán cho ổ nào (§6). Có thể gán được nếu dựng lại lịch sử "chữ ổ ↔ serial" từ Ntfs 140.
- **Serial của NVMe** trong CrystalDiskInfo khác với serial Windows trả về, nên ổ NVMe không dùng được lịch sử CrystalDiskInfo. Lịch sử của chính DonO vẫn dùng được.
- **Khoảng xét bị giới hạn bởi System log** (thường vài tuần với kích thước mặc định). Muốn xét xa hơn phải tăng kích thước log, hoặc chạy lệnh định kỳ để lịch sử của DonO giữ số liệu.
- **Storage Spaces chưa được trình bày theo nhóm.** Volume của pool hiện như một ổ ảo riêng; báo cáo chưa ghép nó với các ổ thật bên dưới, chưa cho biết kiểu dự phòng (mirror, parity), số cột, dung lượng còn lại sau khi mất một ổ. Các số này đọc được không cần admin qua WMI `root\Microsoft\Windows\Storage` (`MSFT_StoragePool`, `MSFT_VirtualDisk`, `MSFT_PhysicalDisk`).
- **Bộ dữ liệu SMART chưa đủ.** Nhiều mục mới ở mức "nghĩa chung" hoặc "cần chú ý" vì hãng không công bố (Synology, Hikvision, TEAM, KIOXIA). Xem [SMART-ATTRIBUTES.md §7](SMART-ATTRIBUTES.md#7-việc-còn-lại).
- **Đã có báo cáo HTML riêng** (§8.1) và đã gắn vào `dono-cli dupes`: lệnh tìm trùng chạy kiểm tra ổ trước, chọn bản nên giữ trên ổ ổn định, không đọc ổ nguy hiểm, và dẫn tới báo cáo này ([DUPES.md](../dupscan/DUPES.md)). Đã có trong GUI (màn hình Ổ đĩa và bước kiểm tra ổ của màn hình Dữ liệu trùng, [GUI.md](../GUI.md)); chưa theo dõi định kỳ.
- **Báo cáo HTML chưa có bản tiếng Anh.** Tên phát hiện, phần giải thích và nhãn trong trang đều là tiếng Việt; bộ dữ liệu SMART cũng chỉ có tiếng Việt.

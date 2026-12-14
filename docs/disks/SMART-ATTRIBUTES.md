# Dọn Ổ — Bộ dữ liệu chỉ số SMART theo hãng (SMART-ATTRIBUTES.md)

> Nghĩa và cách đọc từng chỉ số SMART (ATA) theo hãng và dòng ổ: tệp `src/DonO.Core/Disks/smart-attributes.json`, mã `SmartCatalog` trong `src/DonO.Core/Disks/SmartCatalog.cs`.
> Dùng bởi phần tình trạng ổ đĩa: [DISK-HEALTH.md §3.4](DISK-HEALTH.md#34-bộ-dữ-liệu-chỉ-số-smart-theo-hãng).

---

## 1. Vì sao cần

Chuẩn ATA chỉ quy định khung của bảng SMART: mỗi chỉ số có ID, điểm hiện tại, điểm tệ nhất, ngưỡng và 6 byte giá trị thô. Nghĩa của ID và cách ghi 6 byte do từng hãng tự đặt. Vài chỉ số gần như hãng nào cũng hiểu giống nhau (09 giờ chạy, 0C số lần bật/tắt, 05 sector đã thay thế), còn lại thì khác nhau:

| ID | Hãng / dòng ổ | Nghĩa |
|---|---|---|
| C0 (192) | Seagate, WD (ổ cứng cơ) | Số lần thu đầu đọc khẩn cấp vì mất điện |
| C0 (192) | HGST/WD Ultrastar, Toshiba DT01 | Đúng bằng C1: số lần nạp/thu đầu đọc |
| C0 (192) | SSD Phison, Intel, Toshiba/OCZ | Số lần tắt nguồn không an toàn |
| C1 (193) | Ổ cứng cơ | Số lần nạp/thu đầu đọc |
| C1 (193) | SSD Phison (Kingston A400) | Số lần mất điện khi còn việc chưa ghi xong |
| A9 (169) | SSD Silicon Motion | Phần trăm tuổi thọ còn lại |
| A9 (169) | SSD Toshiba/OCZ | Số khối hỏng |
| F1 (241) | Ổ cứng cơ, Samsung SSD | Số khối 512 byte đã ghi |
| F1 (241) | Kingston, WD/SanDisk SSD | Số GiB đã ghi |
| C2 (194) | Micron | 3 số 2 byte: lúc đọc, thấp nhất, cao nhất |
| C2 (194) | SandForce (Kingston) | 3 số 2 byte: lúc đọc, cao nhất, thấp nhất |

Đọc mọi ổ theo một bảng chung thì sai: ví dụ báo "tắt nguồn đột ngột 71.739 lần" cho một ổ Ultrastar chỉ bật/tắt 58 lần. Bộ dữ liệu này ghi lại các khác biệt đó, kèm nguồn và mức tin cậy, để DonO đọc đúng và nói rõ khi chưa chắc.

## 2. Nguyên tắc

- **Có nguồn mới ghi.** Mỗi mục ghi nguồn (`sources`) và mức tin cậy (`status`). Mục thiếu một trong hai thì DonO không nạp bộ dữ liệu (test và lúc chạy đều báo lỗi).
- **Ưu tiên tài liệu của hãng.** Thứ tự: tài liệu kỹ thuật của hãng, rồi smartmontools (`drivedb.h`) và Wikipedia, rồi số đo trên ổ thật. Suy luận chỉ được ghi ở mức "cần chú ý".
- **Không biết thì nói không biết.** Chỉ số không có trong bộ dữ liệu được hiển thị là "chưa có trong dữ liệu"; dòng ổ mà hãng không công bố gì được ghi rõ "chưa có dữ liệu chuẩn".
- **Kiểm tra bằng chính số liệu của ổ.** Với các bộ đếm DonO dùng để cảnh báo, bộ dữ liệu không đủ: DonO còn so giá trị với các bộ đếm khác của ổ (§5).

## 3. Cấu trúc tệp

```json
{
  "sources":  { "<khoá>": { "title", "url"?, "kind": "vendor | reference | observed", "note"? } },
  "generic":  { "roles": { ... }, "attributes": { "<ID hex>": { ... } } },
  "kinds":    { "HardDisk": { ... }, "Ssd": { ... } },
  "families": [ { "id", "name", "vendor", "covers", "kinds", "models", "base"?, "status", "sources", "note"?, "roles"?, "attributes"? } ]
}
```

Một mục chỉ số (`attributes`):

| Trường | Ý nghĩa |
|---|---|
| `name` | Tên tiếng Việt |
| `text` | Giải thích ngắn; bỏ trống thì báo cáo dùng giải thích của thuật ngữ `term` |
| `term` | Khoá thuật ngữ trong báo cáo (ví dụ `power-on-hours`) |
| `format` | Cách đọc 6 byte giá trị thô (§4) |
| `unit` | Đơn vị của số đếm (`lần`, `sector`, `khối`…), hoặc tên phần số lớn với `errorsAndOps` |
| `status` | Mức tin cậy (§3.2) |
| `sources` | Khoá của các nguồn |
| `note` | Ghi chú thêm: khác biệt giữa các đời, điều cần lưu ý |

### 3.1 Thứ tự chồng lớp

Nghĩa của một chỉ số trên một ổ được ghép theo thứ tự, lớp sau thay các trường nó có:

1. `generic`: nghĩa chung;
2. `kinds[<loại ổ>]`: khác biệt của ổ cứng cơ hoặc SSD (NVMe không dùng bảng SMART ATA);
3. dòng ổ cơ sở (`base`), nếu có;
4. dòng ổ khớp với tên model.

Dòng ổ được chọn là **dòng đầu tiên** trong `families` mà loại ổ nằm trong `kinds` và một mẫu trong `models` (biểu thức chính quy, không phân biệt hoa thường) khớp với tên model. Vì vậy dòng cụ thể đứng trước dòng chung của cùng hãng (ví dụ Seagate BarraCuda trước Seagate). Mẫu phải khớp được cả tên model bị cắt còn 16 ký tự (ổ sau card SAS/RAID). Ổ chưa xác định được loại (không rõ HDD hay SSD) nhận loại của dòng ổ khớp với nó.

`roles` cho biết mỗi bộ đếm DonO theo dõi được đọc từ chỉ số nào, theo thứ tự ưu tiên; lớp sau thay cả danh sách. Danh sách rỗng nghĩa là dòng ổ đó không có bộ đếm này.

| Vai trò | Nghĩa chung | Ví dụ khác |
|---|---|---|
| `powerOnHours` | 09 | |
| `powerCycles` | 0C | |
| `reallocated`, `pending`, `offlineUncorrectable`, `reportedUncorrectable` | 05, C5, C6, BB | |
| `crcErrors` | C7 | Phison: C7 rồi DA |
| `powerLoss` | C0 (ổ cứng cơ); AE rồi C0 (SSD) | Ultrastar, Toshiba DT01: không có; Samsung: AE rồi EB; Crucial/Micron, SandForce: AE |
| `temperature` | C2 rồi BE | |

### 3.2 Mức tin cậy

| `status` | Hiển thị | Nghĩa |
|---|---|---|
| `vendor` | hãng công bố | Có trong tài liệu kỹ thuật của hãng |
| `observed` | đo trên ổ thật | Thấy được trên ổ thật cùng dòng; hãng không công bố |
| `common` | nghĩa chung | Theo smartmontools và Wikipedia; hãng không công bố riêng cho dòng ổ này |
| `unverified` | cần chú ý | Chưa phải dữ liệu chuẩn: suy luận, chỉ có một nguồn, hoặc hãng không công bố |
| (không có mục) | chưa có trong dữ liệu | Chỉ số không có trong bộ dữ liệu |

Trong báo cáo HTML, hai mức cuối có nhãn ngay cạnh tên chỉ số; mọi mức đều xem được khi rê chuột (kèm nguồn). Phần giải thích thuật ngữ có bảng nghĩa chung, bảng khác biệt theo từng dòng ổ và danh sách nguồn.

## 4. Định dạng giá trị thô

Mỗi cách đọc chỉ được dùng khi các byte khớp với nó; không khớp thì báo cáo để nguyên giá trị thô. Byte 0 là byte thấp nhất.

| `format` | Cách đọc |
|---|---|
| `count` | Số đếm kèm `unit`. Rộng hơn 32 bit thì chỉ lấy 4 byte thấp (phần cao là của hãng). |
| `hours` | 4 byte thấp là số giờ; 2 byte cao (nếu có) là bộ đếm phụ, ví dụ mili giây của Seagate và SandForce. |
| `minutes` | 4 byte thấp là số phút; DonO đổi ra giờ, kể cả cho bộ đếm `PowerOnHours`. |
| `temperature` | Byte 0 là nhiệt độ. Thêm thấp nhất / cao nhất khi có: byte 2 và 3, hoặc ba số 2 byte (lúc đọc, thấp nhất, cao nhất). |
| `temperatureMaxMin` | Như trên nhưng ba số 2 byte theo thứ tự lúc đọc, cao nhất, thấp nhất. |
| `errorsAndOps` | 2 byte cao là số lỗi, 4 byte thấp là số lần thao tác (`unit` đặt tên cho phần này). |
| `spinUp` | 2 byte thấp là thời gian quay lên, đơn vị tuỳ hãng. |
| `timeouts` | Ba bộ đếm 2 byte khi các byte cao khác 0; không thì là một số đếm. |
| `lba` | Số khối 512 byte; nhân ra dung lượng. |
| `gib` | Số GiB. |
| `mib32` | Số đơn vị 32 MiB. |
| `percentRemaining` | Phần trăm tuổi thọ còn lại (khi ≤ 100). |
| `percentUsed` | Phần trăm tuổi thọ đã dùng; còn lại = 100 − số đó (khi ≤ 100). |
| `maxAvg` | 2 byte thấp là số lần xoá của khối mòn nhất, 2 byte kế tiếp là số lần xoá trung bình. |
| `score` | Hãng không công bố cách ghi giá trị thô: chỉ xem cột điểm. |
| `vendor` | Cách ghi riêng của hãng; giá trị nhỏ thì hiện nguyên, lớn thì không giải mã. |

## 5. Kiểm tra chéo bộ đếm mất điện

Bộ đếm mất điện được dùng để cảnh báo (`PowerLossGrowing`), nên một giá trị sai thành cảnh báo sai. Dù bộ dữ liệu nói gì, `SmartProfile.PowerLoss` không dùng giá trị khi:

- ổ cứng cơ, chỉ số là C0, lớn hơn 0 và bằng đúng C1: ổ dùng C0 để đếm lần thu đầu đọc (`SameAsLoadCycles`). Không áp cho SSD, vì trên SSD Phison C1 là một bộ đếm mất điện khác và có thể trùng C0;
- giá trị lớn hơn số lần bật/tắt (`MoreThanPowerCycles`): mỗi lần mất điện đều kéo theo một lần bật lại.

Báo cáo ghi lý do ngay ở dòng của chỉ số. Nhờ kiểm tra này, một dòng ổ chưa có trong bộ dữ liệu nhưng ghi C0 giống HGST vẫn không gây cảnh báo sai.

## 6. Dòng ổ hiện có

| Dòng | Áp dụng cho | Mức tin cậy | Khác biệt chính |
|---|---|---|---|
| Seagate (ổ cứng cơ), BarraCuda, laptop, IronWolf/Exos/SkyHawk | `ST…` | nghĩa chung | 01, 07, C3 ghép số lỗi và số lần thao tác; 09, F0 có mili giây ở byte cao; BC ba bộ đếm |
| HGST / WD Ultrastar | `HUS7…`, `HUH7…`, `WUH7…`, `WUS7…` | đo trên ổ thật | C0 = C1, không có bộ đếm mất điện; 16 mức khí heli |
| Toshiba DT01 | `TOSHIBA DT01…` | đo trên ổ thật | C0 = C1 như HGST |
| Toshiba MG09–MG11, N300 | | nghĩa chung | 1B theo dõi đầu ghi MAMR |
| Toshiba MK laptop đời cũ | `MK…GSY`, `MK…76GSX` | nghĩa chung | 09 đếm phút |
| WD ổ cứng cơ | `WDC WD…` | hãng công bố | chỉ 01, 03, 05 là chỉ số báo trước hỏng |
| Synology HAT / SAT | | cần chú ý | hãng không công bố; đọc theo nghĩa chung |
| Hikvision | | cần chú ý | hãng không công bố; đọc theo nghĩa chung |
| Samsung SSD (SATA) | `Samsung SSD…`, `MZ7…` | nghĩa chung | mất điện ở AE hoặc EB; B1 số lần xoá ghi; F1 số khối 512 byte |
| Crucial / Micron (SATA) | MX, BX300/500, M5xx, M600, 1100, 1300 | hãng công bố | mất điện ở AE; CA tuổi thọ (thô là % đã dùng); C2 ba số 2 byte; F6–F8 |
| Phison (Kingston A400) | `KINGSTON SA400…` | nghĩa chung | C0 tắt không an toàn; C1 mất điện khi chưa ghi xong; DA lỗi CRC; F1 GiB |
| TEAM T253LE, KIOXIA EXCERIA SATA | | cần chú ý | đọc như Phison: suy từ bộ chỉ số của ổ, hoặc từ bộ điều khiển |
| Kingston SandForce | SV300, KC300, KC380, HyperX… | hãng công bố | mất điện ở AE; C2 thứ tự cao nhất rồi thấp nhất; F1, F2 theo GB |
| Kingston UV400 / UV500 | | nghĩa chung | mất điện ở AE; F1 GiB |
| Silicon Motion | KC600, Transcend, ADATA SU…, TEAM T253TD/X6 | nghĩa chung | A0–A9 số lần xoá và tuổi thọ; C0 và đơn vị F1 chưa chắc |
| Toshiba / OCZ SSD | TR150, Q300, Trion | nghĩa chung | A9 là số khối hỏng; C0 mất điện |
| WD / SanDisk SSD (SATA) | `WDS…`, `SanDisk SD…` | nghĩa chung | mất điện ở AE; E9, F1, F2 theo GiB |

Danh sách đầy đủ, với từng chỉ số và nguồn, nằm trong tệp dữ liệu và trong phần giải thích thuật ngữ của báo cáo HTML.

## 7. Việc còn lại

- **Tài liệu của Samsung chưa đọc hết.** Samsung có application note và white paper về SMART; các mục Samsung hiện theo smartmontools (mức "nghĩa chung").
- **Seagate không công bố bảng SMART cho người dùng.** Bản đặc tả lan truyền trên mạng không tải được; các mục Seagate theo smartmontools.
- **Synology, Hikvision, TEAM, KIOXIA không công bố bảng SMART.** Các dòng này ở mức "cần chú ý" cho tới khi có tài liệu hoặc đủ số đo.
- **Chưa có Intel, JMicron, ADATA đời mới, SSD NVMe dùng bảng ATA qua cầu USB.** Thêm khi có ổ để kiểm hoặc có tài liệu.
- **Đơn vị F1 của Silicon Motion chưa chắc** (32 MiB hay GiB tuỳ đời).
- **Chỉ có tiếng Việt.** Tên và giải thích cần thêm bản tiếng Anh khi báo cáo có tiếng Anh.

## 8. Thêm hoặc sửa một dòng ổ

1. Tìm tài liệu của hãng trước; không có thì smartmontools (`drivedb.h`), Wikipedia; cuối cùng là số đo trên ổ thật (ghi model và số liệu vào `note` hoặc vào nguồn `observed`).
2. Thêm nguồn vào `sources` nếu chưa có.
3. Thêm dòng ổ vào `families`, **trước** dòng chung của cùng hãng. Mẫu `models` phải khớp được tên model bị cắt còn 16 ký tự.
4. Chỉ ghi những chỉ số khác với nghĩa chung. Mỗi mục có `status` và `sources`; chỉ số mới (không có trong nghĩa chung) cần thêm `name` và `format`.
5. Bộ đếm đọc từ chỉ số khác thì sửa `roles`; dòng ổ không có bộ đếm đó thì để danh sách rỗng.
6. Thêm test vào `tests/DonO.Core.Tests/Disks/SmartCatalogTests.cs`: tên model nhận đúng dòng, và bộ đếm đọc đúng chỉ số.

## 9. Nguồn

| Khoá | Nguồn | Loại |
|---|---|---|
| `wikipedia` | [Wikipedia – S.M.A.R.T., mục "Known ATA S.M.A.R.T. attributes"](https://en.wikipedia.org/wiki/Self-Monitoring,_Analysis_and_Reporting_Technology) | tham khảo |
| `smartmontools` | [smartmontools – drivedb.h](https://github.com/smartmontools/smartmontools/blob/master/smartmontools/drivedb.h) | tham khảo |
| `wd-12163`, `wd-4192` | [WD Support a_id 12163](https://support-en.wd.com/app/answers/detail/a_id/12163), [a_id 4192](https://support-en.wd.com/app/answers/detail/a_id/4192) | hãng |
| `micron-tn-fd-22` | Micron TN-FD-22 Rev. E – Client SATA SSD SMART Attribute Reference | hãng |
| `kingston-mkp-306` | [Kingston MKP-306.2 – SMART Attribute Details (SandForce SF-2000)](https://media.kingston.com/support/downloads/mkp_306_smart_attribute.pdf) | hãng |
| `gist-he8` | [Bảng SMART của hai ổ HGST He8 HUH728080ALE600](https://gist.github.com/johnlettman/502f5972240cbc40324eb51467dca218) | số đo |
| `ccw-dt01` | [Computing Classics Wiki – TOSHIBA DT01ACA300](https://ccw.freosanstudios.com/w/index.php/TOSHIBA_DT01ACA300) (chỉ đọc được đoạn trích) | tham khảo |
| `techpowerup-exceria` | TechPowerUp SSD Database – KIOXIA EXCERIA SATA | tham khảo |
| `dono-observed` | Số đo DonO đọc trên ổ thật khi lập bảng (ghi theo model ở [DISK-HEALTH.md §9.2](DISK-HEALTH.md#92-số-đo-trên-ổ-thật)) | số đo |

Ngoài bảng SMART ATA, phần NVMe dùng ghi chú về `Power On Hours` của chuẩn NVMe và của Kingston (tài liệu NVMe SMART/Health MKP-521.8, KC1000 MKP-521.7), cùng ghi chú của Micron TN-FD-22 về giờ chạy của SSD SATA ở chế độ tiết kiệm điện.

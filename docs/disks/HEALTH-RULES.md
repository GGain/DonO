# Dọn Ổ — Bộ rule xếp mức tình trạng ổ (HEALTH-RULES.md)

> Bộ rule của DonO để xếp mức một ổ đĩa: DonO xét gì, xếp mức nào, vì sao, và cơ chế để điều kiện, ngưỡng, mức nằm trong file thay vì trong mã.
> File rule: [`src/DonO.Core/Disks/disk-rules.json`](../../src/DonO.Core/Disks/disk-rules.json).
> Số đo lấy từ đâu: [DISK-HEALTH.md](DISK-HEALTH.md). Nghĩa của từng chỉ số: [SMART-ATTRIBUTES.md](SMART-ATTRIBUTES.md). Yêu cầu: [REQUIREMENTS FR-26](../REQUIREMENTS.md).
>
> **Trạng thái: đã có thiết kế và file rule, mã chưa làm.** Cho tới khi có mã, DonO vẫn xếp mức theo quy tắc viết trong mã ở [DISK-HEALTH.md §5](DISK-HEALTH.md#5-quy-tắc-cảnh-báo). Khác biệt giữa hai bên: §8.1.

---

## 1. Mức của DonO nói gì và không nói gì

> **Mức là ý kiến của DonO, không phải kết luận ổ sẽ hỏng.** DonO nhìn các dấu hiệu đọc được rồi đưa ra đánh giá của mình. Ổ ở mức Nguy hiểm vẫn có thể chạy tiếp nhiều năm. Ổ ở mức Tốt vẫn có thể hỏng ngay ngày mai. Dữ liệu quan trọng luôn cần có bản sao lưu, dù ổ ở mức nào.

- **Ai quyết định mức:** DonO. Điều kiện, ngưỡng và mức trong file rule do DonO chọn, mỗi rule ghi lý do của DonO (`reason`).
- **Số liệu của Backblaze, Google, EMC và các nghiên cứu khác chỉ để tham khảo.** Chúng giúp DonO thấy dấu hiệu nào đáng lo hơn dấu hiệu nào. Chúng không quyết định mức, và không phải dự báo cho ổ của người dùng (§10).
- **Mức để làm gì:** nhắc người dùng xem lại và sao lưu đúng lúc. Mức không thay cho việc kiểm tra của hãng hay thợ.

Câu chữ ở mọi nơi (CLI, app, báo cáo) phải giữ đúng ý trên:

| Viết | Không viết |
|---|---|
| "DonO xếp ổ này ở mức Nguy hiểm vì có 3 sector không đọc được." | "Ổ này sắp hỏng." |
| "Nên sao lưu ngay sang ổ khác." | "Ổ này có 22 % khả năng hỏng trong 60 ngày." |
| "DonO không thấy dấu hiệu nào trong những thứ đã kiểm tra." | "Ổ hoàn toàn khoẻ mạnh." |
| "Ổ tự báo sắp hỏng." (nói rõ là ổ báo) | "Ổ chắc chắn hỏng." |

Câu trong `statement` của file rule luôn hiện cạnh phần kết luận của báo cáo, màn hình Ổ đĩa và CLI.

## 2. DonO dựa vào đâu để đặt mức

Bảy nguyên tắc dưới đây là cách DonO suy luận. Rule mới cũng phải theo các nguyên tắc này.

1. **Dữ liệu đã bị ảnh hưởng thì Nguy hiểm.** Đã mất dữ liệu khi ghi, hoặc đang có chỗ không đọc được, thì không cần bàn tới nguy cơ nữa.
2. **Ổ tự báo thì tin ổ.** Hãng hiểu ổ của mình hơn DonO.
3. **Một dấu hiệu lẻ trên mặt đĩa thì Cần theo dõi.** Ổ có sẵn phần dự phòng để xử lý vài chỗ hỏng.
4. **Nhiều thì nặng hơn ít.** Nhiều chỗ hỏng, hoặc nhiều loại dấu hiệu cùng lúc, thì lên Nguy hiểm.
5. **Đang tăng thì đáng chú ý hơn đứng yên.** Lỗi cũ không thêm có thể chỉ là chuyện đã qua.
6. **Có thể do thứ khác thì không quá Cần theo dõi,** trừ khi đã mất dữ liệu (nguyên tắc 1). Cáp, nguồn, nhiệt độ sửa được mà không phải thay ổ.
7. **Không có số liệu thì nói Chưa rõ.** Không được suy ra là Tốt.

Khi phân vân giữa hai mức, DonO cân hai cái giá: báo thừa tốn một lần sao lưu, báo muộn có thể mất dữ liệu. Nhưng Nguy hiểm chỉ dành cho dấu hiệu mạnh, vì cảnh báo dày quá thì người dùng sẽ bỏ qua.

## 3. Các mức

<!-- bảng:mức -->

| Mức | `id` | Nghĩa | Nên làm |
|---|---|---|---|
| **Tốt** | `good` | DonO không thấy dấu hiệu nào trong những thứ đã kiểm tra. | Sao lưu như thường lệ. |
| **Lưu ý** | `note` | Có điều bất thường, DonO chưa coi là vấn đề. | Xem lại sau một tháng. |
| **Cần theo dõi** | `watch` | Có dấu hiệu mà DonO cho là đáng lo. Ổ vẫn có thể chạy tốt lâu dài. | Bảo đảm có bản sao lưu ở ổ khác và kiểm tra lại hằng tuần. |
| **Nguy hiểm** | `critical` | Dấu hiệu mạnh, hoặc dữ liệu đã bị ảnh hưởng. DonO khuyên không tin ổ này để giữ bản duy nhất. Ổ chưa chắc sẽ hỏng. | Sao lưu ngay sang ổ khác, rồi cân nhắc thay ổ. |
| **Chưa rõ** | `unknown` | Không đọc được số liệu của ổ nên DonO không đánh giá. | Chạy lại với quyền admin, hoặc nối ổ trực tiếp vào máy. |

<!-- /bảng:mức -->

- Mức của ổ là mức nặng nhất trong các rule khớp. Thứ tự từ nhẹ tới nặng: Tốt, Lưu ý, Chưa rõ, Cần theo dõi, Nguy hiểm.
- **Chưa rõ** không do rule nào cho. Ổ nhận mức này khi không đọc được SMART, lịch sử cũng không có lần đọc nào trong `staleAfterDays` ngày, và không có rule nào khớp ở mức Cần theo dõi trở lên.

## 4. Bộ rule của DonO

Các bảng trong mục này được sinh từ `disk-rules.json`. Đổi file thì sinh lại bảng (§9). "Tăng" là so với lần đọc cuối cùng trước cửa sổ 30 ngày (§5.3).

Chỉ số ghi theo ID của SMART: `05` sector đã thay (ở SSD là khối nhớ đã thay), `BB` lỗi không sửa được, `BC` lệnh quá thời gian, `C5` sector chờ kiểm tra lại, `C6` sector không đọc được, `C7` lỗi truyền dữ liệu (CRC).

### 4.1 Ổ cứng

<!-- bảng:ổ cứng -->

| Điều kiện | Mức | Lý do của DonO | Rule |
|---|---|---|---|
| Từ **2** trong 5 chỉ số 05, BB, BC, C5, C6 có giá trị ≥ 1 | **Nguy hiểm** | Một dấu hiệu lẻ có thể là chuyện nhỏ. Nhiều dấu hiệu cùng lúc thì DonO không coi là trùng hợp. | `hdd.signals.two` |
| 05 ≥ 41 | **Nguy hiểm** | Hỏng ở nhiều chỗ, không còn là một vết lẻ. DonO chọn báo sớm: báo thừa chỉ tốn một lần sao lưu, báo muộn có thể mất dữ liệu. | `hdd.reallocated.many` |
| C6 ≥ 1 | **Nguy hiểm** | Ổ đã quét lại mà vẫn không đọc được. Dữ liệu ở đó có thể đã mất. | `hdd.offline.present` |
| BB ≥ 20 | **Nguy hiểm** | Lặp lại nhiều lần thì không còn là một lỗi lẻ. | `hdd.uncorrectable.many` |
| BB hoặc C6 **tăng** ≥ 1 | **Nguy hiểm** | Việc không đọc được dữ liệu đang xảy ra, không chỉ là nguy cơ. | `hdd.unreadable.growing` |
| 05 **tăng** ≥ 1 | Cần theo dõi | Mặt đĩa vừa có chỗ hỏng mới. Ổ đã thay được chỗ đó nên dữ liệu chưa chắc bị ảnh hưởng. | `hdd.reallocated.growing` |
| 05 ≥ 1 | Cần theo dõi | Mặt đĩa từng có chỗ hỏng. Ổ còn dự phòng để thay, nên DonO chỉ khuyên theo dõi. | `hdd.reallocated.present` |
| C5 ≥ 1 | Cần theo dõi | Sector có thể đọc lại được sau khi ghi đè, nên DonO chưa coi là dữ liệu đã mất. | `hdd.pending.present` |
| BB ≥ 1 | Cần theo dõi | Đã từng có lúc không đọc được dữ liệu. DonO chưa thấy lỗi thêm gần đây. | `hdd.uncorrectable.present` |
| Nhiệt độ ≥ 60 °C | Cần theo dõi | Nhiệt là chuyện sửa được. Giảm nhiệt trước rồi mới xét tới ổ. | `hdd.temperature.over` |
| BC ≥ 1 | Lưu ý | Hay đi kèm mất điện hoặc cáp kém, và nhiều ổ tốt cũng có. Đứng một mình thì DonO chỉ nhắc. | `hdd.timeouts.present` |
| Nhiệt độ ≥ 55 °C | Lưu ý | Gần ngưỡng trên. Nên xem lại quạt và chỗ đặt ổ. | `hdd.temperature.high` |

<!-- /bảng:ổ cứng -->

### 4.2 SSD và NVMe

<!-- bảng:ssd -->

| Điều kiện | Mức | Lý do của DonO | Rule |
|---|---|---|---|
| NVMe Critical Warning ≠ 0 | **Nguy hiểm** | Chính ổ báo: hết khối dự phòng, quá nóng, giảm độ tin cậy, chỉ còn đọc được, hoặc hỏng phần giữ dữ liệu khi mất điện. | `ssd.critical-warning` |
| NVMe Media Errors hoặc BB hoặc C6 **tăng** ≥ 1 | **Nguy hiểm** | Việc không đọc được dữ liệu đang xảy ra, và lỗi loại này hay lặp lại. | `ssd.data-errors.growing` |
| NVMe Media Errors, BB, C6 hoặc C5 ≥ 1 | Cần theo dõi | DonO chưa thấy lỗi thêm gần đây. Nhiều SSD có một lỗi như vậy mà vẫn chạy bình thường. | `ssd.data-errors.present` |
| 05 ≥ 2 | Cần theo dõi | Từ khối thứ hai, DonO coi là có thể còn tiếp, nên khuyên theo dõi. | `ssd.bad-blocks.two` |
| Hao mòn ≥ 100 % | Cần theo dõi | Ổ đã ra ngoài mức hãng bảo đảm, dù nhiều ổ vẫn chạy tiếp được lâu. | `ssd.wear.over` |
| Nhiệt độ ≥ 80 °C | Cần theo dõi | Nhiệt là chuyện sửa được. Giảm nhiệt trước rồi mới xét tới ổ. | `ssd.temperature.over` |
| 05 ≥ 1 | Lưu ý | Một khối hỏng là chuyện thường gặp ở SSD. | `ssd.bad-blocks.present` |
| Hao mòn ≥ 90 % | Lưu ý | Nhắc trước để kịp tính việc thay ổ. | `ssd.wear.high` |
| Nhiệt độ ≥ 70 °C | Lưu ý | Gần ngưỡng trên. SSD chịu nóng tốt hơn ổ cứng nên ngưỡng cao hơn. | `ssd.temperature.high` |

<!-- /bảng:ssd -->

### 4.3 Mọi loại ổ

<!-- bảng:mọi ổ -->

| Điều kiện | Mức | Lý do của DonO | Rule |
|---|---|---|---|
| Ổ tự báo sắp hỏng | **Nguy hiểm** | Chính ổ đưa ra kết luận này. DonO không có lý do để đánh giá nhẹ hơn. | `device.predicts-failure` |
| Chỉ số chạm ngưỡng của hãng ≥ 1 | **Nguy hiểm** | Ổ bị so với ngưỡng do chính hãng đặt, không phải ngưỡng của DonO. | `device.attribute-failing` |
| Mất kết nối khi đang chạy ≥ 1 lần | **Nguy hiểm** | Dữ liệu đang ghi dở lúc đó bị mất, dù nguyên nhân là ổ, dây hay nguồn. | `events.disconnected` |
| Mất dữ liệu khi ghi (Ntfs 50, 141) ≥ 1 lần | **Nguy hiểm** | Windows đã bỏ phần dữ liệu không ghi được. | `events.data-lost` |
| `disk` 7 hoặc `disk` 154 ≥ 1 | **Nguy hiểm** | Có phần của ổ không đọc hoặc không ghi được. | `events.hardware-error` |
| `disk` 11, `disk` 15, `disk` 51 hoặc `disk` 153 ≥ 1 | Cần theo dõi | Có thể do ổ, cáp hoặc card. Dữ liệu chưa mất nhưng cần tìm nguyên nhân. | `events.io-trouble` |
| Lỗi cấu trúc NTFS (55, 130, 131, 137, 140) ≥ 1 lần | Cần theo dõi | Cũng xảy ra khi máy tắt đột ngột, nên chưa đủ để nói là do ổ. | `events.file-system` |
| C7 **tăng** ≥ 1 | Cần theo dõi | Thường do cáp hoặc đầu nối. Sửa được, nhưng để lâu có thể gây lỗi ghi. | `link.crc.growing` |
| Tự tắt bật ≥ 2 lần | Cần theo dõi | Thường do dây nguồn hoặc đầu cắm. Một lần lệch có thể do thời điểm đọc, nên DonO tính từ 2. | `power.cycled-alone` |
| Có thể tự mất điện lúc khởi động lại ≥ 2 lần | Cần theo dõi | Cùng một máy thì lần khởi động lại nào cũng phải giống nhau. Lúc có lúc không thì đáng nghi. | `power.cycled-at-restart` |
| Mất điện đột ngột riêng ổ ≥ 2 lần | Cần theo dõi | Đã trừ số lần cả máy tắt đột ngột, nên phần còn lại là của riêng ổ. | `power.lost-alone` |
| C7 ≥ 1 | Lưu ý | Bộ đếm không về 0 kể cả khi đã thay cáp, nên lỗi cũ chỉ để biết. | `link.crc.present` |

<!-- /bảng:mọi ổ -->

### 4.4 Toàn máy

Không tính vào mức của ổ nào, chỉ hiện ở phần chung của báo cáo.

<!-- bảng:máy -->

| Điều kiện | Mức | Lý do của DonO | Rule |
|---|---|---|---|
| Card đặt lại kết nối (Miniport 129) ≥ 1 lần | Cần theo dõi | Mọi ổ trên card đó phải đứng chờ, nên cần tìm nguyên nhân. | `machine.controller-resets` |
| Máy tắt đột ngột (Kernel-Power 41) ≥ 2 lần | Cần theo dõi | Một lần là chuyện thường. Lặp lại thì ổ nào cũng có thể mất dữ liệu đang ghi. | `machine.unexpected-shutdowns` |
| Lỗi của ổ không còn trong máy ≥ 1 lần | Cần theo dõi | Có ổ từng báo lỗi rồi biến mất. Người dùng cần biết đó là ổ nào. | `machine.unknown-disk-errors` |

<!-- /bảng:máy -->

Nhóm ổ Storage Spaces không nằm trong file rule: mức của nhóm và của ổ ảo tính từ cấu trúc nhóm (số bản sao, số ổ còn lại, chỗ để dựng lại), không từ một ngưỡng ([DISK-HEALTH.md §10.3](DISK-HEALTH.md#103-quy-tắc)). Phần đó chỉ đổi tên mức (§8.2).

## 5. File rule

### 5.1 Cấu trúc

```json
{
  "statement": "Mức này là đánh giá của DonO từ những dấu hiệu đọc được. …",
  "version": 1,
  "defaults":  { "days": 30, "staleAfterDays": 30 },
  "levels":    { "watch": { "name": "Cần theo dõi", "meaning": "…", "action": "…" } },
  "rules":     [ { … } ],
  "reference": { … },
  "sources":   { "google-2007": { "title": "…", "url": "…" } }
}
```

`statement`, `defaults`, `levels` và `rules` là phần DonO dùng để xếp mức. `reference` và `sources` chỉ để đối chiếu; bỏ hai phần này thì mức không đổi.

Một rule, đọc là "05 tăng thêm từ 1 trong 30 ngày thì Cần theo dõi":

```json
{
  "id": "hdd.reallocated.growing",
  "topic": "reallocated",
  "kinds": ["HardDisk", "Unknown"],
  "when": { "metric": "reallocated", "increase": { "atLeast": 1 } },
  "level": "watch",
  "sign": "risk",
  "title": "Sector hỏng đã thay tăng thêm {increase} trong {days} ngày, hiện là {value}",
  "reason": "Mặt đĩa vừa có chỗ hỏng mới. Ổ đã thay được chỗ đó nên dữ liệu chưa chắc bị ảnh hưởng.",
  "references": [ { "source": "google-2007", "ratio": 14, "where": "mục Reallocation Counts" } ]
}
```

| Trường | Bắt buộc | Ý nghĩa |
|---|---|---|
| `id` | có | Tên cố định, không đổi khi sửa ngưỡng. Báo cáo và file của người dùng dựa vào tên này. |
| `topic` | có | Chủ đề. Nhiều rule cùng chủ đề khớp thì chỉ hiện rule nặng nhất; cùng mức thì hiện rule đứng trước trong file. |
| `when` | có | Điều kiện (§5.3). |
| `level` | có | Mức DonO chọn: `note`, `watch` hoặc `critical`. |
| `title` | có | Câu hiện cho người dùng. Thay được `{value}`, `{increase}`, `{count}`, `{days}`. |
| `reason` | có | Vì sao DonO chọn mức này, bằng lời của người không rành kỹ thuật. |
| `sign` | không | Loại dấu hiệu: `risk` (nguy cơ, mặc định), `reported` (ổ tự báo), `happened` (đã xảy ra). Dùng để chọn cách nói: nguy cơ thì nói "có thể", đã xảy ra thì nói thẳng. |
| `kinds` | không | Loại ổ áp dụng: `HardDisk`, `Ssd`, `Nvme`, `Virtual`, `Unknown`. Bỏ trống là mọi loại. |
| `scope` | không | `machine` cho rule của cả máy. |
| `days` | không | Cửa sổ riêng của rule, thay cho `defaults.days`. |
| `references` | không | Số liệu tham khảo và chỗ lấy số trong nguồn (§10.2). Không ảnh hưởng tới mức. |
| `enabled` | không | `false` là tắt rule. |

### 5.2 Số đo dùng được

Danh sách cố định trong mã (§6.4). Rule nhắc tới tên khác thì file không hợp lệ.

| Nhóm | Tên | So sánh được |
|---|---|---|
| Bộ đếm của ổ | `reallocated` (05), `pending` (C5), `offlineUncorrectable` (C6), `reportedUncorrectable` (BB), `commandTimeouts` (BC), `crcErrors` (C7), `mediaErrors` và `percentageUsed` (NVMe) | `value`, `increase` |
| Số đọc lúc này | `temperature`, `predictsFailure`, `attributesFailing`, `nvmeCriticalWarning` | `value` |
| Sự kiện của ổ trong cửa sổ | `disconnects`, `dataLost`, `badBlocks` (`disk` 7), `hardwareFailures` (154), `controllerErrors` (11), `notReady` (15), `pagingErrors` (51), `retries` (153), `fileSystemDamaged`, `powerCyclesAlone`, `powerCyclesAtRestart`, `powerLossAlone` | `count` |
| Sự kiện của máy trong cửa sổ | `controllerResets`, `unexpectedShutdowns`, `unknownDiskErrors` | `count` |

- Chỉ số nằm ở ID nào là việc của bộ dữ liệu SMART theo hãng (`roles`, [SMART-ATTRIBUTES.md §3.1](SMART-ATTRIBUTES.md#31-thứ-tự-chồng-lớp)); rule chỉ dùng tên chung.
- `commandTimeouts` là số đo mới. Với ổ ghi ba bộ đếm 2 byte (định dạng `timeouts`), giá trị là số lớn nhất trong ba số.
- Cách tính ba số đo về nguồn điện vẫn như [DISK-HEALTH.md §5.3](DISK-HEALTH.md#53-ổ-tự-tắt-bật-cách-tính). `powerCyclesAtRestart` bằng 0 khi lần khởi động lại nào cũng ngắt điện ổ.

### 5.3 Điều kiện

| Dạng | Ví dụ | Đúng khi |
|---|---|---|
| Giá trị | `{ "metric": "reallocated", "value": { "atLeast": 41 } }` | Giá trị mới nhất ≥ 41 |
| Mức tăng | `{ "metric": "reallocated", "increase": { "atLeast": 1 } }` | Tăng ≥ 1 trong cửa sổ |
| Số lần | `{ "metric": "disconnects", "count": { "atLeast": 1 } }` | Có ≥ 1 sự kiện trong cửa sổ |
| Một trong | `{ "any": [ …, … ] }` | Có ít nhất một điều kiện con đúng |
| Tất cả | `{ "all": [ …, … ] }` | Mọi điều kiện con đúng |
| Đếm chỉ số | `{ "countOf": ["reallocated", "pending", …], "value": { "atLeast": 1 }, "atLeast": 2 }` | Từ 2 chỉ số trong danh sách có giá trị ≥ 1 |

`any` và `all` lồng nhau được, nên kết hợp được nhiều chỉ số, ví dụ "05 ≥ 10 **và** (C7 đang tăng **hoặc** nóng từ 50 °C)":

```json
"when": { "all": [
  { "metric": "reallocated", "value": { "atLeast": 10 } },
  { "any": [
    { "metric": "crcErrors",   "increase": { "atLeast": 1 } },
    { "metric": "temperature", "value":    { "atLeast": 50 } } ] } ] }
```

- **Mức tăng** là giá trị mới nhất trừ giá trị ở lần đọc cuối cùng trước cửa sổ; không có thì lấy lần đọc đầu tiên trong cửa sổ. Câu hiển thị ghi ngày của lần đọc làm mốc.
- **Cửa sổ do file rule quy định**, không theo `--days`. `--days` chỉ đổi khoảng sự kiện được hiển thị. Nếu không, cùng một ổ sẽ đổi mức khi người dùng xem khoảng dài hơn. DonO đọc nhật ký theo khoảng dài hơn trong hai khoảng.

### 5.4 Khi nào file không hợp lệ

File gốc được test kiểm tra lúc build; file của người dùng được kiểm tra mỗi lần nạp.

- Có trường lạ (gõ sai tên), trùng `id`, hoặc thiếu trường bắt buộc, kể cả `reason`.
- Số đo, loại ổ, mức hay nguồn không có trong danh sách; so sánh không hợp với loại số đo (ví dụ `increase` cho `disconnects`).
- Một điều kiện có nhiều hơn một dạng cùng lúc (ví dụ vừa `metric` vừa `any`).
- Ngưỡng nhỏ hơn 1, vì điều kiện sẽ luôn đúng.
- Rule cho mức `good` hoặc `unknown`: hai mức này là kết quả khi không có rule nào khớp.
- Rule mới trong file của người dùng mà `id` không có tiền tố `local.`

## 6. Cơ chế: từ file JSON tới mức của ổ

Đoạn mã trong mục này là bản phác để thấy cách làm, chưa nằm trong `src/`.

### 6.1 Ý chính

File JSON không chứa mã. Nó chỉ ghi **tên** của những thứ DonO đã biết làm:

- Tên dạng điều kiện (`value`, `increase`, `count`, `any`, `all`, `countOf`) ứng với một kiểu trong C#, mỗi kiểu biết tự xét mình.
- Tên số đo (`reallocated`, `disconnects`…) ứng với một hàm viết sẵn, biết lấy con số đó từ dữ liệu của ổ.

Đọc file là đổi các tên đó thành đối tượng, một lần khi khởi động. Xét một ổ là hỏi từng đối tượng "điều kiện có đúng với ổ này không". Vì vậy đổi ngưỡng, đổi mức hay ghép điều kiện chỉ cần sửa file; chỉ khi cần một số đo chưa có thì mới phải viết mã (§6.7).

Sơ đồ cho thấy các bước. Bước 1 đến 3 chạy một lần khi nạp file, bước 4 và 5 chạy cho từng ổ.

```mermaid
flowchart TD
    base["File gốc<br/>nhúng trong DonO"] --> read["1. Đọc JSON<br/>thành RuleDto"]
    own["File của người dùng<br/>(nếu có, §7)"] --> read
    read --> merge["2. Ghép theo id"]
    merge --> build["3. Kiểm tra và dựng<br/>cây điều kiện"]
    build -- "Lỗi ở file của người dùng" --> fallback["Chỉ dùng file gốc,<br/>báo lỗi trong báo cáo"]
    build -- "Hợp lệ" --> rules["Danh sách DiskRule"]
    fallback --> rules
    facts["Số liệu của một ổ:<br/>SMART, lịch sử, nhật ký Windows"] --> test["4. Xét từng rule<br/>đúng loại ổ"]
    rules --> test
    test --> level["5. Lấy mức nặng nhất,<br/>mỗi chủ đề hiện một rule"]
```

### 6.2 Bước 1 và 2: đọc và ghép

`System.Text.Json` (có sẵn trong .NET) đổi chữ trong file thành các đối tượng giữ nguyên hình dạng của JSON (DTO). Mọi trường đều có thể trống, để biết trường nào người viết đã ghi.

```csharp
sealed record ConditionDto
{
    public string? Metric { get; init; }
    public LimitDto? Value { get; init; }
    public LimitDto? Increase { get; init; }
    public LimitDto? Count { get; init; }
    public List<ConditionDto>? Any { get; init; }      // chứa chính kiểu này, nên lồng được
    public List<ConditionDto>? All { get; init; }
    public List<string>? CountOf { get; init; }
    public int? AtLeast { get; init; }
}

static readonly JsonSerializerOptions Json = new()
{
    PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
    UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,   // gõ "atleast" thay vì "atLeast" là lỗi
};

var file = JsonSerializer.Deserialize<RuleFileDto>(json, Json);
```

`Disallow` là chỗ quan trọng: nếu bỏ qua trường lạ thì một lỗi gõ sẽ làm rule lặng lẽ không bao giờ khớp.

Ghép file của người dùng cũng làm ở dạng DTO: tìm rule cùng `id`, trường nào người dùng có ghi thì thay (`When = change.When ?? rule.When`).

### 6.3 Bước 3: dựng cây điều kiện

Mỗi khối JSON trong `when` thành một nút. Nút nào cũng trả lời một câu hỏi: điều kiện có đúng với ổ này không.

```csharp
abstract record DiskCondition
{
    public abstract bool? Test(DiskFacts facts, int days);   // true, false, hoặc null là không biết
}
```

| JSON | Nút | `Test` làm gì |
|---|---|---|
| `metric` + `value` / `increase` / `count` | `Comparison` | Lấy con số rồi so với `atLeast` |
| `any` | `AnyOf` | Hỏi các nút con; có một nút đúng là đúng |
| `all` | `AllOf` | Hỏi các nút con; có một nút sai là sai |
| `countOf` | `CountOf` | Đếm số nút con đúng, so với `atLeast` |

Một hàm đổi DTO thành nút. Gặp `any` hay `all` thì hàm gọi lại chính nó cho từng phần tử, nên lồng bao nhiêu tầng cũng được:

```csharp
static DiskCondition ToCondition(ConditionDto c, string id)
{
    object?[] forms = [c.Metric, c.Any, c.All, c.CountOf];
    if (forms.Count(f => f is not null) != 1)
        throw new InvalidDataException($"{id}: mỗi điều kiện phải là đúng một trong metric, any, all, countOf.");

    return c switch
    {
        { Any: { Count: > 0 } any } => new AnyOf([.. any.Select(x => ToCondition(x, id))]),
        { All: { Count: > 0 } all } => new AllOf([.. all.Select(x => ToCondition(x, id))]),
        { CountOf: { } names, AtLeast: { } least } => new CountOf([.. names.Select(n => ToComparison(n, c, id))], least),
        { Metric: { } name } => ToComparison(name, c, id),
        _ => throw new InvalidDataException($"{id}: điều kiện rỗng hoặc thiếu atLeast."),
    };
}
```

Mọi kiểm tra ở §5.4 nằm trong bước này, và câu lỗi luôn nêu `id` của rule. Sau bước này không còn chữ nào phải tra cứu: cây chỉ gồm các nút đã kiểm tra.

### 6.4 Danh mục số đo

Đây là chỗ nối tên trong file với dữ liệu thật. Mỗi số đo khai báo một dòng: tên, cách so sánh được phép, và hàm lấy con số.

```csharp
sealed record DiskMetric(string Name, IReadOnlyList<Compare> Allowed, Func<DiskFacts, Compare, int, long?> Read)
{
    public static readonly IReadOnlyDictionary<string, DiskMetric> All = new[]
    {
        Counter("reallocated", c => c.Reallocated),          // value, increase
        Counter("pending", c => c.Pending),
        Reading("temperature", c => c.TemperatureC),         // value
        Event("disconnects", StorageEventKind.SurpriseRemoval),   // count
        // …
    }.ToDictionary(m => m.Name);
}
```

`Counter`, `Reading` và `Event` là ba cách lấy số dùng chung:

| Cách | Lấy số thế nào |
|---|---|
| `value` | Lần đọc mới nhất có chỉ số đó |
| `increase` | Lần đọc mới nhất trừ lần đọc mốc (§5.3); chưa đủ hai lần đọc thì không biết |
| `count` | Đếm sự kiện cùng loại trong `days` ngày gần nhất |

`DiskFacts` gom mọi thứ đã biết về một ổ: loại ổ, các lần đọc theo thời gian (lịch sử và lần đọc này), và các sự kiện đã gán cho ổ. Phần đọc thiết bị, đọc nhật ký và gán sự kiện của `DiskHealthAnalyzer` được giữ nguyên; chỉ phần so ngưỡng chuyển sang rule.

### 6.5 Bước 4: xét điều kiện khi có số không biết

Ổ không có chỉ số đó, hoặc chưa có lịch sử, thì câu trả lời là "không biết", khác với "bằng 0". Nếu coi là 0 thì DonO sẽ nói ổ không có vấn đề trong khi chưa xem được.

| | Có một nút đúng | Có một nút sai | Còn lại |
|---|---|---|---|
| `any` | đúng | xét tiếp các nút khác | có nút không biết thì không biết, không thì sai |
| `all` | xét tiếp các nút khác | sai | có nút không biết thì không biết, không thì đúng |

`countOf` đúng khi đã đủ số nút đúng, dù còn nút không biết. Rule chỉ khớp khi câu trả lời chắc chắn là đúng.

### 6.6 Bước 5: ra mức

```csharp
var matched = rules.Where(r => r.AppliesTo(facts.Kind) && r.When.Test(facts, r.Days) == true).ToList();
var level = matched.Select(r => r.Level).DefaultIfEmpty(HealthLevel.Good).Max();
if (!facts.HasRecentReading && level < HealthLevel.Unknown)
    level = HealthLevel.Unknown;
var shown = matched.GroupBy(r => r.Topic).Select(g => g.MaxBy(r => r.Level));
```

Lấy mức nặng nhất nên thứ tự rule trong file không làm đổi mức. Thứ tự chỉ dùng để chọn câu hiển thị khi hai rule cùng chủ đề và cùng mức.

**Ví dụ từ đầu tới cuối.** Ổ cứng có 05 là 2 vào 40 ngày trước, nay là 5; BC là 1 từ trước tới nay; các chỉ số khác bằng 0.

| Rule | Điều kiện | Con số lấy được | Kết quả | Mức |
|---|---|---|---|---|
| `hdd.reallocated.growing` | 05 tăng ≥ 1 | 5 − 2 = 3 | đúng | Cần theo dõi |
| `hdd.reallocated.present` | 05 ≥ 1 | 5 | đúng | Cần theo dõi |
| `hdd.reallocated.many` | 05 ≥ 41 | 5 | sai | |
| `hdd.timeouts.present` | BC ≥ 1 | 1 | đúng | Lưu ý |
| `hdd.signals.two` | từ 2 trong 5 chỉ số ≥ 1 | 2 (05 và BC) | đúng | **Nguy hiểm** |

- Mức của ổ là Nguy hiểm, vì `hdd.signals.two` nặng nhất.
- Ba rule được hiện: `hdd.signals.two`, `hdd.reallocated.growing`, `hdd.timeouts.present`. Rule `hdd.reallocated.present` cùng chủ đề và cùng mức với `growing` nhưng đứng sau, nên không hiện lại.
- `title` của `growing` thay chỗ trống thành: "Sector hỏng đã thay tăng thêm 3 trong 30 ngày, hiện là 5".

### 6.7 Việc gì sửa file là đủ, việc gì phải viết mã

| Muốn | Sửa file | Viết mã |
|---|---|---|
| Đổi ngưỡng, đổi mức, đổi câu chữ, tắt rule | có | |
| Rule mới từ các số đo đã có, kể cả kết hợp nhiều chỉ số | có | |
| Cửa sổ 7 hay 90 ngày cho một rule | có (`days`) | |
| Xét một chỉ số DonO chưa đọc | có (thêm rule) | thêm một dòng vào danh mục số đo, và phần đọc chỉ số đó |
| Cách so sánh mới, ví dụ "tăng gấp đôi" | có (thêm rule) | thêm một kiểu so sánh |
| Thêm một mức thứ sáu | | màu, biểu tượng và thứ tự mức nằm trong mã |

## 7. Đổi ngưỡng, đổi mức, thêm rule

### 7.1 Trên một máy

Tạo `%LOCALAPPDATA%\DonO\disks\disk-rules.json`, chỉ ghi phần cần đổi. Ví dụ đủ ba việc:

```json
{
  "rules": [
    { "id": "hdd.reallocated.many",
      "when": { "metric": "reallocated", "value": { "atLeast": 60 } } },

    { "id": "local.reallocated.fast", "topic": "reallocated", "kinds": ["HardDisk"], "level": "critical",
      "when": { "metric": "reallocated", "increase": { "atLeast": 10 } },
      "title": "Sector hỏng tăng nhanh: thêm {increase} trong {days} ngày",
      "reason": "Muốn được báo sớm hơn mốc 41." },

    { "id": "link.crc.present", "enabled": false }
  ]
}
```

- Rule đầu đổi ngưỡng *x* của một rule có sẵn. Muốn đổi mức *y* thì ghi thêm `"level"`.
- Rule thứ hai là rule mới "05 tăng thêm 10 thì Nguy hiểm".
- Rule thứ ba tắt một rule.

Cách ghép:

- Cùng `id` thì trường nào có trong file của người dùng sẽ thay cả trường đó của file gốc; trường không ghi thì giữ nguyên. `when` được thay nguyên khối.
- Đổi `when` hoặc `level` mà không ghi `reason` mới thì báo cáo ghi lý do là "Người dùng tự đặt.", vì lý do cũ của DonO không còn đúng với rule đã đổi.
- `defaults` và `levels` cũng ghép theo từng trường.
- Thử trước mà không cài: `dono-cli disks --rules <file>`. File sai thì lệnh dừng và in từng lỗi.
- Báo cáo luôn nói khi đang dùng rule đã đổi: đường dẫn file, rule nào bị đổi, thêm hay tắt. Người nhận báo cáo cần biết mức trong đó không theo bộ rule gốc của DonO.

Lịch sử chỉ lưu số đo, không lưu mức. Đổi rule rồi chạy lại là mức được tính lại ngay từ lịch sử đã có.

### 7.2 Cho mọi người dùng

1. Sửa `src/DonO.Core/Disks/disk-rules.json`. Viết `reason` theo các nguyên tắc ở §2. Tăng `version` và `updated`.
2. Có số liệu mới thì thêm vào `references` và `sources`, ghi `where` để người khác tìm lại được con số. Đọc §10.1 trước khi dùng số liệu để thuyết phục.
3. Chạy test. Test báo ca mẫu nào đổi mức.
4. Sinh lại các bảng ở §3, §4, §10. Ghi lý do vào phần mô tả của PR.

## 8. Ảnh hưởng tới phần đã có

### 8.1 Mức nào thay đổi

| Trường hợp | Mã hiện tại | Theo rule |
|---|---|---|
| 05 hơn 40, đứng yên | Nên xem lại | **Nguy hiểm** |
| C6 từ 1, đứng yên | Nên xem lại | **Nguy hiểm** |
| BB từ 20, đứng yên | Nên xem lại | **Nguy hiểm** |
| Từ 2 trong 5 chỉ số, đứng yên | Nên xem lại | **Nguy hiểm** |
| 05 tăng, còn từ 40 trở xuống | Nguy hiểm | Cần theo dõi |
| C5 tăng | Nguy hiểm | Cần theo dõi |
| Ổ tự tắt bật từ 4 lần | Nguy hiểm | Cần theo dõi |
| Nhiệt độ từ 60 °C (HDD), 80 °C (SSD) | Nguy hiểm | Cần theo dõi |
| Nhiệt độ 55–59 °C (HDD), 70–79 °C (SSD) | Nên xem lại | Lưu ý |
| Hao mòn từ 100 % | Nguy hiểm | Cần theo dõi |
| Hao mòn 90–99 % | Nên xem lại | Lưu ý |
| SSD: khối hỏng tăng | Nguy hiểm | Lưu ý (1 khối), Cần theo dõi (từ 2) |
| SSD: 1 khối hỏng, đứng yên | Nên xem lại | Lưu ý |
| BC từ 1 | không xét | Lưu ý |
| C7 lớn hơn 0, không tăng | không xét | Lưu ý |
| Không đọc được SMART | Tốt, kèm thông tin | Chưa rõ |

Ổ tự tắt bật mà bị Windows thấy là mất kết nối, hoặc làm mất dữ liệu đang ghi, vẫn là Nguy hiểm theo `events.disconnected` và `events.data-lost`. Các trường hợp khác giữ nguyên, với "Nên xem lại" đổi tên thành "Cần theo dõi".

### 8.2 Việc cần làm trong mã

| Phần | Thay đổi |
|---|---|
| `DonO.Core/Disks` | `HealthLevel` thành `Good, Note, Unknown, Watch, Critical`. Thêm `DiskRuleSet` (bước 1–3), `DiskMetric`, `DiskRuleEngine` (bước 4–5). `DiskHealthAnalyzer` giữ phần tính số đo; các hằng số ngưỡng trong mã bị bỏ. |
| `DiskCounters`, lịch sử | Thêm `CommandTimeouts`, và vai trò `commandTimeouts` trong `smart-attributes.json`. Lịch sử cũ không có trường này vẫn đọc được, mức tăng là không biết. |
| `StoragePools` | Critical thành `Critical`, Warning thành `Watch`. Ổ thành viên ở mức Lưu ý hoặc Chưa rõ không làm nhóm ổ đổi mức. |
| `DiskText`, báo cáo HTML, CLI, màn hình Ổ đĩa | Năm mức, mỗi mức có biểu tượng và chữ riêng, không chỉ khác màu. Câu phát hiện lấy từ `title`, kèm `reason`. Câu `statement` luôn hiện cạnh kết luận (§1). |
| Báo cáo HTML | Thêm phần "Cách DonO xếp mức": bảng rule đang dùng và lý do. Số liệu của các hãng nằm trong một khối đóng sẵn, tên "Số liệu tham khảo", không đặt cạnh tên ổ. |
| `dono-cli disks` | Thêm `--rules <file>`. |
| `dono-cli dupes`, màn hình Dữ liệu trùng | Chỉ từ chối đọc ổ Nguy hiểm, như hiện nay. Thứ tự chọn ổ giữ bản: Tốt, Lưu ý, Chưa rõ, Cần theo dõi, Nguy hiểm. |
| Tài liệu | DISK-HEALTH §5.1, §5.2 chuyển sang trỏ về §4 ở đây; DUPES §4, GUI §3, README sửa tên mức. |

Các phát hiện chỉ để biết (SMART cần quyền admin, đang dùng lịch sử CrystalDiskInfo, nhật ký ngắn, chưa có lịch sử) không có mức và vẫn nằm trong mã.

## 9. Kiểm thử

- **File gốc:** nạp được, qua mọi kiểm tra ở §5.4. Mỗi nguồn có `url`. Bỏ `reference`, `references` và `sources` ra thì mọi ca mẫu vẫn cho cùng mức.
- **Ranh giới:** với mỗi rule, một ca ngay dưới ngưỡng và một ca đúng ngưỡng (05 = 40 và 41, BB = 19 và 20).
- **Kết hợp:** 05 = 1 và BC = 1 ra Nguy hiểm, dù từng chỉ số chỉ là Cần theo dõi và Lưu ý. `any` lồng trong `all`.
- **Không biết:** 05 = 1 còn BC không có thì không khớp `hdd.signals.two`. Chỉ có một lần đọc thì rule "tăng" không khớp, rule "giá trị" vẫn khớp. Không đọc được SMART thì Chưa rõ; không đọc được SMART nhưng có `disk` 7 thì Nguy hiểm. Số liệu cũ hơn `staleAfterDays` thì Chưa rõ.
- **Cửa sổ:** sự kiện 3 ngày trước có tính, 45 ngày trước thì không. Đổi `--days` không làm đổi mức.
- **Loại ổ:** SSD có 60 khối hỏng không bị xét theo ngưỡng 41 của ổ cứng.
- **File của người dùng:** đổi ngưỡng, đổi mức, thêm, tắt; từng loại file sai ở §5.4 bị từ chối với câu lỗi nêu đúng `id`.
- **Câu chữ:** `statement` có mặt trong CLI, báo cáo HTML và màn hình Ổ đĩa. Không `title` hay `reason` nào nói ổ "sẽ hỏng" hay "chắc chắn hỏng".
- **Tài liệu:** các bảng giữa dấu `<!-- bảng:… -->` trùng với bảng sinh từ file rule.

## 10. Số liệu tham khảo

### 10.1 Dùng thế nào, và vì sao chỉ để tham khảo

Trước khi đặt một mức, DonO xem các nghiên cứu công khai nói gì về dấu hiệu đó. Con số giúp trả lời "dấu hiệu này đáng lo tới đâu so với dấu hiệu kia". Sau đó DonO tự quyết định theo §2. Khi số liệu và nguyên tắc của DonO không khớp, DonO theo nguyên tắc và ghi lý do.

Không lấy thẳng con số làm rule, vì:

- **Khác loại ổ và cách dùng.** Ổ trong trung tâm dữ liệu chạy liên tục, nhiệt và điện ổn định. Các nguồn cũng thuộc nhiều đời ổ khác nhau.
- **Khác định nghĩa "hỏng".** Backblaze tính cả ổ bị thay sớm vì chỉ số xấu là ổ hỏng ([định nghĩa](https://www.backblaze.com/blog/hard-drive-smart-stats/)), nên hệ số của họ có thể cao hơn thực tế.
- **Nói về nhóm, không nói về một ổ.** "8 % số ổ như vậy đã hỏng trong 60 ngày" không có nghĩa ổ này có 8 % khả năng hỏng.
- **Nhiều ổ hỏng không báo trước:** 23 % theo Backblaze, hơn 56 % theo Google. Không bộ rule nào từ SMART bắt được hết.
- **Hệ số của một chỉ số gồm cả ổ có thêm chỉ số khác.** Ổ *chỉ* có 05 ít đáng lo hơn con số trong bảng; chưa nguồn nào công bố riêng từng chỉ số đứng một mình.

### 10.2 Cách quy về cùng một thang

Mỗi nguồn công bố một kiểu số. Để so được với nhau, DonO đổi tất cả ra **hệ số**: nhóm ổ có dấu hiệu hỏng nhanh gấp mấy lần ổ trung bình.

| Nguồn cho biết | Trường trong `references` | Cách ra hệ số |
|---|---|---|
| Tỉ lệ có chỉ số ở ổ hỏng và ổ đang chạy | `failedPercent`, `workingPercent` | chia cho nhau |
| Sẵn hệ số | `ratio` | dùng luôn |
| Tỉ lệ hỏng mỗi năm của nhóm có và nhóm không có chỉ số | `annualPercent`, `baselineAnnualPercent` | chia cho nhau |
| Xác suất hỏng trong một khoảng ngày của hai nhóm | `withinDays`, `failPercent`, `baselineFailPercent` | giữ tỉ số chênh (odds ratio), áp vào xác suất của ổ trung bình |
| Nhận xét, không có số để tính | `says` | không tính |

Từ hệ số *R*, phần ổ trong nhóm đó hỏng sau *t* ngày:

```text
1 − e^(−A × R × t / 365)          A = 1,36 %/năm, tỉ lệ hỏng trung bình theo Backblaze 2025
```

Ví dụ C6: 33,0 % ổ hỏng và 0,3 % ổ đang chạy có C6 lớn hơn 0, nên R = 110, ứng với khoảng 22 % trong 60 ngày. Nhiều nguồn thì lấy trung bình nhân làm hệ số đại diện.

Con số phần trăm thay đổi nhiều theo *A*, còn thứ tự giữa các dấu hiệu thì không. Ví dụ nhóm có 2 trong 5 chỉ số: 5,4 % trong 60 ngày nếu A = 0,5 %, 14 % nếu A = 1,36 %, 28 % nếu A = 3 %. Vì vậy DonO chỉ dùng thứ tự để suy luận, và không hiện phần trăm cạnh tên ổ.

### 10.3 Đối chiếu rule của DonO với số liệu

Cột "Số liệu gợi ý" đổi hệ số đại diện ra mức theo mốc trong `reference.suggestFromRatio`: từ 2 là Lưu ý, từ 10 là Cần theo dõi, từ 50 là Nguy hiểm. Mốc 10 mượn của Google, nơi gọi một chỉ số là tới hạn khi nó làm khả năng hỏng trong 60 ngày tăng ít nhất 10 lần; hai mốc kia do DonO đặt. Cột này để người sửa rule so; lệch nhau không phải là lỗi. Ở version 1, mức DonO chọn trùng với gợi ý trong cả 9 rule có số liệu. 27 rule còn lại không có số để so, DonO đặt theo §2.

<!-- bảng:đối chiếu -->

| Rule | Điều kiện | DonO chọn | Số liệu gợi ý | Hệ số (đại diện) | Nhóm đó hỏng trong 60 ngày | Trong 1 năm | Nguồn |
|---|---|---|---|---|---|---|---|
| `hdd.signals.two` | Từ **2** trong 5 chỉ số 05, BB, BC, C5, C6 có giá trị ≥ 1 | **Nguy hiểm** | Nguy hiểm | 67 | 14 % | 60 % | [Backblaze 2016](https://www.backblaze.com/blog/what-smart-stats-indicate-hard-drive-failures/) |
| `hdd.reallocated.many` | 05 ≥ 41 | **Nguy hiểm** | Nguy hiểm | 54 | 11 % | 52 % | [EMC 2015](https://www.usenix.org/conference/fast15/technical-sessions/presentation/ma) |
| `hdd.offline.present` | C6 ≥ 1 | **Nguy hiểm** | Nguy hiểm | 39–110 (65) | 8,3–22 % | 41–78 % | [Google 2007](https://www.usenix.org/legacy/events/fast07/tech/full_papers/pinheiro/pinheiro_html/), [Backblaze 2016](https://www.backblaze.com/blog/what-smart-stats-indicate-hard-drive-failures/) |
| `hdd.uncorrectable.many` | BB ≥ 20 | **Nguy hiểm** | Nguy hiểm | 42–80 (58) | 9,0–16 % | 44–66 % | [Backblaze 2014](https://www.backblaze.com/blog/hard-drive-smart-stats/) |
| `hdd.reallocated.growing` | 05 **tăng** ≥ 1 | Cần theo dõi | Cần theo dõi | 14 | 3,1 % | 17 % | [Google 2007](https://www.usenix.org/legacy/events/fast07/tech/full_papers/pinheiro/pinheiro_html/) |
| `hdd.reallocated.present` | 05 ≥ 1 | Cần theo dõi | Cần theo dõi | 14–38 (23) | 3,1–8,2 % | 17–41 % | [Google 2007](https://www.usenix.org/legacy/events/fast07/tech/full_papers/pinheiro/pinheiro_html/), [Backblaze 2016](https://www.backblaze.com/blog/what-smart-stats-indicate-hard-drive-failures/) |
| `hdd.pending.present` | C5 ≥ 1 | Cần theo dõi | Cần theo dõi | 16–62 (31) | 3,5–13 % | 20–57 % | [Google 2007](https://www.usenix.org/legacy/events/fast07/tech/full_papers/pinheiro/pinheiro_html/), [Backblaze 2016](https://www.backblaze.com/blog/what-smart-stats-indicate-hard-drive-failures/) |
| `hdd.uncorrectable.present` | BB ≥ 1 | Cần theo dõi | Cần theo dõi | 12–87 (39) | 2,5–18 % | 14–69 % | [Backblaze 2014](https://www.backblaze.com/blog/hard-drive-smart-stats/), [Backblaze 2016](https://www.backblaze.com/blog/what-smart-stats-indicate-hard-drive-failures/) |
| `hdd.timeouts.present` | BC ≥ 1 | Lưu ý | Lưu ý | 9,3 | 2,1 % | 12 % | [Backblaze 2016](https://www.backblaze.com/blog/what-smart-stats-indicate-hard-drive-failures/) |

<!-- /bảng:đối chiếu -->

Các nguồn không cho số để tính hệ số:

<!-- bảng:nhận xét -->

| Rule | Nguồn | Nguồn nói |
|---|---|---|
| `ssd.critical-warning` | [Microsoft](https://support.microsoft.com/en-us/topic/what-to-do-about-a-critical-warning-for-a-storage-device-258e0042-e091-277d-5fa6-3c710fba70d7) | Windows khuyên sao lưu khi ổ NVMe báo các tình trạng này. |
| `ssd.critical-warning` | [Alibaba 2022](https://www.usenix.org/system/files/atc22-lu.pdf) | 99,97 % số lần đọc có Critical Warning bằng 0. |
| `ssd.data-errors.growing` | [Google 2016](https://www.usenix.org/conference/fast16/technical-sessions/presentation/schroeder) | Tháng sau một tháng có lỗi không sửa được thì khả năng có lỗi nữa gần 30 %, so với 2 % ở một tháng bất kỳ. |
| `hdd.pending.present` | [EMC 2015](https://www.usenix.org/conference/fast15/technical-sessions/presentation/ma) | Ở các dòng ổ được so sánh, không ổ nào đang chạy tốt có sector chờ. |
| `ssd.data-errors.present` | [Google 2016](https://www.usenix.org/conference/fast16/technical-sessions/presentation/schroeder) | 20–63 % số ổ gặp ít nhất một lỗi không sửa được trong 4 năm. |
| `ssd.data-errors.present` | [NetApp 2020](https://www.usenix.org/system/files/fast20-maneas.pdf) | Ổ từng có lỗi không sửa được bị thay nhiều hơn hẳn ổ chưa từng có. |
| `ssd.bad-blocks.two` | [Google 2016](https://www.usenix.org/conference/fast16/technical-sessions/presentation/schroeder) | Sau khối hỏng thứ hai, một nửa số ổ sẽ có gần 200 khối hỏng trở lên. |
| `ssd.wear.over` | [Google 2016](https://www.usenix.org/conference/fast16/technical-sessions/presentation/schroeder) | Lỗi tăng đều theo số lần ghi, không tăng vọt khi vượt giới hạn của hãng. |
| `link.crc.growing` | [Google 2007](https://www.usenix.org/legacy/events/fast07/tech/full_papers/pinheiro/pinheiro_html/) | Lỗi CRC chỉ về cáp và đầu nối nhiều hơn là về ổ. |
| `hdd.temperature.over` | [Google 2007](https://www.usenix.org/legacy/events/fast07/tech/full_papers/pinheiro/pinheiro_html/) | Tỉ lệ hỏng chỉ tăng ở nhiệt độ rất cao và trên ổ đã cũ. |
| `ssd.bad-blocks.present` | [Google 2016](https://www.usenix.org/conference/fast16/technical-sessions/presentation/schroeder) | 30–80 % số ổ có ít nhất một khối hỏng trong 4 năm đầu. |

<!-- /bảng:nhận xét -->

### 10.4 Số gốc của từng nguồn

**Backblaze 2016**, [What SMART Stats Tell Us About Hard Drives](https://www.backblaze.com/blog/what-smart-stats-indicate-hard-drive-failures/) (số nằm trong hình). Tỉ lệ ổ có giá trị thô lớn hơn 0:

| Chỉ số | Ổ đang chạy | Ổ hỏng | Hệ số |
|---|---|---|---|
| SMART 5 (`05`) | 1,1 % | 42,2 % | 38 |
| SMART 187 (`BB`) | 0,5 % | 43,5 % | 87 |
| SMART 188 (`BC`) | 4,8 % | 44,8 % | 9,3 |
| SMART 197 (`C5`) | 0,7 % | 43,1 % | 62 |
| SMART 198 (`C6`) | 0,3 % | 33,0 % | 110 |
| Có ít nhất một trong 5 | 4,2 % | 76,7 % | 18 |
| Không có chỉ số nào | 95,8 % | 23,3 % | 0,24 |
| Đúng 1 chỉ số | 3,87 % | 22,90 % | 5,9 |
| Đúng 2 chỉ số | 0,36 % | 24,26 % | 67 |
| Đúng 3 chỉ số | 0,05 % | 12,56 % | 250 |
| Đúng 4 chỉ số | 0,01 % | 10,49 % | khoảng 1.000 |
| Đủ 5 chỉ số | 0 % | 10,55 % | – |

- Năm dòng cuối ở cột ổ hỏng cộng lại là 80,8 %, còn bài viết ghi 76,7 %. Đây là chỗ không khớp trong chính số liệu của Backblaze.
- C5 và C6 đi cùng nhau nhiều (tương quan 0,81); các cặp khác từ 0,06 trở xuống. Vì vậy không nhân hệ số của từng chỉ số với nhau.

**Backblaze 2014**, [Hard Drive SMART Stats](https://www.backblaze.com/blog/hard-drive-smart-stats/). Tỉ lệ hỏng mỗi năm theo giá trị của SMART 187, đọc bằng mắt trên biểu đồ nên chỉ gần đúng:

| SMART 187 | Tỉ lệ hỏng mỗi năm |
|---|---|
| 0 | khoảng 2 % |
| từ 1 đến 20 | khoảng 23–53 % |
| từ 20 đến 35 | khoảng 84 % |
| từ 35 đến 120 | khoảng 145–160 % (trên 100 % vì ổ trong nhóm hỏng trung bình sau khoảng 8 tháng) |

**Google 2007**, [Failure Trends in a Large Disk Drive Population](https://www.usenix.org/legacy/events/fast07/tech/full_papers/pinheiro/pinheiro_html/), hơn 100.000 ổ cứng. Khả năng hỏng trong 60 ngày sau lần đầu, so với ổ không có chỉ số đó:

| Chỉ số | Số lần cao hơn | Còn chạy sau 8 tháng |
|---|---|---|
| Lỗi quét (scan error, gần với C6) | 39 | hơn 70 % |
| Sector thay khi quét nền (offline reallocation) | 21 | – |
| Sector chờ (probational count, C5) | 16 | – |
| Sector đã thay (reallocation count, 05) | 14 | khoảng 85 % |

Cột cuối cũng cho thấy vì sao mức không phải là kết luận: sau khi có dấu hiệu, phần lớn ổ vẫn chạy được ít nhất 8 tháng.

**EMC 2015**, [RAIDShield](https://www.usenix.org/conference/fast15/technical-sessions/presentation/ma), khoảng 1 triệu ổ SATA, 6 dòng. Các số dưới đây là của dòng A-2. Trong 60 ngày: ổ không có sector thay thế hỏng 1,7 %, ổ có hơn 40 hỏng hơn 50 %, ổ có 500–600 hỏng gần 95 %. Khi dùng số sector đã thay làm ngưỡng để thay ổ:

| Ngưỡng | Bắt được ổ sắp hỏng | Báo nhầm ổ còn tốt |
|---|---|---|
| 20 | 70,1 % | 4,5 % |
| 40 | 66,6 % | 2,8 % |
| 100 | 59,9 % | 1,4 % |
| 200 (EMC dùng khi vận hành) | 52,1 % | 0,8 % |

- EMC chọn 200 vì thay nhầm một ổ tốn tiền. DonO chọn mốc trên 40 vì cảnh báo của DonO chỉ dẫn tới việc sao lưu và xem lại, không dẫn tới việc vứt ổ.
- Để chọn *x* cho rule "05 tăng thêm *x*": trong 30 ngày, ổ đang chạy có dưới 100 sector đã thay tăng trung bình thêm 6; ổ có 100–200 tăng thêm khoảng 100.

**SSD và NVMe.** Không nguồn nào công bố bảng theo từng chỉ số như ổ cứng, nên phần này chỉ có nhận xét ở §10.3.

## 11. Việc còn lại

- **Đối chiếu kỹ hơn với dữ liệu thô.** Backblaze công bố [dữ liệu SMART hằng ngày của từng ổ](https://www.backblaze.com/cloud-storage/resources/hard-drive-test-data). Từ đó xem được từng chỉ số đứng một mình, từng cặp và tốc độ tăng, để DonO có thêm cơ sở khi chỉnh rule.
- **Giới hạn nhiệt của từng ổ.** NVMe tự khai ngưỡng cảnh báo và ngưỡng nguy hiểm (WCTEMP, CCTEMP trong lệnh Identify Controller). Đọc được thì dùng thay cho 70 và 80 °C.
- **Hao mòn của SSD SATA.** `percentageUsed` hiện chỉ có ở NVMe; SSD SATA ghi ở chỉ số khác nhau theo hãng.

# Hướng dẫn cho agent (AGENTS.md)

Quy ước cho agent (Claude Code và các công cụ tương tự) khi làm việc và viết tài liệu trong repo này.

## 1. Sơ đồ trong tài liệu thiết kế: dùng Mermaid

Áp dụng cho mọi tài liệu `.md` có tính thiết kế, phân tích hay kế hoạch, như các file trong `docs/` (ví dụ `docs/apps/APPS.md`, `docs/dupscan/DUPES.md`).

- Biểu đồ, quy trình (workflow), sơ đồ kiến trúc, luồng quyết định đều vẽ bằng khối ` ```mermaid `.
- **Không vẽ sơ đồ bằng ký tự** (mũi tên `──>`, `│`, `▼` trong khối ` ```text `). Khối `text` chỉ dùng cho cú pháp lệnh, cây thư mục, ví dụ đầu ra.
- Sơ đồ không thay cho chữ. Mỗi sơ đồ có một hai câu ngay trước hoặc sau nói nó cho thấy điều gì. Số liệu chi tiết vẫn để trong bảng Markdown.
- Tài liệu cũ còn sơ đồ bằng ký tự: đổi sang Mermaid khi sửa tới phần đó. Không cần đổi hàng loạt.

### 1.1 Chọn loại sơ đồ

| Cần vẽ | Loại Mermaid |
|---|---|
| Quy trình, pipeline, luồng quyết định | `flowchart TD` (dọc) hoặc `flowchart LR` (ngang) |
| Phụ thuộc giữa các module, kiến trúc | `flowchart LR` với `subgraph` cho từng project |
| Trao đổi giữa các tiến trình hay thành phần theo thời gian (CLI, worker có quyền quản trị, pipe) | `sequenceDiagram` |
| Trạng thái và chuyển trạng thái (phiên dọn, khu cách ly, journal) | `stateDiagram-v2` |
| Mô hình dữ liệu, quan hệ giữa các kiểu | `classDiagram` hoặc `erDiagram` |
| Kế hoạch có ngày cụ thể | `gantt` |
| Các mốc không có ngày, phụ thuộc giữa các mốc | `flowchart LR` |
| Tỉ lệ (ví dụ chia dung lượng một ổ) | `pie` |

### 1.2 Viết để GitHub hiển thị được

- Nhãn luôn đặt trong ngoặc kép: `scan["Quét kích thước"]`. Tiếng Việt có dấu dùng được trong nhãn.
- Nhãn có `\`, `%`, `(`, `)`, `[`, `]`, `{`, `}`, `<`, `>`, `#`, `;`, `|` thì bắt buộc có ngoặc kép. Dấu `"` bên trong nhãn viết là `#quot;`.
- Xuống dòng trong nhãn dùng `<br/>`.
- ID của nút chỉ gồm chữ Latin không dấu, số và `_`. Không dùng `end`, `graph`, `subgraph` làm ID.
- Nhãn trên mũi tên: `a -- "Có" --> b`, nét đứt: `a -. "tùy chọn" .-> b`.
- Không tô màu cứng (`style`, `classDef` với mã màu) trừ khi cần nhấn mạnh một nút; GitHub có cả nền sáng và nền tối.
- Mỗi sơ đồ khoảng 20 nút trở xuống. Lớn hơn thì tách thành nhiều sơ đồ.
- Không dùng tính năng Mermaid quá mới mà GitHub chưa hiển thị. Khi nghi ngờ, chỉ dùng các loại ở §1.1.

### 1.3 Kiểm tra trước khi xong

- Hiển thị thử mọi sơ đồ mới hoặc đã sửa (bản xem trước Markdown có Mermaid, mermaid.live, hoặc trang HTML tạm nạp thư viện Mermaid). Sơ đồ lỗi cú pháp thì GitHub chỉ hiện thông báo lỗi.
- Kiểm tra mọi số mục (`§5.6`) và tên trong sơ đồ khớp với phần chữ của tài liệu.

## 2. Suy luận theo yêu cầu, không theo máy đang làm việc

Máy mà agent đang chạy (máy phát triển) chỉ là **môi trường để build, chạy test và chạy thử**. Nó không đại diện cho người dùng của Dọn Ổ.

- **Căn cứ của thiết kế và quyết định** là nội dung khách quan: REQUIREMENTS, DESIGN, RULES và các tài liệu trong `docs/`; tài liệu chính thức của Windows và của từng ứng dụng; chuẩn kỹ thuật (ATA, NVMe…); nguồn công khai có ghi nguồn.
- **Tình trạng của máy phát triển không phải chủ đề thảo luận thiết kế**: ổ nào đang hỏng hay yếu, app nào đang cài, số mục trong Registry, dung lượng còn trống, cách chia ổ, dữ liệu của người dùng máy đó. Ví dụ: ổ C của máy phát triển bị đánh giá "Nguy hiểm" không phải lý do để chọn, đổi hay ưu tiên một quyết định thiết kế, và không đưa vào câu hỏi cần chốt.
- **Được dùng máy phát triển để**: chạy test tự động; chạy thử để kiểm tra một điều đã có căn cứ khách quan; đo hiệu năng để so với tiêu chí trong REQUIREMENTS. Kết quả chỉ là kết quả kiểm thử, không phải căn cứ thiết kế. Một hiện tượng thấy trên máy này mà chưa có nguồn khách quan thì chỉ là giả thuyết, phải tìm nguồn trước khi dùng.
- **Tài liệu không nhắc tới một máy cụ thể**: không ghi tên hay cấu hình máy, model ổ của máy, chữ ổ, đường dẫn, số liệu đo được trên máy nào; không có mục kiểu "Hệ thống đã chạy thử", kể cả để nhấn mạnh rằng mã đã được thử thật. Chạy thử thủ công được viết thành kịch bản chung: cần cấu hình gì, làm các bước nào, mong đợi kết quả gì.
- Ví dụ trong tài liệu dùng tên và đường dẫn chung (`%LOCALAPPDATA%\<App>`, `D:\Tools\<App>`) hoặc hành vi đã có nguồn công khai.
- Dữ liệu mẫu cho test (fixture) lấy từ thiết bị thật thì được dùng, nhưng mô tả theo loại hay model thiết bị, không theo máy, và không chứa serial hay dữ liệu cá nhân.
- Vẫn phải cẩn thận khi thao tác trên máy phát triển (không làm hỏng hay ghi đè dữ liệu của máy), nhưng đó là chuyện vận hành, không đưa vào tài liệu thiết kế.

# Đóng góp cho Dọn Ổ

Cảm ơn bạn đã quan tâm! Issue và PR viết bằng tiếng Việt hay tiếng Anh đều được.

## Không cần biết lập trình

- **Báo lỗi**: mở issue theo mẫu *Báo lỗi*.
- **Đề xuất ứng dụng cần hỗ trợ**: mẫu *Đề xuất hỗ trợ ứng dụng*. Cho biết tên app, phiên bản, và thư mục nào đang chiếm nhiều dung lượng.
- **Báo cáo thư mục lạ**: mẫu *Báo cáo thư mục chiếm dung lượng*. Trong app, màn hình Khám phá sẽ điền sẵn mẫu này (đã ẩn tên người dùng).
- **Góp ý giao diện, cách diễn đạt, bản dịch.**

## Đóng góp rule

Rule là file JSON mô tả một ứng dụng lưu dữ liệu tạm ở đâu. Đây là cách đóng góp có giá trị nhất.

1. Đọc [docs/RULES.md](docs/RULES.md), nhất là các phần ví dụ (§11) và vòng đời rule (§13).
2. Viết rule trong `%LOCALAPPDATA%\DonO\rules.local\`, rồi chạy `dono-cli rules test <file>` để xem rule sẽ chọn những file nào. Lệnh này không xóa gì.
3. Mở PR sửa `rules/packs/…` và thêm fixture vào `rules/fixtures/<itemId>/`.
4. Điền checklist trong mẫu PR: phiên bản app đã thử, ảnh chụp thư mục, kết quả `rules test`.

Rule được phát hành theo **CC0 1.0** (miền công cộng), khác với code. Xem mục *Giấy phép của phần đóng góp* bên dưới.

Nguyên tắc: khi không chắc chắn thì chọn mức rủi ro cao hơn. Dữ liệu người dùng (tin nhắn, dự án, file nhận) luôn là `Critical`.

## Đóng góp code

**Chuẩn bị**: Windows 10/11, [.NET SDK 10](https://dotnet.microsoft.com/download), và một IDE: Visual Studio, VS Code + C# Dev Kit, hoặc Rider.

```powershell
dotnet build
dotnet test
```

**Cấu trúc**: xem [docs/DESIGN.md](docs/DESIGN.md) §A2.

**Quy ước**

- Tên trong code và comment viết bằng tiếng Anh. Chuỗi hiển thị cho người dùng đặt trong file `.resx` (tiếng Việt mặc định, có tiếng Anh).
- Chỉ `DonO.Native` được gọi Win32. API mới thì thêm vào `NativeMethods.txt`.
- Version package khai báo trong `Directory.Packages.props`. Thêm package mới cần thảo luận trước trong issue.
- Build bật `TreatWarningsAsErrors`. Đừng tắt cảnh báo nếu chưa giải thích lý do.
- **Thay đổi trong `Safety/`, `Execution/`, `DonO.Native`** phải kèm test và cần 2 người duyệt. Đọc kỹ các bất biến ở DESIGN §B2 trước khi sửa.

**Quy trình PR**

1. Tạo nhánh từ `main`.
2. Giữ PR nhỏ, mỗi PR một mục đích.
3. CI phải xanh.
4. Điền đầy đủ mẫu PR.

## Giấy phép của phần đóng góp

Dọn Ổ dùng hai giấy phép:

| Phần | Giấy phép | Khi gửi PR, bạn đồng ý |
|---|---|---|
| Mọi thứ trong `rules/` (rule, template, fixture) | [CC0 1.0](rules/LICENSE) | Hiến tặng phần đóng góp vào miền công cộng. Ai cũng được dùng lại mà không cần ghi công. |
| Phần còn lại (code, tài liệu, công cụ) | [GPL-3.0-or-later](LICENSE) | Phát hành phần đóng góp theo GPL-3.0-or-later. Bạn vẫn giữ bản quyền phần mình viết. |

Dự án không yêu cầu ký CLA.

- Rule chỉ nên chứa thông tin bạn tự khảo sát, hoặc lấy từ tài liệu công khai của nhà phát triển (ghi trong `meta.references`). Không chép rule từ công cụ khác có giấy phép hạn chế hơn CC0.
- Chỉ gửi code bạn tự viết, hoặc code có giấy phép tương thích với GPL-3.0 (MIT, BSD, Apache-2.0, LGPL, GPL-3.0). Ghi rõ nguồn gốc trong PR.
- Package mới cũng phải có giấy phép tương thích với GPL-3.0.
- File `.cs` mới bắt đầu bằng dòng `// SPDX-License-Identifier: GPL-3.0-or-later`. Visual Studio và Rider tự thêm dòng này nhờ cấu hình trong `.editorconfig`.

## Hành xử

Tôn trọng mọi người, góp ý vào vấn đề chứ không vào con người.

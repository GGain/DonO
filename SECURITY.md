# Bảo mật & an toàn dữ liệu

Dọn Ổ có quyền xóa file trên máy người dùng, nên mọi lỗi liên quan tới an toàn đều được ưu tiên cao nhất.

## Lỗ hổng bảo mật: báo riêng, đừng mở issue công khai

Ví dụ:

- Vượt qua PathGuard hoặc vùng cấm; xóa được ngoài phạm vi rule.
- Leo thang đặc quyền qua tiến trình worker chạy quyền admin (ví dụ tấn công tráo junction).
- Giả mạo hoặc bỏ qua được bước xác minh chữ ký bộ rule.
- Làm lộ dữ liệu người dùng.

**Cách báo**: dùng *Report a vulnerability* (Private vulnerability reporting) trong tab **Security** của repo trên GitHub. Hãy nêu phiên bản, các bước tái hiện và mức ảnh hưởng. Đây là dự án tình nguyện; nhóm sẽ cố gắng phản hồi trong vòng 7 ngày.

## Dọn Ổ xóa nhầm dữ liệu: báo công khai, càng sớm càng tốt

1. **Kiểm tra Khu cách ly trước**: dữ liệu có thể vẫn khôi phục được.
2. Mở issue theo mẫu *Báo lỗi*, chọn mức độ **"Xóa nhầm dữ liệu"**.
3. Maintainer sẽ **thu hồi rule** liên quan qua danh sách `revokedItems` trong manifest. Các máy khác sẽ ngừng dùng rule đó ngay ở lần đồng bộ kế tiếp, không cần chờ bản phát hành mới.

## Phiên bản được hỗ trợ

Chỉ bản phát hành mới nhất.

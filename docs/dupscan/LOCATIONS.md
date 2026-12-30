# Dọn Ổ — Phân tích nhiều vị trí và sử dụng lại chỉ mục

## Mục tiêu và phạm vi

Người dùng chọn tệp, thư mục hoặc ổ để xác định tập đầu vào. Tìm trùng trên toàn bộ tập này trước khi chọn nhóm để phân tích. Một đường dẫn đã nằm dưới nguồn khác chỉ được duyệt một lần. Các vị trí trong cùng phép so sánh phải rời nhau. Nếu chọn cả cha và con, giao diện yêu cầu bỏ một vị trí. Phép tìm cặp tự động vẫn có thể so một thư mục con với phần còn lại của thư mục cha.

Trong GUI, mở **So sánh & gộp** sau khi quét hoặc xuất lại từ chỉ mục. Trong **Tự chọn thư mục**, mở cây hoặc tìm theo tên, tích ít nhất hai vị trí không lồng nhau rồi nhấn **So sánh**. Nếu muốn xem ngay một nhóm có sẵn, chọn **Xem nhóm gợi ý**. Có thể đưa một nhóm gợi ý vào lựa chọn, thêm hoặc bỏ thư mục và đổi đích. Lựa chọn tồn tại khi đổi tab trong phiên. Chỉ các tệp được chọn trực tiếp làm đầu vào có ID vị trí riêng.

## Đếm theo nội dung

Một nhóm nội dung có kích thước mỗi bản là S, có N bản vật lý ở K vị trí được chọn. Liên kết cứng cùng định danh trên cùng volume chỉ chiếm một bản vật lý. Không cộng các ô ma trận để suy ra tổng dư.

| Đại lượng | Cách tính cho một nội dung |
|---|---|
| Đã phân tích | S × N |
| Giữ một bản | S |
| Dư trong từng vị trí, cộng lại | S × (N − K) |
| Dư giữa các vị trí | S × (K − 1) |
| Tổng dư | S × (N − 1) |
| Hai vị trí cùng chứa | S đúng một lần, dù mỗi bên chứa nhiều bản |
| Đường chéo của ma trận | S × số bản vượt quá một tại vị trí đó |
| Bao phủ hàng A bởi cột B | Tổng dung lượng chung duy nhất chia cho dung lượng duy nhất ở A |

Trong một hàng, tổng bằng phần riêng duy nhất cộng phần chung duy nhất cộng dư nội bộ. Cột **Có bản sao** ở bảng ổ vẫn tính dung lượng của mọi bản nằm trong nhóm trùng. Bảng ổ bao gồm cả các nhóm do phần mềm quản lý. Tổng dư có thể dọn loại nhóm liên quan phần mềm, thư viện, Git và bản do build tạo theo quy tắc riêng. Phân tích vị trí bỏ tệp được quản lý, tệp sinh ra, tệp liên kết và tệp chỉ có trên mạng. Khi phạm vi hoặc mức lọc khác nhau, các số tổng không nhất thiết bằng nhau.

Ví dụ nội dung 1 GB có hai bản ở A, một ở B, một ở C. Dung lượng chung của mỗi cặp là 1 GB. Dư nội bộ 1 GB, dư liên vị trí 2 GB, tổng dư 3 GB. Nếu đích D chưa có nội dung đó, chỉ cần thêm 1 GB. Mỗi tổ hợp trong bảng phân bố chứa đúng các vị trí giữ nội dung trong lựa chọn. Bản bên ngoài được thống kê riêng.

Kế hoạch lấy hợp các nội dung đã nhận diện, trừ tập ở đích. Không cộng các chênh lệch từng cặp. Ưu tiên bản đã có ở đích, sau đó theo thứ tự chọn nguồn. Hiện đường dẫn tương đối và đánh dấu các tệp khác nội dung dự kiến cùng tên. Tệp chỉ khớp tên và kích thước không được dùng để giảm lượng cần chép. Với bản ghép bằng mẫu, dữ liệu chưa đọc được, tệp được bảo vệ hay chỉ mục cũ, kế hoạch chỉ là dự tính. Không có thao tác sao chép hay xoá. Trước khi gộp thật phải kiểm tra lại nguồn, đích, xung đột, sức khoẻ ổ, chỗ trống và bản sao lưu.

## Quét, lưu và mở lại

Ví dụ với PowerShell, thay đường dẫn mẫu bằng nguồn thực tế.

```powershell
dono-cli dupes scan "D:\Album" "E:\Archive" --verify --min-size 1 --rules dono-ignore.txt --out output\albums --html output\albums\report.html
dono-cli dupes report --snapshot --out output\albums --verify --min-size 1 --location "D:\Album\2020" --location "E:\Archive\2020" --html output\albums\compare.html
```

| Chế độ | Độ mới | Đọc nguồn |
|---|---|---|
| scan | Liệt kê lại siêu dữ liệu để thấy tệp mới, sửa và xoá | Đọc phần băm còn thiếu, có thể đọc đầu tệp nghi hỏng và thông tin Git |
| report | Cây tại thời điểm lưu, có thể bổ sung mã băm | Có thể đọc tệp và Git |
| report --snapshot | Cây và cache đã lưu | Không duyệt nguồn, không đọc thêm nội dung, Git, Registry hoặc kiểm tra sức khoẻ ổ |
| Tương tác WebView2 | Phiên đang mở | Chỉ truy vấn cấu trúc trong bộ nhớ |

Dùng cùng ngưỡng và mức xác minh khi mở lại. Không suy ra nguồn hiện vẫn nguyên vẹn từ snapshot. Cache dùng serial volume, ID tệp, kích thước, thời điểm sửa và loại phép băm. Đổi tên giữ nguyên định danh có thể dùng lại băm. Nếu nội dung bị thay đổi nhưng toàn bộ khoá giữ nguyên thì cache không phát hiện được. Dùng thư mục chỉ mục mới để kiểm tra độc lập.

Mỗi thư mục `--out` sở hữu một tập nguồn. Dùng thư mục riêng cho các tập cần giữ song song. Khi scan hoàn tất và không có lỗi đọc, lọc cache theo phiên bản tệp trong chỉ mục mới, ghi tệp tạm rồi thay cache cũ. Tệp đã xoá, phiên bản cũ và nguồn ngoài tập mới bị loại. Khi huỷ trước bước lưu, giữ chỉ mục cũ và các mã băm đã ghi. Hai tệp thay thế riêng, không phải giao dịch chung. Định dạng chỉ mục v2 đọc được v1, lưu thêm nguồn tệp đơn và kết quả áp dụng quy tắc.

## Quy tắc văn bản UTF-8

Dùng [mẫu cấu hình](../../rules/dono-ignore.example.txt). Mỗi dòng một mẫu, dòng trống và dòng bắt đầu bằng # được bỏ qua. Tên không có dấu phân cách áp dụng cho tên cuối. Mẫu nhiều đoạn khớp phần cuối đường dẫn, đường dẫn có ký tự ổ khớp từ đầu. Chấp nhận cả hai dấu phân cách trong wildcard. So không phân biệt hoa thường.

| Cú pháp | Ý nghĩa |
|---|---|
| `Backup` | Tên chính xác |
| `*.tmp`, `IMG_????.jpg` | Dấu sao nhận chuỗi bất kỳ trong một đoạn, dấu hỏi nhận một ký tự |
| `**/Album/202?` | Dấu sao đôi đi qua nhiều cấp |
| `regex:^IMG_\d{8}\.jpg$` | Biểu thức .NET không cần escape JSON. Có / thì so với đường dẫn chuẩn hoá thành / |

Exclude ưu tiên trước Ignore. Thư mục bị exclude không được liệt kê bên trong, dung lượng chưa đo hiển thị riêng. Ignore vẫn nhận diện trùng nhưng không dùng bản được bảo vệ làm căn cứ bỏ bản thông thường. Không gợi ý bỏ toàn bộ thư mục chứa phần bỏ qua hoặc không đọc được. Khi có quy tắc khớp, tắt phân tích Git cho phiên đó để tránh gợi ý vượt phạm vi. Thay đổi quy tắc cần scan mới. Mẫu sai dừng trước quét, mỗi lần khớp regex giới hạn 100 ms. CLI cũng nhận `--exclude-file`, `--exclude-folder`, `--ignore-file`, `--ignore-folder` lặp lại.

## Kế hoạch triển khai và kiểm chứng

| Bước | Phạm vi | Kiểm chứng |
|---|---|---|
| 1 | Lớp nội dung, quy tắc và chỉ mục | Tệp cùng nội dung nhiều bản mỗi bên, nguồn hỗn hợp, mẫu sai, tệp bị xoá |
| 2 | Ma trận, phân bố và kế hoạch | Tổng hai phần dư bằng tổng dư, một nội dung thiếu chỉ chép một lần, từ chối cha và con |
| 3 | Phiên GUI và HTML độc lập | Thử chọn, lọc, phân trang, đổi đích, xuất nhóm và mở lại ngoại tuyến |
| 4 | Đo hiệu năng và dọn cache | Đo nguội, có cache, snapshot, thay đổi nhỏ, kiểm tra huỷ và lỗi đọc |

Mỗi so sánh hỗ trợ 1–64 vị trí để biểu diễn tập bằng mặt nạ 64 bit. Báo cáo chọn trước tối đa 12 nhóm gồm nguồn, ổ và các cụm quanh thư mục có nhiều nội dung chung, tối đa 12 vị trí mỗi cụm tự động. Đây là các gợi ý có thể chồng lấn. Chỉ hiện 100 tổ hợp lớn nhất mỗi nhóm. Danh sách chi tiết theo trang 100 mục. Báo cáo độc lập lưu các tổng đã tính và cho phép đổi đích, GUI có thể truy vấn nhóm khác từ phiên gốc.

### Đo hiệu năng và quyết định lưu trữ

Giữ index.bin và hashes.bin cho truy vấn toàn tập tuần tự. SQLite có lợi khi cần truy vấn chọn lọc ngoài RAM, cập nhật từng phần hoặc nhiều phiên cùng tồn tại. SQLite tự nó không phát hiện thay đổi trên hệ thống tệp. Chưa thêm phụ thuộc đó. Xem xét lại nếu tải chỉ mục và áp lực bộ nhớ chi phối thời gian, hoặc cần nhiều tập nguồn cùng chia sẻ cache.

Đo các cỡ 10 nghìn, 100 nghìn, 500 nghìn và một triệu tệp tổng hợp. Ghi trung vị và p95 sau khởi động, bộ nhớ cực đại, số mã băm thêm và loại. Tách thời gian đọc chỉ mục, tra cache và phân tích khỏi xuất tệp và kiểm tra ổ. Đo thêm tập có nhiều bản được chia sẻ rộng. Bộ nhớ tăng theo số tệp, nhóm và đường dẫn. Với một nội dung có mặt ở K vị trí, cập nhật ma trận cần K × (K − 1) / 2 cặp. Sắp xếp tệp theo kích thước, số lượng tổ hợp, đọc đĩa nguội và trang nhớ bị đẩy ra đĩa đều có thể làm chậm. Khi thay đổi ít nhưng thời gian duyệt chiếm phần lớn, đánh giá USN Journal riêng cho volume hỗ trợ, kèm đường lui quét lại khi thiếu lịch sử.

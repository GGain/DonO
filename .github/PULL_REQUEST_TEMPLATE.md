## Thay đổi gì?

<!-- Mô tả ngắn gọn. Liên kết issue nếu có: Closes #... -->

## Loại thay đổi

- [ ] Rule (`rules/`)
- [ ] Code
- [ ] Tài liệu

## Checklist chung

- [ ] `dotnet build` và `dotnet test` chạy xanh trên máy mình
- [ ] Nếu sửa `Safety/`, `Execution/` hoặc `DonO.Native`: đã thêm test và đã đọc các bất biến ở DESIGN §B2

## Checklist rule (bỏ qua nếu không sửa rule)

- [ ] `itemId` ổn định, dạng `<appId>.<tên>`, và không đổi ID của rule đã phát hành
- [ ] Có `name`, `explain`, `impact` tiếng Việt, dễ hiểu với người không rành kỹ thuật
- [ ] `kind` và `risk` hợp lý. Khi không chắc thì chọn rủi ro cao hơn. Dữ liệu người dùng là `Critical` với `selection: manual`
- [ ] Đã ghi `meta.references`, `meta.testedVersions`, `meta.lastVerified`
- [ ] Đã thêm fixture trong `rules/fixtures/<itemId>/`
- [ ] Đã dán kết quả `dono-cli rules test` bên dưới
- [ ] Đã đính kèm ảnh chụp thư mục thật (che tên người dùng và tên dự án)
- [ ] Tôi đồng ý phát hành phần sửa trong `rules/` theo CC0 1.0 (miền công cộng), và không chép rule từ công cụ khác có giấy phép hạn chế hơn

<details>
<summary>Kết quả <code>dono-cli rules test</code></summary>

```text

```

</details>

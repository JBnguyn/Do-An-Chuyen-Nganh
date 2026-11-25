# H AUTO: Hệ thống bán và chăm sóc phụ tùng ô tô

Đồ án chuyên ngành: website bán phụ tùng ô tô kèm trang quản trị, trợ lý chat (trên web và Zalo) và ứng dụng desktop.

H AUTO không chỉ bán phụ tùng mà còn **chăm sóc xe cho khách**. Hệ thống biết khách đi xe gì, khách tả triệu chứng thì gợi ý nguyên nhân, và **tự nhắn Zalo nhắc khi xe tới hạn bảo dưỡng**.

---

## Tính năng nổi bật

| | Tính năng | Mô tả ngắn |
|---|---|---|
| 🩺 | **Bot đoán bệnh xe theo triệu chứng** | Khách tả "phanh kêu ken két", "xe khó nổ", "máy nóng quá"... Bot trả lời mức độ nguy hiểm (🔴 nên dừng xe / 🟠 kiểm tra sớm / 🟢 theo dõi), nguyên nhân thường gặp, lời khuyên và phụ tùng hợp với xe của khách. Khách tả chung chung thì bot hỏi lại một câu. Bot đoán theo bảng triệu chứng soạn sẵn, không dùng AI, nên giải thích được từng câu trả lời. |
| 🔔 | **Bot Zalo tự nhắc bảo dưỡng** | Khách liên kết Zalo bằng mã 6 số. Hệ thống ước tính ngày tới hạn (theo số km xe chạy mỗi ngày) và nhắn **một lần, trước khoảng 1 tuần** khi xe sắp tới mốc thay dầu, lọc gió, má phanh..., kèm ảnh phụ tùng hợp xe. Không nhắn hằng ngày. Khách trả lời "lấy cái thứ 1" để đặt hàng, "thay rồi" để ghi nhận đã bảo dưỡng, hoặc nhắn số km mới để bot tính lại lịch. |
| 🚗 | **Xe của tôi & lịch bảo dưỡng** | Khách khai xe và số km. Hệ thống tính 11 hạng mục bảo dưỡng (quá hạn / sắp đến hạn), gợi ý combo phụ tùng đúng dòng xe. |
| 💬 | **Trợ lý chat chốt đơn** | Tư vấn theo giá và tồn kho thật, đặt hàng ngay trong khung chat, tra cứu đơn, tìm phụ tùng bằng ảnh (khi có khóa AI). Có chặn trường hợp AI tự bịa giá. |
| 📱 | **Bot Zalo** (Zalo Bot Manager) | Cùng một bộ xử lý với khung chat web. Gửi ảnh sản phẩm, gom các tin nhắn liên tiếp thành một lượt, hiện "đang soạn tin". Admin kết nối bot ngay trên trang quản trị, Bot Token được mã hóa trước khi lưu. Nút "Chat qua Zalo" trên web mở thẳng app Zalo. |
| 🧑‍💼 | **Hộp thư nhân viên** | Khách đòi gặp người thật hoặc khiếu nại thì cuộc trò chuyện chuyển cho nhân viên. Nhân viên trả lời trên web, tin đi tới cả web và Zalo. |
| 🌙 | **Giờ làm việc** | Ngoài giờ, bot xin lỗi rồi vẫn tự tư vấn và nhận đơn. Yêu cầu gặp nhân viên được ghi lại để nhân viên liên hệ khi vào ca. |

## Chức năng quản trị và mua hàng

- **Khách hàng:** xem và tìm phụ tùng (theo tên, mã, hãng, danh mục), giỏ hàng, đặt hàng (COD), theo dõi đơn, xe của tôi.
- **Quản trị (Admin):** tổng quan doanh thu, quản lý sản phẩm, danh mục, hãng, nhà cung cấp, nhập kho (tự cộng tồn), xử lý đơn hàng, quản lý tài khoản (sửa, đặt lại mật khẩu, khóa, xóa), thông báo (đơn mới, sắp hết hàng, khách cần hỗ trợ), hộp thư, cấu hình bot, kết nối Zalo.
- **Ứng dụng desktop (WPF):** đăng nhập, cửa hàng, giỏ hàng, đơn hàng của tôi. Dùng chung CSDL và tầng nghiệp vụ với web.

Bản đồ chức năng nào nằm ở file nào: [docs/chuc-nang.md](docs/chuc-nang.md).

## Công nghệ

| Phần | Công nghệ |
|---|---|
| Web | ASP.NET Core MVC + Razor Pages (.NET 10), Bootstrap 5 |
| Desktop | WPF (.NET 10) |
| Dữ liệu | Entity Framework Core 10, SQL Server LocalDB |
| Đăng nhập, phân quyền | ASP.NET Core Identity (vai trò Admin / User) |
| Chat AI (tùy chọn) | Claude API. Không có khóa thì bot vẫn chạy bằng câu trả lời mẫu |
| Zalo | Zalo Bot API (Zalo Bot Manager), webhook + ngrok khi chạy trên máy |
| Kiểm thử | xUnit + EF Core InMemory |

## Kiến trúc

```
web/        website: cửa hàng (Shop), quản trị (Admin), đăng nhập, chatbot, webhook Zalo
desktop/    ứng dụng Windows (WPF) cho khách hàng
business/   tầng nghiệp vụ: service, quy tắc (bảng triệu chứng, lịch bảo dưỡng, giờ làm việc...)
data/       cơ sở dữ liệu: entity, DbContext, migration, dữ liệu mẫu
tests/      unit test
landing/    trang giới thiệu tĩnh
docs/       tài liệu đồ án
tools/      script chạy, build, test, cập nhật CSDL
```

Luồng xử lý: **Controller (web / desktop) → Service (business) → DbContext (data)**. Web và desktop dùng chung tầng `business` và `data`.

## Chạy nhanh

Yêu cầu: .NET SDK 10, SQL Server LocalDB (đi kèm Visual Studio).

```powershell
dotnet run --project web --launch-profile http
```

Mở http://localhost:5157. Lần chạy đầu, web tự tạo CSDL và nạp dữ liệu mẫu.

| Việc | Lệnh |
|---|---|
| Chạy app desktop | `dotnet run --project desktop` |
| Chạy unit test | `dotnet test tests` |
| Build toàn bộ | `dotnet build` |

Hướng dẫn đầy đủ (script trong `tools/`, chạy trong VS Code): [docs/huong-dan-chay.md](docs/huong-dan-chay.md).
Kết nối bot Zalo: [docs/zalo-bot.md](docs/zalo-bot.md).

## Tài khoản demo

Được tạo tự động khi chạy lần đầu (`web/Identity/IdentitySeeder.cs`):

| Vai trò | Tên đăng nhập | Mật khẩu |
|---|---|---|
| Quản trị | `admin` (hoặc `admin1` … `admin5`) | `Admin@123` |
| Khách hàng | `user` | `User@123` |

Đây là tài khoản demo cho máy chạy thử. Khi đưa lên môi trường thật, cần đổi mật khẩu.

## Gợi ý kịch bản demo

1. Đăng nhập `user`, vào **Xe của tôi**, thêm xe Vios 52.000 km, rồi đánh dấu "thay dầu" ở mốc 40.000 km (xe bị quá hạn).
2. Mở khung chat, nhắn `phanh kêu ken két`. Bot chẩn đoán và gợi ý má phanh hợp với Vios.
3. Bấm **Lấy mã liên kết Zalo** rồi nhắn mã cho bot trên Zalo.
4. Đăng nhập `admin`, vào **Zalo**, bấm **Chạy nhắc ngay**. Tin nhắc bảo dưỡng tới Zalo, trả lời "lấy cái thứ 1" để đặt đơn.
5. Đơn vừa đặt hiện ở **Đơn hàng** của Admin, kèm thông báo đơn mới.

## Thành viên nhóm

| Thành viên | MSSV | Phụ trách |
|---|---|---|
| | | |
| | | |
| | | |

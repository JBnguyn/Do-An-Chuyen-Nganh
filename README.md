# H AUTO: Hệ thống bán và chăm sóc phụ tùng ô tô

Đồ án chuyên ngành: website bán phụ tùng ô tô kèm trang quản trị, trợ lý chat (trên web và Zalo) và ứng dụng desktop.

H AUTO không chỉ bán phụ tùng mà còn **chăm sóc xe cho khách**. Hệ thống biết khách đi xe gì, khách tả triệu chứng thì gợi ý nguyên nhân, và **tự nhắn Zalo nhắc khi xe tới hạn bảo dưỡng**.

---

## Mục lục

1. [Tính năng nổi bật](#tính-năng-nổi-bật)
2. [Chức năng theo vai trò](#chức-năng-theo-vai-trò)
3. [Công nghệ](#công-nghệ)
4. [Kiến trúc và cấu trúc thư mục](#kiến-trúc-và-cấu-trúc-thư-mục)
5. [Các luồng xử lý chính](#các-luồng-xử-lý-chính)
6. [Cơ sở dữ liệu](#cơ-sở-dữ-liệu)
7. [Cài đặt và chạy](#cài-đặt-và-chạy)
8. [Cấu hình](#cấu-hình)
9. [Tài khoản demo](#tài-khoản-demo)
10. [Kịch bản demo](#kịch-bản-demo)
11. [Kiểm thử](#kiểm-thử)
12. [Bảo mật](#bảo-mật)
13. [Xử lý sự cố thường gặp](#xử-lý-sự-cố-thường-gặp)
14. [Hạn chế và hướng phát triển](#hạn-chế-và-hướng-phát-triển)
15. [Tài liệu chi tiết](#tài-liệu-chi-tiết)
16. [Thành viên nhóm](#thành-viên-nhóm)

---

## Tính năng nổi bật

| | Tính năng | Mô tả ngắn |
|---|---|---|
| 🩺 | **Bot đoán bệnh xe theo triệu chứng** | Khách tả "phanh kêu ken két", "xe khó nổ", "máy nóng quá"... Bot trả lời mức độ nguy hiểm (🔴 nên dừng xe / 🟠 kiểm tra sớm / 🟢 theo dõi), nguyên nhân thường gặp, lời khuyên và phụ tùng hợp với xe của khách. Khách tả chung chung thì bot hỏi lại một câu. Bot đoán theo bảng triệu chứng soạn sẵn, không dùng AI, nên giải thích được từng câu trả lời. |
| 🔔 | **Bot Zalo tự nhắc bảo dưỡng** | Hệ thống ước tính ngày tới hạn (theo số km xe chạy mỗi ngày) và nhắn **một lần, trước khoảng 1 tuần** khi xe sắp tới mốc thay dầu, lọc gió, má phanh..., kèm ảnh phụ tùng hợp xe. Không nhắn hằng ngày. Khách trả lời "lấy cái thứ 1" để đặt hàng, "thay rồi" để ghi nhận đã bảo dưỡng, hoặc nhắn số km mới để bot tính lại lịch. |
| 🔗 | **Liên kết Zalo với tài khoản web** | Hai cách: khách tự lấy **mã 6 số** ở trang Xe của tôi rồi nhắn cho bot, hoặc **Admin liên kết thay khách** ngay trong Hộp thư (khách chỉ cần nhắn bot một tin bất kỳ). Bot nhắn báo cho khách khi liên kết xong. |
| 🚗 | **Xe của tôi & lịch bảo dưỡng** | Khách khai xe và số km. Hệ thống tính 11 hạng mục bảo dưỡng (quá hạn / sắp đến hạn), gợi ý combo phụ tùng đúng dòng xe. |
| 💬 | **Trợ lý chat chốt đơn** | Tư vấn theo giá và tồn kho thật, đặt hàng ngay trong khung chat, tra cứu đơn, tìm phụ tùng bằng ảnh (khi có khóa AI). Có chặn trường hợp AI tự bịa giá. |
| 📱 | **Bot Zalo** (Zalo Bot Manager) | Cùng một bộ xử lý với khung chat web. Gửi ảnh sản phẩm, gom các tin nhắn liên tiếp thành một lượt, hiện "đang soạn tin". Admin kết nối bot ngay trên trang quản trị, Bot Token được mã hóa trước khi lưu. Nút "Chat qua Zalo" trên web mở thẳng app Zalo. |
| 🧑‍💼 | **Hộp thư nhân viên** | Khách đòi gặp người thật hoặc khiếu nại thì cuộc trò chuyện chuyển cho nhân viên. Nhân viên trả lời trên web, tin đi tới cả web và Zalo. |
| 🌙 | **Giờ làm việc** | Ngoài giờ, bot xin lỗi rồi vẫn tự tư vấn và nhận đơn. Yêu cầu gặp nhân viên được ghi lại để nhân viên liên hệ khi vào ca. |

## Chức năng theo vai trò

### Khách hàng (web)
- Xem và tìm phụ tùng theo tên, mã phụ tùng, mã OEM, hãng, danh mục.
- Giỏ hàng, đặt hàng thanh toán khi nhận hàng (COD), theo dõi và hủy đơn.
- **Xe của tôi:** khai xe, cập nhật số km, xem lịch bảo dưỡng, liên kết Zalo.
- Chat với trợ lý: hỏi giá, tả triệu chứng, đặt hàng trong chat, gửi ảnh để tìm phụ tùng.

### Quản trị (Admin)
Trang quản trị dùng **menu dọc bên trái** chia nhóm (trên điện thoại là menu trượt):

| Nhóm | Chức năng |
|---|---|
| Bán hàng | Tổng quan doanh thu, xử lý đơn hàng, Hộp thư (trả lời khách, liên kết Zalo cho khách) |
| Kho hàng | Phụ tùng, nhập kho (tự cộng tồn), danh mục, hãng sản xuất, nhà cung cấp |
| Khách hàng | Tài khoản (sửa, đặt lại mật khẩu, khóa, xóa), thông báo (đơn mới, sắp hết hàng, khách cần hỗ trợ) |
| Bot và Zalo | Cấu hình bot (tên, xưng hô, giọng điệu, emoji, giờ làm việc, chính sách, FAQ, bật/tắt AI), kết nối Zalo, chạy nhắc bảo dưỡng |

### Ứng dụng desktop (WPF)
Đăng nhập, cửa hàng, giỏ hàng, đơn hàng của tôi. Dùng chung CSDL và tầng nghiệp vụ với web.

Bản đồ chức năng nào nằm ở file nào: [docs/chuc-nang.md](docs/chuc-nang.md).

## Công nghệ

| Phần | Công nghệ |
|---|---|
| Web | ASP.NET Core MVC + Razor Pages (.NET 10), Bootstrap 5.3, Bootstrap Icons |
| Desktop | WPF (.NET 10) |
| Dữ liệu | Entity Framework Core 10 (code-first, migration), SQL Server LocalDB |
| Đăng nhập, phân quyền | ASP.NET Core Identity (vai trò Admin / User) |
| Chat AI (tùy chọn) | Claude API của Anthropic (model `claude-haiku-5-5`). Không có khóa thì bot vẫn chạy bằng câu trả lời mẫu |
| Zalo | Zalo Bot API (Zalo Bot Manager), webhook + ngrok khi chạy trên máy |
| Chạy nền | `BackgroundService` của ASP.NET Core (job nhắc bảo dưỡng lúc 9:00) |
| Kiểm thử | xUnit + EF Core InMemory |

## Kiến trúc và cấu trúc thư mục

Hệ thống chia 3 tầng, tầng trên chỉ gọi xuống tầng dưới:

```
 web (MVC)        desktop (WPF)
      \              /
       business (Service: nghiệp vụ, quy tắc)
              |
       data (EF Core: entity, DbContext, migration)
              |
       SQL Server LocalDB
```

Luồng xử lý: **Controller (web / desktop) → Service (business) → DbContext (data)**. Controller không truy cập CSDL trực tiếp. Web và desktop dùng chung tầng `business` và `data`.

```
Do-An-Chuyen-Nganh/
├── web/                 AutoPartsManagement.Web
│   ├── Controllers/     xử lý từng trang (Shop, Checkout, Orders, Inbox, Zalo...)
│   ├── Views/           giao diện Razor; Shared/_Layout (Admin có menu dọc), _ShopLayout (cửa hàng)
│   ├── Services/        ChatAssistant (chatbot + Claude), ZaloBot, ZaloClient, ZaloReminders, ImageStorage
│   ├── Identity/        vai trò, tạo tài khoản mẫu
│   ├── Helpers/, Models/, ViewComponents/
│   └── wwwroot/         css, js, ảnh sản phẩm (uploads/)
├── desktop/             AutoPartsManagement.Desktop (WPF)
├── business/            AutoPartsManagement.Services
│   ├── Interfaces/      hợp đồng IxxxService
│   ├── Implementations/ OrderService, ImportService, MaintenanceService, ZaloCareService...
│   ├── Common/          quy tắc dùng chung: CarDiagnosis, ZaloCare, MaintenanceSchedule, BusinessHours, MoneyGuard...
│   └── Models/          DTO trả cho giao diện
├── data/                AutoPartsManagement.Data
│   ├── Models/          entity (Product, Order, UserVehicle, ChatConversation, ZaloAccountLink...)
│   ├── Context/         ApplicationDbContext
│   ├── Migrations/      lịch sử thay đổi CSDL
│   └── Seed/            dữ liệu mẫu
├── tests/               AutoPartsManagement.Tests (xUnit)
├── landing/             trang giới thiệu tĩnh
├── docs/                tài liệu đồ án
├── tools/               script PowerShell: build, chạy, test, cập nhật CSDL
└── AutoPartsManagement.slnx
```

Tên project (`.csproj`) và namespace vẫn là `AutoPartsManagement.*`, chỉ tên thư mục được rút gọn.

## Các luồng xử lý chính

| # | Luồng | Đi qua |
|---|---|---|
| 1 | Khách đặt hàng trên web | `CheckoutController` → `OrderService.PlaceOrderAsync` (kiểm tra tồn kho, trừ kho, tạo đơn và thông báo trong một transaction) |
| 2 | Admin nhập kho | `ImportsController` → `ImportService` (cộng tồn kho theo phiếu nhập) |
| 3 | Khách chat trên web | `ChatController` → `ChatAssistant` → đoán bệnh (`CarDiagnosis`) / chốt đơn (`ChatOrderFlow`) / Claude hoặc câu trả lời mẫu |
| 4 | Tin nhắn Zalo đến | `/zalo/webhook` → `ZaloController` → `ZaloBot` (gom tin, "đang soạn tin", trả lời tin nhắc) → dùng chung `ChatAssistant` |
| 5 | Nhắc bảo dưỡng | `ZaloReminderJob` (9:00 mỗi ngày) → `ZaloCareService.PlanRemindersAsync` → quy tắc `ZaloCare` → `ZaloReminderSender` gửi Zalo |

## Cơ sở dữ liệu

| Nhóm | Bảng |
|---|---|
| Hàng hóa | `Categories`, `Brands`, `Products` |
| Nhập hàng | `Suppliers`, `Imports`, `ImportDetails` |
| Bán hàng | `Customers`, `Orders`, `OrderDetails` |
| Bảo dưỡng xe | `UserVehicles`, `MaintenanceRecords`, `MaintenanceReminders` |
| Chatbot | `BotSettings`, `Faqs`, `ChatConversations`, `ConversationMessages` |
| Zalo | `ZaloBotConnections`, `ZaloAccountLinks` |
| Thông báo | `Notifications` |
| Tài khoản | các bảng `AspNet*` của ASP.NET Identity |

Sơ đồ quan hệ và lịch sử migration: [docs/co-so-du-lieu.md](docs/co-so-du-lieu.md).

## Cài đặt và chạy

### Yêu cầu
- [.NET SDK 10](https://dotnet.microsoft.com/download)
- SQL Server LocalDB (đi kèm Visual Studio, hoặc cài riêng từ bộ SQL Server Express)
- Windows (bắt buộc với app desktop WPF; web chạy được trên mọi hệ điều hành có SQL Server)
- Tùy chọn: công cụ EF (`dotnet tool install -g dotnet-ef`) nếu cần tạo migration mới

### Chạy web

```powershell
dotnet run --project web --launch-profile http
```

Mở http://localhost:5157. Lần chạy đầu, web tự tạo CSDL `AutoPartsManagementDb`, chạy migration và nạp dữ liệu mẫu cùng tài khoản demo.

### Các lệnh khác

| Việc | Lệnh | Hoặc dùng script |
|---|---|---|
| Build toàn bộ | `dotnet build` | `.\tools\build.ps1` |
| Chạy app desktop | `dotnet run --project desktop` | `.\tools\chay-desktop.ps1` |
| Chạy unit test | `dotnet test tests` | `.\tools\chay-test.ps1` |
| Cập nhật CSDL | `dotnet ef database update --project data --startup-project web` | `.\tools\cap-nhat-csdl.ps1` |
| Tạo migration mới | `dotnet ef migrations add TenMigration --project data --startup-project web` | `.\tools\them-migration.ps1 -Name TenMigration` |

Nếu PowerShell chặn chạy script, chạy một lần: `Set-ExecutionPolicy -Scope CurrentUser RemoteSigned`.

Hướng dẫn đầy đủ: [docs/huong-dan-chay.md](docs/huong-dan-chay.md).

## Cấu hình

Cấu hình chung nằm trong `web/appsettings.json`. **Khóa bí mật không ghi vào file này** mà đặt bằng User Secrets (chỉ lưu trên máy, không lên git).

| Khóa | Ý nghĩa | Mặc định |
|---|---|---|
| `ConnectionStrings:DefaultConnection` | Chuỗi kết nối SQL Server | LocalDB, CSDL `AutoPartsManagementDb` |
| `Anthropic:ApiKey` | Khóa Claude API (bí mật) | trống: bot dùng câu trả lời mẫu |
| `Anthropic:Model` | Model Claude | `claude-haiku-5-5` |
| `Anthropic:Version` | Phiên bản API | `2026-10-21` |
| `Zalo:BotToken`, `Zalo:WebhookSecret`, `Zalo:PublicBaseUrl` | Cách cấu hình Zalo cũ, chỉ dùng khi trang Admin chưa kết nối bot | trống |

### Bật trợ lý AI (Claude)

1. Tạo khóa tại [console.anthropic.com](https://console.anthropic.com) → **API Keys** (tài khoản cần có tín dụng).
2. Đặt khóa bằng User Secrets:
   ```powershell
   dotnet user-secrets set "Anthropic:ApiKey" "<khoa-cua-ban>" --project web
   ```
3. Khởi động lại web. Trong **Cấu hình bot**, bật **"Dùng AI để trả lời khách"**.

Tắt AI (hoặc không có khóa) thì bot vẫn tư vấn theo danh sách sản phẩm, FAQ, đoán bệnh và chốt đơn, chỉ không trò chuyện tự nhiên và không tìm được bằng ảnh.

### Kết nối bot Zalo

Tóm tắt (chi tiết ở [docs/zalo-bot.md](docs/zalo-bot.md)):
1. Tạo bot trong OA **Zalo Bot Manager** trên app Zalo để lấy **Bot Token**.
2. Mở đường hầm https: `ngrok http 5157`.
3. Đăng nhập Admin → **Zalo** → dán Bot Token và địa chỉ `https://...ngrok-free.app` → **Kết nối**.
4. Ngrok bản miễn phí đổi địa chỉ thì dán địa chỉ mới và bấm **Đăng ký lại**.

## Tài khoản demo

Được tạo tự động khi chạy lần đầu (`web/Identity/IdentitySeeder.cs`):

| Vai trò | Tên đăng nhập | Mật khẩu |
|---|---|---|
| Quản trị | `admin` (hoặc `admin1` … `admin5`) | `Admin@123` |
| Khách hàng | `user` | `User@123` |

Đây là tài khoản demo cho máy chạy thử. Khi đưa lên môi trường thật, cần đổi mật khẩu.

## Kịch bản demo

**Chuẩn bị:** web đang chạy, ngrok đang chạy, bot Zalo đã kết nối, khóa Claude đã đặt (nếu muốn demo AI).

1. **Xe của tôi:** đăng nhập `user`, thêm xe Vios 52.000 km, đánh dấu "Kiểm tra / thay má phanh" ở mốc 15.000 km. Xe hiện **quá hạn**.
2. **Đoán bệnh trên web:** mở khung chat, nhắn `phanh kêu ken két`. Bot báo mức độ, nguyên nhân và gợi ý má phanh hợp với Vios.
3. **Liên kết Zalo** (chọn một cách):
   - Khách tự làm: bấm **Lấy mã liên kết Zalo** rồi nhắn mã cho bot;
   - Admin làm thay: khách nhắn bot "hi", Admin vào **Hộp thư** → hội thoại Zalo → **Liên kết tài khoản** → chọn `user`.
4. **Nhắc bảo dưỡng:** đăng nhập `admin` → **Zalo** → tick **Bỏ qua giới hạn (để demo)** → **Chạy nhắc ngay**. Tin nhắc kèm ảnh má phanh tới Zalo.
5. **Chốt đơn trên Zalo:** nhắn `lấy cái thứ 1` → `lên đơn` → gửi họ tên, SĐT, địa chỉ. Đơn hiện ở **Đơn hàng** của Admin, chuông báo đơn mới.
6. **Ghi nhận bảo dưỡng:** nhắn `thay rồi` (bot ghi nhận), rồi `xe chạy 55.000 km` (bot cập nhật số km).
7. **Nhân viên hỗ trợ:** nhắn `gặp nhân viên`, Admin trả lời trong Hộp thư, tin tới Zalo. Bấm **Trả lại cho bot** khi xong.

> Lưu ý: khi hội thoại đang ở chế độ "Nhân viên đang chat", bot không tự trả lời. Bấm **Trả lại cho bot** trước khi demo các bước của bot.

## Kiểm thử

```powershell
dotnet test tests
```

171 ca kiểm thử (xUnit, CSDL InMemory nên không đụng tới SQL Server thật), gồm:

| Nhóm | Kiểm tra |
|---|---|
| Đơn hàng, nhập kho | Đặt hàng, trừ và hoàn tồn kho, hủy đơn, nhập kho cộng tồn, thông báo sắp hết hàng |
| Tổng quan | Doanh thu, thống kê |
| Bảo dưỡng | Lịch 11 hạng mục, quá hạn / sắp đến hạn, cập nhật số km |
| Chăm sóc xe | Đoán bệnh theo triệu chứng, ước tính ngày tới hạn, quy tắc chỉ nhắc một lần, giới hạn mỗi tuần, khung giờ gửi |
| Zalo | Đọc webhook, gom tin, chia ảnh và chữ, liên kết bằng mã, Admin liên kết thay khách, tìm tài khoản |
| Cấu hình bot, giờ làm việc | Xưng hô, giờ làm việc, ngoài giờ |
| Tài khoản | Thống kê hoạt động, dọn dữ liệu khi xóa tài khoản |

## Bảo mật

- Phân quyền theo vai trò: mọi trang quản trị yêu cầu `[Authorize(Roles = Admin)]`.
- Form dùng chống giả mạo yêu cầu (`ValidateAntiForgeryToken`).
- Khóa Claude đặt trong User Secrets, không ghi vào mã nguồn.
- Bot Token Zalo được **mã hóa** bằng ASP.NET Data Protection trước khi lưu vào CSDL. Web tắt log HttpClient của Zalo để token (nằm trong URL) không lọt ra log.
- Webhook Zalo kiểm tra header `X-Bot-Api-Secret-Token`; sai hoặc thiếu thì trả 403.
- Chatbot chặn câu trả lời AI có **số tiền không khớp giá thật** (`MoneyGuard`).
- Không cho liên kết Zalo của khách với tài khoản Admin.

## Xử lý sự cố thường gặp

| Hiện tượng | Nguyên nhân và cách xử lý |
|---|---|
| Build báo `file is locked by AutoPartsManagement.Web` | Web cũ vẫn đang chạy. Dừng nó (Ctrl+C hoặc `Stop-Process -Id <mã>`), rồi chạy lại. |
| Bot luôn trả lời theo câu mẫu | Chưa có khóa Claude, khóa sai (lỗi 401 trong log) hoặc AI đang tắt trong Cấu hình bot. |
| Bot Zalo không trả lời | Ngrok đã tắt hoặc đổi địa chỉ (bấm **Đăng ký lại**), hoặc hội thoại đang ở chế độ nhân viên (bấm **Trả lại cho bot**). |
| "Chạy nhắc ngay" báo không có xe nào | Chưa có khách liên kết Zalo, hoặc xe chưa có hạng mục nào còn ≤ 7 ngày tới hạn. |
| Không kết nối được CSDL | Kiểm tra LocalDB: `SqlLocalDB info MSSQLLocalDB`, khởi động bằng `SqlLocalDB start MSSQLLocalDB`. |
| Cảnh báo NU1902 / NU1903 khi build | Một số gói `System.Security.Cryptography.*` có lỗ hổng đã công bố; không làm hỏng build, nên nâng cấp gói. |

## Hạn chế và hướng phát triển

**Hạn chế hiện tại**
- **Đặt hàng đồng thời:** đặt hàng chạy trong transaction, nhưng hai khách đặt đúng cùng lúc món cuối cùng vẫn có thể cùng thành công (bán vượt tồn kho). Cách khắc phục: kiểm soát đồng thời bằng `RowVersion` hoặc câu lệnh trừ kho có điều kiện `WHERE Stock >= qty`.
- **Hiểu ý khách bằng từ khóa** khi không dùng AI: câu tả nhiều triệu chứng chỉ được nhận một triệu chứng; "thay rồi" khi chưa có tin nhắc bị hiểu thành tìm sản phẩm.
- **Tìm kiếm** dùng `LIKE '%...%'`, bảng `Products` chưa có chỉ mục: sẽ chậm khi có hàng trăm nghìn sản phẩm.
- **Ảnh sản phẩm** lưu trong thư mục web; **LocalDB** giới hạn 10 GB: chỉ phù hợp chạy thử.
- App desktop dùng chung một số file của project web (`Identity/`), hai project còn phụ thuộc nhau.

**Hướng phát triển**
- Thêm chỉ mục, Full-Text Search cho tìm kiếm; nhập sản phẩm hàng loạt từ Excel/CSV.
- Lưu ảnh trên kho lưu trữ đối tượng (Azure Blob / S3) + CDN, tự nén ảnh khi tải lên.
- Cho Claude **gọi công cụ** (tìm sản phẩm, tra đơn) thay vì đoán ý bằng từ khóa; bộ câu hỏi mẫu để **đánh giá** chất lượng bot sau mỗi lần sửa.
- Bảng "phụ tùng lắp được cho xe nào" để gợi ý chính xác theo đời xe.
- Thanh toán trực tuyến, đưa lên máy chủ thật (SQL Server / Azure SQL, tên miền https cố định thay cho ngrok).

## Tài liệu chi tiết

| Tài liệu | Nội dung |
|---|---|
| [docs/kien-truc.md](docs/kien-truc.md) | Các tầng, project nào phụ thuộc project nào |
| [docs/chuc-nang.md](docs/chuc-nang.md) | Mỗi chức năng nằm ở file nào |
| [docs/co-so-du-lieu.md](docs/co-so-du-lieu.md) | Sơ đồ quan hệ, lịch sử migration |
| [docs/huong-dan-chay.md](docs/huong-dan-chay.md) | Cài đặt, chạy, script trong `tools/` |
| [docs/zalo-bot.md](docs/zalo-bot.md) | Bot Zalo, liên kết tài khoản, nhắc bảo dưỡng |

## Thành viên nhóm

| Thành viên | MSSV | Phụ trách |
|---|---|---|
| | | |
| | | |
| | | |

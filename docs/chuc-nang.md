# Bản đồ chức năng

Mỗi chức năng đi theo luồng: **Controller (Web) → Service → Model (Data)**.
Tiền tố đường dẫn: `Web/` = thư mục `web/`, `Svc/` = thư mục `business/`, `Data/` = thư mục `data/`.

## 1. Quản trị (Admin)

| Chức năng | Controller / View | Service | Model |
|---|---|---|---|
| Tổng quan, thống kê | `Web/Controllers/DashboardController.cs`, `Web/Views/Dashboard` | `Svc/Implementations/DashboardService.cs` | — (tổng hợp từ Order, Product) |
| Sản phẩm | `ProductsController.cs`, `Views/Products` | `ProductService.cs` | `Product.cs` |
| Danh mục | `CategoriesController.cs`, `Views/Categories` | `CategoryService.cs` | `Category.cs` |
| Thương hiệu | `BrandsController.cs`, `Views/Brands` | `BrandService.cs` | `Brand.cs` |
| Nhà cung cấp | `SuppliersController.cs`, `Views/Suppliers` | `SupplierService.cs` | `Supplier.cs` |
| Nhập hàng | `ImportsController.cs`, `Views/Imports` | `ImportService.cs` | `Import.cs`, `ImportDetail.cs` |
| Đơn hàng | `OrdersController.cs`, `Views/Orders` | `OrderService.cs` | `Order.cs`, `OrderDetail.cs`, `Customer.cs` |
| Thông báo | `NotificationsController.cs`, `Views/Notifications` | `NotificationService.cs` | `Notification.cs` |
| Hộp thư nhân viên (hội thoại chat) | `InboxController.cs`, `Views/Inbox` | `ConversationService.cs` | `ChatConversation.cs`, `ConversationMessage.cs` |
| Cấu hình chatbot | `BotSettingsController.cs`, `Views/BotSettings` | `BotSettingService.cs`, `FaqService.cs` | `BotSetting.cs`, `Faq.cs` |
| Quản lý tài khoản (xem, sửa, đặt lại mật khẩu, khóa, xóa) | `UsersController.cs`, `Views/Users` | `UserAccountService.cs` + ASP.NET Identity `UserManager` | `AspNetUsers`, `Customer.cs`, `UserVehicle.cs` |

## 2. Khách hàng (User)

| Chức năng | Controller / View | Service | Model |
|---|---|---|---|
| Cửa hàng, xem sản phẩm | `ShopController.cs`, `Views/Shop` | `ProductService.cs` | `Product.cs` |
| Thanh toán | `CheckoutController.cs`, `Views/Checkout` | `OrderService.cs` | `Order.cs` |
| Đơn hàng của tôi | `MyOrdersController.cs`, `Views/MyOrders` | `OrderService.cs` | `Order.cs` |
| Xe của tôi, lịch bảo dưỡng | `MaintenanceController.cs`, `Views/Maintenance` | `MaintenanceService.cs`, `Common/MaintenanceSchedule.cs` | `UserVehicle.cs`, `MaintenanceRecord.cs` |
| Chatbot tư vấn + chốt đơn trong chat | `ChatController.cs`, `Web/Services/ChatAssistant.cs` | `ChatOrderFlow.cs`, `ConversationService.cs`, `Common/ChatText.cs`, `Common/CustomerInfoParser.cs` | `ChatConversation.cs` |
| Bot Zalo - Zalo Bot Manager (xem [zalo-bot.md](zalo-bot.md)) | `ZaloController.cs`, `Views/Zalo`, `Web/Services/ZaloClient.cs`, `Web/Services/ZaloBot.cs`, `Web/Services/ZaloConnectionStore.cs` | `Common/Zalo.cs`, `ConversationService.cs` | `ChatConversation.cs` (Channel), `ZaloBotConnection.cs` |
| Bot đoán bệnh xe theo triệu chứng | `Web/Services/ChatAssistant.cs` (DiagnoseAsync) | `Common/CarDiagnosis.cs` | - |
| Bot Zalo tự nhắc bảo dưỡng + liên kết tài khoản | `MaintenanceController.cs` (ZaloLinkCode), `ZaloController.cs` (RunReminders), `Web/Services/ZaloReminders.cs` | `ZaloCareService.cs`, `Common/ZaloCare.cs`, `Common/MaintenanceReminderText.cs` | `ZaloAccountLink.cs`, `MaintenanceReminder.cs` |
| Đăng nhập / đăng ký | `Web/Areas/Identity/Pages/Account` | ASP.NET Identity | `Web/Identity/*` |

## 3. Ứng dụng Desktop (WPF) — thư mục `desktop/`

| Chức năng | File |
|---|---|
| Đăng nhập | `Views/LoginWindow.xaml`, `Infrastructure/AuthService.cs`, `Infrastructure/Session.cs` |
| Cửa hàng | `Pages/ShopPage.xaml` |
| Giỏ hàng | `Pages/CartPage.xaml`, `Infrastructure/Cart.cs` |
| Đơn hàng của tôi | `Pages/MyOrdersPage.xaml` |
| Khởi tạo DI, cấu hình | `Infrastructure/AppHost.cs`, `appsettings.json` |

## 4. Kiểm thử — thư mục `tests/`

| File test | Kiểm tra service |
|---|---|
| `OrderServiceTests.cs` | `OrderService` |
| `ImportServiceTests.cs` | `ImportService` |
| `DashboardServiceTests.cs` | `DashboardService` |
| `MaintenanceServiceTests.cs` | `MaintenanceService` |
| `NotificationTests.cs` | `NotificationService` |
| `BotSettingServiceTests.cs` | `BotSettingService` |

## Thêm chức năng mới — làm theo thứ tự

1. Thêm entity vào `Data/Models/` và `DbSet` trong `Data/Context/ApplicationDbContext.cs`.
2. Tạo migration: `tools/them-migration.ps1 -Name TenMigration`.
3. Thêm `IxxxService` vào `Svc/Interfaces/` và lớp xử lý vào `Svc/Implementations/`.
4. Đăng ký service trong `Web/Program.cs` (và `Desktop/Infrastructure/AppHost.cs` nếu desktop dùng).
5. Thêm Controller + View trong `Web/`.
6. Viết test trong `tests/`.

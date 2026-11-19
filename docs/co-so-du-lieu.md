# Cơ sở dữ liệu

- Hệ quản trị: SQL Server LocalDB, tên CSDL `AutoPartsManagementDb` (chuỗi kết nối trong `AutoPartsManagement.Web/appsettings.json`).
- ORM: Entity Framework Core 10, code-first.
- Khi web khởi động, `DbSeeder.SeedAsync` tạo dữ liệu mẫu và `IdentitySeeder.SeedAsync` tạo vai trò + tài khoản mẫu.

## Các bảng nghiệp vụ

```mermaid
erDiagram
    Category ||--o{ Product : "có"
    Brand ||--o{ Product : "có"
    Supplier ||--o{ Import : "cung cấp"
    Import ||--o{ ImportDetail : "gồm"
    Product ||--o{ ImportDetail : "được nhập"
    Customer ||--o{ Order : "đặt"
    Order ||--o{ OrderDetail : "gồm"
    Product ||--o{ OrderDetail : "được bán"
    UserVehicle ||--o{ MaintenanceRecord : "bảo dưỡng"
    ChatConversation ||--o{ ConversationMessage : "gồm"
```

| Nhóm | Bảng |
|---|---|
| Hàng hoá | `Categories`, `Brands`, `Products` |
| Nhập hàng | `Suppliers`, `Imports`, `ImportDetails` |
| Bán hàng | `Customers`, `Orders`, `OrderDetails` |
| Bảo dưỡng xe | `UserVehicles`, `MaintenanceRecords` |
| Thông báo | `Notifications` |
| Chatbot | `BotSettings`, `Faqs`, `ChatConversations`, `ConversationMessages` |
| Tài khoản | các bảng `AspNet*` của ASP.NET Identity |

Chi tiết cột xem trong `AutoPartsManagement.Data/Models/`.

## Lịch sử migration

| Migration | Nội dung |
|---|---|
| `InitialCreate` | Tạo các bảng ban đầu |
| `AddCustomerUserId` | Liên kết khách hàng với tài khoản đăng nhập |
| `AddVehicleMaintenance` | Xe của khách và lịch bảo dưỡng |
| `RestockProducts` | Bổ sung tồn kho sản phẩm |
| `AddProductOrigin` | Thêm xuất xứ sản phẩm |
| `AddNotifications` | Bảng thông báo |
| `AddBotSettings` | Cấu hình chatbot |
| `AddChatbot` | Lưu hội thoại chatbot |

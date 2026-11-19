# Kiến trúc hệ thống

Hệ thống chia làm 3 tầng. Tầng trên chỉ gọi xuống tầng dưới, không gọi ngược lên.

```mermaid
flowchart TD
    Web["AutoPartsManagement.Web<br/>ASP.NET Core MVC (Admin + khách hàng)"]
    Desktop["AutoPartsManagement.Desktop<br/>WPF (khách hàng mua hàng)"]
    Services["AutoPartsManagement.Services<br/>Nghiệp vụ (Interfaces + Implementations)"]
    Data["AutoPartsManagement.Data<br/>EF Core: Models, DbContext, Migrations, Seed"]
    DB[("SQL Server LocalDB<br/>AutoPartsManagementDb")]
    Tests["AutoPartsManagement.Tests<br/>xUnit + EF InMemory"]

    Web --> Services
    Desktop --> Services
    Desktop --> Data
    Services --> Data
    Data --> DB
    Tests --> Services
    Tests --> Data
```

## Vai trò từng project

| Project | Thư mục | Chứa gì |
|---|---|---|
| **Data** | `AutoPartsManagement.Data/` | `Models/` (entity), `Context/ApplicationDbContext.cs`, `Migrations/`, `Seed/DbSeeder.cs` (dữ liệu mẫu) |
| **Services** | `AutoPartsManagement.Services/` | `Interfaces/` (hợp đồng `IxxxService`), `Implementations/` (xử lý nghiệp vụ), `Models/` (DTO trả cho giao diện), `Common/` (hàm dùng chung: `ServiceResult`, `PagedResult`, `MoneyGuard`, `InventoryRules`…) |
| **Web** | `AutoPartsManagement.Web/` | `Controllers/`, `Views/`, `Models/` (ViewModel), `Helpers/` (định dạng hiển thị), `ViewComponents/` (badge, widget), `Identity/` (vai trò, seed tài khoản), `Services/` (chat AI, lưu ảnh), `Areas/Identity` (đăng nhập/đăng ký) |
| **Desktop** | `AutoPartsManagement.Desktop/` | `Views/` (cửa sổ), `Pages/` (trang trong cửa sổ chính), `Infrastructure/` (DI, phiên đăng nhập, giỏ hàng) |
| **Tests** | `AutoPartsManagement.Tests/` | Unit test cho các service, `TestDb.cs` tạo CSDL InMemory |

## Quy ước

- Controller **không** truy cập `ApplicationDbContext` trực tiếp, luôn đi qua `IxxxService`.
- Service trả về `ServiceResult` để báo thành công/lỗi kèm thông báo tiếng Việt.
- Phân quyền bằng `[Authorize(Roles = AppRoles.Admin)]`; có 2 vai trò: `Admin` (quản trị) và `User` (khách hàng).
- Ảnh sản phẩm lưu trong `AutoPartsManagement.Web/wwwroot`; app Desktop đọc chung thư mục này (xem `Infrastructure/Converters.cs`).

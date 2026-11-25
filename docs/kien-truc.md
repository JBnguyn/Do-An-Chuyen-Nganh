# Kiến trúc hệ thống

Hệ thống chia làm 3 tầng. Tầng trên chỉ gọi xuống tầng dưới, không gọi ngược lên.

```mermaid
flowchart TD
    Web["web/ — AutoPartsManagement.Web<br/>ASP.NET Core MVC (Admin + khách hàng)"]
    Desktop["desktop/ — AutoPartsManagement.Desktop<br/>WPF (khách hàng mua hàng)"]
    Services["business/ — AutoPartsManagement.Services<br/>Nghiệp vụ (Interfaces + Implementations)"]
    Data["data/ — AutoPartsManagement.Data<br/>EF Core: Models, DbContext, Migrations, Seed"]
    DB[("SQL Server LocalDB<br/>AutoPartsManagementDb")]
    Tests["tests/ — AutoPartsManagement.Tests<br/>xUnit + EF InMemory"]

    Web --> Services
    Desktop --> Services
    Desktop --> Data
    Services --> Data
    Data --> DB
    Tests --> Services
    Tests --> Data
```

## Thư mục gốc

```
Do-An-Chuyen-Nganh/
├── web/        website: cửa hàng (Shop), quản trị (Admin), đăng nhập
├── desktop/    ứng dụng Windows (WPF) cho khách hàng
├── business/   xử lý nghiệp vụ (các service)
├── data/       cơ sở dữ liệu: entity, DbContext, migration, dữ liệu mẫu
├── tests/      unit test
├── landing/    trang giới thiệu tĩnh (index.html, logo, trailer)
├── docs/       tài liệu đồ án
├── tools/      script chạy, build, test, migrate
└── AutoPartsManagement.slnx
```

Tên project (.csproj) và namespace vẫn giữ là `AutoPartsManagement.*`, chỉ tên thư mục được rút gọn.

## Vai trò từng project

| Project | Thư mục | Chứa gì |
|---|---|---|
| **Data** | `data/` | `Models/` (entity), `Context/ApplicationDbContext.cs`, `Migrations/`, `Seed/DbSeeder.cs` (dữ liệu mẫu) |
| **Services** (nghiệp vụ) | `business/` | `Interfaces/` (hợp đồng `IxxxService`), `Implementations/` (xử lý nghiệp vụ), `Models/` (DTO trả cho giao diện), `Common/` (hàm dùng chung: `ServiceResult`, `PagedResult`, `MoneyGuard`, `InventoryRules`…) |
| **Web** (website + shop + quản trị) | `web/` | `Controllers/`, `Views/`, `Models/` (ViewModel), `Helpers/` (định dạng hiển thị), `ViewComponents/` (badge, widget), `Identity/` (vai trò, seed tài khoản), `Services/` (chat AI, lưu ảnh), `Areas/Identity` (đăng nhập/đăng ký) |
| **Desktop** | `desktop/` | `Views/` (cửa sổ), `Pages/` (trang trong cửa sổ chính), `Infrastructure/` (DI, phiên đăng nhập, giỏ hàng) |
| **Tests** | `tests/` | Unit test cho các service, `TestDb.cs` tạo CSDL InMemory |

## Quy ước

- Controller **không** truy cập `ApplicationDbContext` trực tiếp, luôn đi qua `IxxxService`.
- Service trả về `ServiceResult` để báo thành công/lỗi kèm thông báo tiếng Việt.
- Phân quyền bằng `[Authorize(Roles = AppRoles.Admin)]`; có 2 vai trò: `Admin` (quản trị) và `User` (khách hàng).
- Ảnh sản phẩm lưu trong `web/wwwroot`; app Desktop đọc chung thư mục này (xem `Infrastructure/Converters.cs`).

# Hướng dẫn chạy

## Yêu cầu

- .NET SDK 10
- SQL Server LocalDB (đi kèm Visual Studio)
- Công cụ EF: `dotnet tool install -g dotnet-ef`

## Các lệnh (chạy từ thư mục gốc của đồ án, trong PowerShell)

| Việc cần làm | Lệnh |
|---|---|
| Build toàn bộ | `.\tools\build.ps1` |
| Chạy web (http://localhost:5157) | `.\tools\chay-web.ps1` |
| Chạy app desktop | `.\tools\chay-desktop.ps1` |
| Chạy unit test | `.\tools\chay-test.ps1` |
| Cập nhật CSDL theo migration mới nhất | `.\tools\cap-nhat-csdl.ps1` |
| Tạo migration mới | `.\tools\them-migration.ps1 -Name TenMigration` |

Nếu PowerShell chặn chạy script, chạy một lần:

```powershell
Set-ExecutionPolicy -Scope CurrentUser RemoteSigned
```

## Tài khoản mẫu

Tài khoản Admin/User mẫu được tạo trong `web/Identity/IdentitySeeder.cs`.

## Trang giới thiệu

Trang giới thiệu tĩnh nằm ở `landing/index.html` (bản cũ: `landing/index-ban-cu.html`) (mở trực tiếp bằng trình duyệt).

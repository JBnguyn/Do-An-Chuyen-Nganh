using AutoPartsManagement.Services.Interfaces;
using Microsoft.AspNetCore.Identity;

namespace AutoPartsManagement.Web.Models;

/// <summary>Bộ lọc ở trang Quản lý tài khoản.</summary>
public enum UserFilter
{
    All = 0,
    Customers = 1,
    Admins = 2,
    Locked = 3
}

/// <summary>Một tài khoản trên trang Quản lý tài khoản.</summary>
/// <param name="Protected">Tài khoản Admin cố định hoặc đang đăng nhập: không khóa / xóa được.</param>
public record UserRow(IdentityUser User, bool IsAdmin, bool IsLocked, bool Protected, UserActivity Activity);

using System.Security.Claims;
using AutoPartsManagement.Services.Common;
using AutoPartsManagement.Services.Interfaces;
using AutoPartsManagement.Web.Identity;
using AutoPartsManagement.Web.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace AutoPartsManagement.Web.Controllers;

/// <summary>
/// Quản lý tài khoản (chỉ Admin): xem mọi tài khoản, sửa email / số điện thoại, đặt lại mật khẩu,
/// khóa / mở khóa, xóa tài khoản khách. Tài khoản Admin cố định và tài khoản đang đăng nhập không khóa / xóa được.
/// </summary>
[Authorize(Roles = AppRoles.Admin)]
public class UsersController : Controller
{
    private const int PageSize = 15;

    private readonly UserManager<IdentityUser> _users;
    private readonly IUserAccountService _accounts;
    private readonly ILogger<UsersController> _logger;

    public UsersController(UserManager<IdentityUser> users, IUserAccountService accounts, ILogger<UsersController> logger)
    {
        _users = users;
        _accounts = accounts;
        _logger = logger;
    }

    private string CurrentUserId => User.FindFirstValue(ClaimTypes.NameIdentifier)!;

    // GET: /Users?search=...&filter=locked&page=2
    public async Task<IActionResult> Index(string? search, UserFilter filter = UserFilter.All, int page = 1)
    {
        var adminIds = (await _users.GetUsersInRoleAsync(AppRoles.Admin)).Select(u => u.Id).ToHashSet();

        IQueryable<IdentityUser> query = _users.Users;
        if (!string.IsNullOrWhiteSpace(search))
        {
            var s = search.Trim();
            query = query.Where(u => (u.UserName != null && u.UserName.Contains(s))
                                     || (u.Email != null && u.Email.Contains(s))
                                     || (u.PhoneNumber != null && u.PhoneNumber.Contains(s)));
        }
        var now = DateTimeOffset.UtcNow;
        query = filter switch
        {
            UserFilter.Customers => query.Where(u => !adminIds.Contains(u.Id)),
            UserFilter.Admins => query.Where(u => adminIds.Contains(u.Id)),
            UserFilter.Locked => query.Where(u => u.LockoutEnd != null && u.LockoutEnd > now),
            _ => query
        };

        var paged = await query.OrderBy(u => u.UserName).ToPagedResultAsync(page, PageSize);
        var activity = await _accounts.GetActivityAsync(paged.Items.Select(u => u.Id).ToList());
        var rows = paged.Items.Select(u => ToRow(u, adminIds, activity)).ToList();

        ViewData["Search"] = search;
        ViewData["Filter"] = filter;
        ViewData["Counts"] = new Dictionary<UserFilter, int>
        {
            [UserFilter.All] = await _users.Users.CountAsync(),
            [UserFilter.Admins] = adminIds.Count,
            [UserFilter.Locked] = await _users.Users.CountAsync(u => u.LockoutEnd != null && u.LockoutEnd > now)
        };
        return View(new PagedResult<UserRow>(rows, paged.PageIndex, paged.PageSize, paged.TotalCount));
    }

    // GET: /Users/Details/{id}
    public async Task<IActionResult> Details(string id)
    {
        var user = await _users.FindByIdAsync(id);
        if (user == null) return NotFound();
        var adminIds = (await _users.GetUsersInRoleAsync(AppRoles.Admin)).Select(u => u.Id).ToHashSet();
        var activity = await _accounts.GetActivityAsync(new[] { user.Id });
        return View(ToRow(user, adminIds, activity));
    }

    // POST: /Users/Edit/{id}   (form: email, phone)
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Edit(string id, string? email, string? phone)
    {
        var user = await _users.FindByIdAsync(id);
        if (user == null) return NotFound();

        email = string.IsNullOrWhiteSpace(email) ? null : email.Trim();
        phone = string.IsNullOrWhiteSpace(phone) ? null : phone.Trim();
        if (email != null && !new System.ComponentModel.DataAnnotations.EmailAddressAttribute().IsValid(email))
            return Fail(id, "Email không hợp lệ.");
        if (phone != null && !System.Text.RegularExpressions.Regex.IsMatch(phone, @"^\+?[0-9 .]{8,15}$"))
            return Fail(id, "Số điện thoại không hợp lệ.");

        var r1 = await _users.SetEmailAsync(user, email);
        var r2 = await _users.SetPhoneNumberAsync(user, phone);
        if (!r1.Succeeded || !r2.Succeeded) return Fail(id, Errors(r1, r2));

        TempData["Success"] = $"Đã cập nhật thông tin tài khoản {user.UserName}.";
        return RedirectToAction(nameof(Details), new { id });
    }

    // POST: /Users/ResetPassword/{id}   (form: newPassword) -> Admin đặt mật khẩu mới cho khách quên mật khẩu
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> ResetPassword(string id, string? newPassword)
    {
        var user = await _users.FindByIdAsync(id);
        if (user == null) return NotFound();
        if (await IsProtectedAsync(user)) return Fail(id, "Không đặt lại mật khẩu tài khoản Admin ở đây (Admin tự đổi ở trang Hồ sơ).");
        if (string.IsNullOrWhiteSpace(newPassword)) return Fail(id, "Vui lòng nhập mật khẩu mới.");

        var token = await _users.GeneratePasswordResetTokenAsync(user);
        var result = await _users.ResetPasswordAsync(user, token, newPassword);
        if (!result.Succeeded) return Fail(id, Errors(result));

        await _users.UpdateSecurityStampAsync(user); // đăng xuất các phiên đang đăng nhập
        _logger.LogInformation("Admin {Admin} đặt lại mật khẩu tài khoản {User}", User.Identity?.Name, user.UserName);
        TempData["Success"] = $"Đã đặt mật khẩu mới cho {user.UserName}. Hãy báo mật khẩu này cho khách.";
        return RedirectToAction(nameof(Details), new { id });
    }

    // POST: /Users/Lock/{id}  -> khóa: không đăng nhập được (web và desktop), phiên đang mở bị đăng xuất
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Lock(string id, string? returnUrl)
    {
        var user = await _users.FindByIdAsync(id);
        if (user == null) return NotFound();
        if (await IsProtectedAsync(user)) return Fail(id, "Không thể khóa tài khoản Admin hoặc tài khoản bạn đang dùng.", returnUrl);

        await _users.SetLockoutEnabledAsync(user, true);
        await _users.SetLockoutEndDateAsync(user, DateTimeOffset.MaxValue);
        await _users.UpdateSecurityStampAsync(user);
        _logger.LogInformation("Admin {Admin} khóa tài khoản {User}", User.Identity?.Name, user.UserName);
        TempData["Success"] = $"Đã khóa tài khoản {user.UserName}.";
        return Back(id, returnUrl);
    }

    // POST: /Users/Unlock/{id}
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Unlock(string id, string? returnUrl)
    {
        var user = await _users.FindByIdAsync(id);
        if (user == null) return NotFound();

        await _users.SetLockoutEndDateAsync(user, null);
        await _users.ResetAccessFailedCountAsync(user);
        TempData["Success"] = $"Đã mở khóa tài khoản {user.UserName}.";
        return Back(id, returnUrl);
    }

    // POST: /Users/Delete/{id}  -> xóa tài khoản; đơn hàng giữ lại làm lịch sử bán hàng
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Delete(string id)
    {
        var user = await _users.FindByIdAsync(id);
        if (user == null) return NotFound();
        if (await IsProtectedAsync(user)) return Fail(id, "Không thể xóa tài khoản Admin hoặc tài khoản bạn đang dùng.");

        var summary = await _accounts.DeleteUserDataAsync(user.Id);
        var result = await _users.DeleteAsync(user);
        if (!result.Succeeded) return Fail(id, Errors(result));

        _logger.LogInformation("Admin {Admin} xóa tài khoản {User}", User.Identity?.Name, user.UserName);
        TempData["Success"] = $"Đã xóa tài khoản {user.UserName}: xóa {summary.VehiclesDeleted} xe, {summary.ConversationsDeleted} cuộc trò chuyện" +
                              (summary.ZaloUnlinked ? ", liên kết Zalo" : "") +
                              $"; giữ lại {summary.OrdersKept} đơn hàng trong lịch sử bán hàng.";
        return RedirectToAction(nameof(Index));
    }

    /// <summary>Tài khoản Admin cố định và tài khoản đang đăng nhập: không khóa / xóa / đặt lại mật khẩu ở đây.</summary>
    private async Task<bool> IsProtectedAsync(IdentityUser user) =>
        user.Id == CurrentUserId
        || IdentitySeeder.AdminUserNames.Contains(user.UserName, StringComparer.OrdinalIgnoreCase)
        || await _users.IsInRoleAsync(user, AppRoles.Admin);

    private UserRow ToRow(IdentityUser u, HashSet<string> adminIds, Dictionary<string, UserActivity> activity)
    {
        var isAdmin = adminIds.Contains(u.Id);
        return new UserRow(u, isAdmin,
            u.LockoutEnd != null && u.LockoutEnd > DateTimeOffset.UtcNow,
            isAdmin || u.Id == CurrentUserId || IdentitySeeder.AdminUserNames.Contains(u.UserName, StringComparer.OrdinalIgnoreCase),
            activity.GetValueOrDefault(u.Id) ?? new UserActivity(0, 0, 0, false, null, null));
    }

    private IActionResult Fail(string id, string message, string? returnUrl = null)
    {
        TempData["Error"] = message;
        return Back(id, returnUrl);
    }

    private IActionResult Back(string id, string? returnUrl) =>
        !string.IsNullOrEmpty(returnUrl) && Url.IsLocalUrl(returnUrl)
            ? LocalRedirect(returnUrl)
            : RedirectToAction(nameof(Details), new { id });

    private static string Errors(params IdentityResult[] results) =>
        string.Join(" ", results.SelectMany(r => r.Errors).Select(e => e.Description));
}

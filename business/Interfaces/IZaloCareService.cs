using AutoPartsManagement.Data.Models;
using AutoPartsManagement.Services.Common;
using AutoPartsManagement.Services.Models;

namespace AutoPartsManagement.Services.Interfaces;

/// <summary>Một hạng mục cần nhắc và ngày dự kiến tới hạn.</summary>
public record ReminderItem(MaintenanceStatus Status, DateTime DueDate);

/// <summary>Một xe cần nhắc bảo dưỡng qua Zalo: gửi cho ai, những hạng mục nào, gợi ý phụ tùng nào.</summary>
public record ReminderPlan(ZaloAccountLink Link, UserVehicle Vehicle, List<ReminderItem> Items, List<Product> Suggestions);

/// <summary>Tài khoản khách để Admin chọn khi liên kết Zalo (ở Hộp thư).</summary>
public record LinkableAccount(string UserId, string UserName, string? CustomerName, string? Phone, int Vehicles, string? LinkedZaloName);

/// <summary>
/// "Chăm sóc xe qua Zalo": liên kết tài khoản web với Zalo, tìm xe tới hạn bảo dưỡng để bot tự nhắc,
/// ghi lại lịch sử nhắc, và xử lý khi khách trả lời ("thay rồi", số km mới).
/// </summary>
public interface IZaloCareService
{
    Task<ZaloAccountLink?> GetLinkByUserAsync(string userId);
    Task<ZaloAccountLink?> GetLinkByChatAsync(string chatId);

    /// <summary>Liên kết tài khoản web với chat Zalo (thay liên kết cũ của cả hai bên nếu có).</summary>
    Task LinkAsync(string userId, string chatId, string? zaloName);

    Task UnlinkAsync(string userId);

    /// <summary>
    /// Admin liên kết thay khách: nối chat Zalo (khách đã nhắn bot ít nhất một tin) với tài khoản khách.
    /// Không cho liên kết với tài khoản Admin hoặc tài khoản không tồn tại.
    /// </summary>
    Task<ServiceResult> AdminLinkAsync(string userId, string chatId, string? zaloName);

    /// <summary>Hủy liên kết của một chat Zalo (Admin chọn nhầm tài khoản).</summary>
    Task<ServiceResult> UnlinkChatAsync(string chatId);

    /// <summary>
    /// Tìm tài khoản khách (không gồm Admin) theo tên đăng nhập, email, tên hoặc số điện thoại nhận hàng.
    /// Không nhập gì thì trả các tài khoản mới nhất.
    /// </summary>
    Task<List<LinkableAccount>> SearchAccountsAsync(string? term, int take = 10);

    Task<int> CountLinksAsync();

    /// <summary>
    /// Các xe (của khách đã liên kết Zalo) có hạng mục còn khoảng <see cref="ZaloCare.DaysBefore"/> ngày nữa tới hạn
    /// (hoặc đã quá hạn) mà chưa nhắc lần nào cho lần tới hạn đó. Mỗi xe tối đa một tin / <see cref="ZaloCare.VehicleQuietDays"/> ngày.
    /// <paramref name="ignoreCooldown"/> = true bỏ qua "đã nhắc rồi" và "một tin / tuần" (để demo).
    /// </summary>
    Task<List<ReminderPlan>> PlanRemindersAsync(DateTime now, bool ignoreCooldown = false);

    /// <summary>Ghi lại một lần nhắc (gửi được hay lỗi).</summary>
    Task RecordReminderAsync(int vehicleId, IEnumerable<string> itemKeys, string chatId, bool sent, string? error);

    /// <summary>Lịch sử nhắc gần đây (cho trang Admin).</summary>
    Task<List<MaintenanceReminder>> RecentRemindersAsync(int take);
}

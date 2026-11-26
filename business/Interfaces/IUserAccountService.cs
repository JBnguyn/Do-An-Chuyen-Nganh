namespace AutoPartsManagement.Services.Interfaces;

/// <summary>Hoạt động của một tài khoản (hiện ở trang Quản lý tài khoản).</summary>
public record UserActivity(int Orders, decimal TotalSpent, int Vehicles, bool ZaloLinked, string? CustomerName, string? Phone,
    string? ZaloName = null);

/// <summary>Những gì đã dọn khi xóa một tài khoản.</summary>
public record UserDeletionSummary(int OrdersKept, int VehiclesDeleted, int ConversationsDeleted, bool ZaloUnlinked);

/// <summary>
/// Dữ liệu nghiệp vụ gắn với tài khoản đăng nhập (đơn hàng, xe, hội thoại, liên kết Zalo).
/// Phần tài khoản (tên đăng nhập, mật khẩu, khóa) do ASP.NET Identity quản lý ở tầng web.
/// </summary>
public interface IUserAccountService
{
    /// <summary>Số đơn, tổng tiền đã mua, số xe, đã liên kết Zalo chưa... của từng tài khoản.</summary>
    Task<Dictionary<string, UserActivity>> GetActivityAsync(IReadOnlyCollection<string> userIds);

    /// <summary>
    /// Dọn dữ liệu trước khi xóa tài khoản: xóa xe (kèm lịch bảo dưỡng, lịch sử nhắc), hội thoại chat, liên kết Zalo.
    /// Đơn hàng được GIỮ LẠI để cửa hàng còn lịch sử bán hàng / doanh thu, chỉ bỏ gắn với tài khoản.
    /// </summary>
    Task<UserDeletionSummary> DeleteUserDataAsync(string userId);
}

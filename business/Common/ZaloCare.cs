using AutoPartsManagement.Data.Models;
using AutoPartsManagement.Services.Models;

namespace AutoPartsManagement.Services.Common;

/// <summary>
/// Quy tắc nhắc bảo dưỡng qua Zalo, sao cho khách không thấy bị làm phiền:
/// <list type="bullet">
/// <item>Ước tính <b>ngày tới hạn</b> của từng hạng mục (theo số km xe chạy mỗi ngày, hoặc theo tháng).</item>
/// <item>Chỉ nhắc <b>một lần</b> cho mỗi lần tới hạn, khi còn khoảng <see cref="DaysBefore"/> ngày
///       (quá hạn mà chưa nhắc lần nào thì nhắc một lần). Khách báo "thay rồi" thì lần tới hạn sau mới nhắc tiếp.</item>
/// <item>Mỗi xe nhận tối đa một tin trong <see cref="VehicleQuietDays"/> ngày (gom các hạng mục vào cùng một tin).</item>
/// </list>
/// </summary>
public static class ZaloCare
{
    /// <summary>Nhắc trước ngày tới hạn khoảng chừng này ngày.</summary>
    public const int DaysBefore = 7;

    /// <summary>Một xe nhận tối đa một tin nhắc trong chừng này ngày.</summary>
    public const int VehicleQuietDays = 7;

    /// <summary>Một tin nhắc gom tối đa chừng này hạng mục của cùng một xe.</summary>
    public const int MaxItemsPerMessage = 3;

    /// <summary>Xe chưa đủ dữ liệu thì coi như chạy ~40 km/ngày (khoảng 15.000 km/năm, mức phổ biến của xe gia đình).</summary>
    public const double DefaultKmPerDay = 40;

    /// <summary>Giờ bot gửi nhắc mỗi ngày (giờ Việt Nam).</summary>
    public static readonly TimeOnly SendFrom = new(9, 0);
    public static readonly TimeOnly SendUntil = new(20, 0);

    /// <summary>
    /// Số km xe chạy mỗi ngày: tính từ lần bảo dưỡng gần nhất (km, ngày) tới lần cập nhật km gần nhất,
    /// cần ít nhất 14 ngày dữ liệu; không đủ thì dùng <see cref="DefaultKmPerDay"/>. Giới hạn 5 - 300 km/ngày cho hợp lý.
    /// </summary>
    public static double KmPerDay(UserVehicle v, MaintenanceStatus s)
    {
        if (s.LastDate is DateTime last && s.LastKm is int lastKm && v.CurrentKm > lastKm)
        {
            var days = (v.KmUpdatedAt.Date - last.Date).TotalDays;
            if (days >= 14) return Math.Clamp((v.CurrentKm - lastKm) / days, 5, 300);
        }
        return DefaultKmPerDay;
    }

    /// <summary>
    /// Ngày dự kiến tới hạn của hạng mục: theo km thì lấy ngày cập nhật km + số km còn lại / km mỗi ngày;
    /// theo tháng thì lấy ngày tới hạn; có cả hai thì lấy ngày sớm hơn. Không tính được thì null.
    /// </summary>
    public static DateTime? EstimateDueDate(UserVehicle v, MaintenanceStatus s)
    {
        DateTime? byKm = null;
        if (s.NextKm is int next)
        {
            var left = next - v.CurrentKm;
            byKm = left <= 0
                ? v.KmUpdatedAt.Date
                : v.KmUpdatedAt.Date.AddDays(Math.Ceiling(left / KmPerDay(v, s)));
        }
        var byDate = s.NextDate?.Date;
        if (byKm == null) return byDate;
        if (byDate == null) return byKm;
        return byKm < byDate ? byKm : byDate;
    }

    /// <summary>
    /// Có nhắc hạng mục này không: chưa nhắc lần nào kể từ lần bảo dưỡng gần nhất (<paramref name="lastDone"/>)
    /// và còn không quá <see cref="DaysBefore"/> ngày nữa là tới hạn (đã quá hạn cũng tính).
    /// </summary>
    public static bool ShouldRemind(IReadOnlyCollection<DateTime> sentTimes, DateTime? lastDone, DateTime? dueDate, DateTime now)
    {
        if (dueDate == null) return false;
        if (sentTimes.Any(t => lastDone == null || t > lastDone.Value)) return false; // lần tới hạn này đã nhắc rồi
        return (dueDate.Value.Date - now.Date).TotalDays <= DaysBefore;
    }

    /// <summary>Xe vừa nhận tin nhắc trong <see cref="VehicleQuietDays"/> ngày qua thì chưa nhắc tiếp.</summary>
    public static bool VehicleRecentlyReminded(IEnumerable<DateTime> vehicleSentTimes, DateTime now) =>
        vehicleSentTimes.Any(t => now - t < TimeSpan.FromDays(VehicleQuietDays));

    /// <summary>Đang trong khung giờ gửi nhắc không (không nhắn khách lúc sáng sớm / đêm khuya).</summary>
    public static bool InSendWindow(DateTime nowVietnam)
    {
        var t = TimeOnly.FromDateTime(nowVietnam);
        return t >= SendFrom && t < SendUntil;
    }

    /// <summary>
    /// Câu bot nhắn khách sau khi liên kết Zalo với tài khoản web.
    /// <paramref name="byStaff"/> = true: nhân viên cửa hàng liên kết thay khách (khách không tự nhắn mã).
    /// </summary>
    public static string LinkedMessage(IReadOnlyCollection<UserVehicle> vehicles, bool byStaff)
    {
        var head = byStaff
            ? "Cửa hàng đã liên kết Zalo này với tài khoản của bạn trên web."
            : "Đã liên kết Zalo với tài khoản của bạn!";
        return vehicles.Count == 0
            ? head + " Bạn thêm xe ở trang \"Xe của tôi\" để mình nhắc lịch bảo dưỡng qua Zalo nha."
            : head + $" Từ giờ xe {string.Join(", ", vehicles.Select(v => v.DisplayName))} " +
              "tới hạn bảo dưỡng là mình nhắn nhắc ở đây. Xe có triệu chứng lạ (kêu, rung, khó nổ...) thì cứ tả cho mình nghe nha.";
    }

    /// <summary>Mã liên kết: đúng 6 chữ số (khách có thể gõ kèm chữ "mã", dấu cách...).</summary>
    public static string? ReadLinkCode(string? text)
    {
        if (string.IsNullOrWhiteSpace(text) || text.Length > 30) return null;
        var digits = new string(text.Where(char.IsDigit).ToArray());
        var letters = text.Count(char.IsLetter);
        return digits.Length == 6 && letters <= 6 ? digits : null;
    }
}

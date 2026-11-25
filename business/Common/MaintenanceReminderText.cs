using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using AutoPartsManagement.Data.Models;
using AutoPartsManagement.Services.Interfaces;
using AutoPartsManagement.Services.Models;

namespace AutoPartsManagement.Services.Common;

/// <summary>
/// Câu chữ của tin nhắc bảo dưỡng qua Zalo và cách đọc câu khách trả lời
/// ("thay rồi", "xe chạy 52.000 km").
/// </summary>
public static partial class MaintenanceReminderText
{
    private static readonly CultureInfo Vi = CultureInfo.GetCultureInfo("vi-VN");

    /// <summary>Tin nhắc cho một xe: các hạng mục sắp tới hạn (kèm ngày dự kiến) + cách trả lời.</summary>
    public static string Build(UserVehicle vehicle, IReadOnlyList<ReminderItem> items, bool hasProducts, DateTime now)
    {
        var sb = new StringBuilder();
        var soonest = items.Min(i => i.DueDate).Date;
        sb.Append(soonest > now.Date
            ? $"Chào bạn, còn khoảng {(soonest - now.Date).Days} ngày nữa là xe {vehicle.DisplayName} tới lịch bảo dưỡng nè"
            : $"Chào bạn, xe {vehicle.DisplayName} đã tới lịch bảo dưỡng nè");
        sb.Append(" (xe đang khoảng ").Append(Km(vehicle.CurrentKm)).Append(", cập nhật ngày ")
          .Append(vehicle.KmUpdatedAt.ToString("dd/MM")).Append("):");

        foreach (var i in items)
        {
            sb.Append("\n- ").Append(i.Status.Item.Name).Append(": ").Append(Due(i.Status, i.DueDate, now));
        }
        var first = items[0].Status.Item;
        if (!string.IsNullOrWhiteSpace(first.Note)) sb.Append("\n").Append(first.Note);

        if (hasProducts)
            sb.Append("\nPhụ tùng hợp với xe bạn mình gửi bên dưới, nhắn \"lấy cái thứ 1\" là mình lên đơn liền.");
        sb.Append("\nĐã thay rồi thì nhắn \"thay rồi\", xe chạy nhiều hơn thì nhắn số km (vd \"")
          .Append(Km(RoundUp(vehicle.CurrentKm + 1000))).Append("\") để mình tính lại lịch nha.");
        return sb.ToString();
    }

    /// <summary>"dự kiến khoảng ngày 02/12 (mốc 45.000 km, còn khoảng 300 km)" / "đã tới hạn (mốc 45.000 km)".</summary>
    public static string Due(MaintenanceStatus s, DateTime dueDate, DateTime now)
    {
        var milestone = s.NextKm is int next ? $"mốc {Km(next)}" : null;
        if (dueDate.Date <= now.Date || s.RemainingKm < 0)
            return "đã tới hạn" + (milestone != null ? $" ({milestone})" : $" từ ngày {dueDate:dd/MM}");
        var detail = milestone != null && s.RemainingKm is int left ? $" ({milestone}, còn khoảng {Km(left)})" : "";
        return $"dự kiến khoảng ngày {dueDate:dd/MM}{detail}";
    }

    /// <summary>"đã quá mốc 45.000 km" / "sắp tới mốc 45.000 km (còn khoảng 800 km)" / "tới hạn ngày 01/12".</summary>
    public static string Due(MaintenanceStatus s)
    {
        if (s.RemainingKm is int left && s.NextKm is int next)
            return left < 0
                ? $"đã quá mốc {Km(next)} khoảng {Km(-left)}"
                : $"sắp tới mốc {Km(next)} (còn khoảng {Km(left)})";
        if (s.NextDate is { } date)
            return date.Date <= DateTime.Today ? $"đã tới hạn từ ngày {date:dd/MM/yyyy}" : $"tới hạn ngày {date:dd/MM/yyyy}";
        return "nên kiểm tra";
    }

    /// <summary>Khách báo đã bảo dưỡng ("thay rồi", "đã làm rồi"...). Nhận câu đã <see cref="ChatText.Normalize"/>.</summary>
    public static bool IsDoneReply(string normalized) =>
        ChatText.HasAny(normalized, "thay roi", "da thay", "vua thay", "lam roi", "da lam", "bao duong roi", "da bao duong",
            "thay xong", "lam xong", "xong roi");

    /// <summary>
    /// Số km khách nhắn: "52000 km", "52.000km", "52,5k km", "xe chạy 52 nghìn km", "52000 cây số".
    /// Phải có chữ km / cây số để không nhầm với giá tiền hay số lượng. Không đọc được thì null.
    /// </summary>
    public static int? ParseKm(string text)
    {
        if (string.IsNullOrWhiteSpace(text)) return null;
        var m = KmRegex().Match(text.ToLowerInvariant());
        if (!m.Success) return null;

        // "52.000" / "52 000" là phân cách hàng nghìn; "52,5" / "52.5" (kèm k / nghìn) là số thập phân
        var number = m.Groups["n"].Value;
        number = ThousandsRegex().IsMatch(number)
            ? new string(number.Where(char.IsDigit).ToArray())
            : number.Replace(',', '.');
        if (!double.TryParse(number, NumberStyles.Float, CultureInfo.InvariantCulture, out var n)) return null;

        if (m.Groups["u"].Success && m.Groups["u"].Value.Length > 0) n *= 1000;
        var km = (int)Math.Round(n);
        return km is > 0 and <= 2_000_000 ? km : null;
    }

    public static string Km(int km) => km.ToString("N0", Vi) + " km";

    private static int RoundUp(int km) => (int)Math.Ceiling(km / 1000.0) * 1000;

    // "52000 km", "52.000km", "52 000 km", "52,5k km", "52 nghìn km", "52000 cây số"
    [GeneratedRegex(@"(?<n>\d{1,3}(?:[.,\s]\d{3})+|\d+(?:[.,]\d+)?)\s*(?<u>k|nghìn|nghin|ngàn|ngan)?\s*(?:km|kilomet|ki lô mét|cây số|cay so)(?!\w)")]
    private static partial Regex KmRegex();

    [GeneratedRegex(@"^\d{1,3}(?:[.,\s]\d{3})+$")]
    private static partial Regex ThousandsRegex();
}

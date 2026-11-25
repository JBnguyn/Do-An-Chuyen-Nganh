using AutoPartsManagement.Data.Models;

namespace AutoPartsManagement.Services.Common;

/// <summary>
/// Giờ làm việc của nhân viên (theo giờ Việt Nam): đang trong giờ hay không, mấy giờ mở cửa lại,
/// và câu chữ để bot nói với khách. Ngoài giờ bot vẫn tư vấn, chỉ là không chuyển ngay cho nhân viên.
/// </summary>
public static class BusinessHours
{
    private static readonly string[] DayNames = { "Chủ nhật", "Thứ 2", "Thứ 3", "Thứ 4", "Thứ 5", "Thứ 6", "Thứ 7" };

    /// <summary>Thứ tự ngày trong tuần khi hiển thị (Thứ 2 trước, Chủ nhật cuối).</summary>
    public static readonly DayOfWeek[] WeekOrder =
    {
        DayOfWeek.Monday, DayOfWeek.Tuesday, DayOfWeek.Wednesday, DayOfWeek.Thursday,
        DayOfWeek.Friday, DayOfWeek.Saturday, DayOfWeek.Sunday
    };

    private static readonly Lazy<TimeZoneInfo?> VietnamZone = new(() =>
    {
        foreach (var id in new[] { "Asia/Ho_Chi_Minh", "SE Asia Standard Time" })
        {
            try { return TimeZoneInfo.FindSystemTimeZoneById(id); }
            catch (Exception ex) when (ex is TimeZoneNotFoundException or InvalidTimeZoneException) { }
        }
        return null;
    });

    /// <summary>Giờ hiện tại ở Việt Nam (máy chủ đặt múi giờ nào cũng đúng).</summary>
    public static DateTime NowInVietnam() =>
        VietnamZone.Value is { } zone ? TimeZoneInfo.ConvertTimeFromUtc(DateTime.UtcNow, zone) : DateTime.UtcNow.AddHours(7);

    public static string DayName(DayOfWeek day) => DayNames[(int)day];

    /// <summary>Đọc chuỗi "1,2,3" thành các ngày; chuỗi hỏng thì bỏ qua phần hỏng.</summary>
    public static HashSet<DayOfWeek> ParseDays(string? days) =>
        (days ?? string.Empty).Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(d => int.TryParse(d, out var n) ? n : -1)
            .Where(n => n is >= 0 and <= 6)
            .Select(n => (DayOfWeek)n)
            .ToHashSet();

    /// <summary>Ghi các ngày thành chuỗi "1,2,3" (theo thứ tự Thứ 2 → Chủ nhật).</summary>
    public static string FormatDays(IEnumerable<DayOfWeek> days)
    {
        var set = days.ToHashSet();
        return string.Join(",", WeekOrder.Where(set.Contains).Select(d => (int)d));
    }

    /// <summary>
    /// Đang trong giờ làm việc không. Giờ kết thúc nhỏ hơn giờ bắt đầu (vd 20:00 - 02:00) là ca qua đêm:
    /// phần sau nửa đêm tính cho ngày làm việc hôm trước.
    /// </summary>
    public static bool IsOpen(BotSetting s, DateTime now)
    {
        var days = ParseDays(s.WorkDays);
        if (days.Count == 0 || s.OpenTime == s.CloseTime) return false;
        var t = TimeOnly.FromDateTime(now);

        if (s.OpenTime < s.CloseTime)
            return days.Contains(now.DayOfWeek) && t >= s.OpenTime && t < s.CloseTime;

        // Ca qua đêm
        if (t >= s.OpenTime) return days.Contains(now.DayOfWeek);
        return t < s.CloseTime && days.Contains(now.AddDays(-1).DayOfWeek);
    }

    /// <summary>Lần mở cửa kế tiếp sau <paramref name="now"/>; không có ngày làm việc nào thì null.</summary>
    public static DateTime? NextOpen(BotSetting s, DateTime now)
    {
        var days = ParseDays(s.WorkDays);
        if (days.Count == 0 || s.OpenTime == s.CloseTime) return null;
        for (var i = 0; i <= 7; i++)
        {
            var date = now.Date.AddDays(i);
            var open = date + s.OpenTime.ToTimeSpan();
            if (open > now && days.Contains(date.DayOfWeek)) return open;
        }
        return null;
    }

    /// <summary>"8:00 - 17:30, Thứ 2 - Thứ 7" (ngày liền nhau gộp thành khoảng).</summary>
    public static string Describe(TimeOnly open, TimeOnly close, string? workDays)
    {
        var days = ParseDays(workDays);
        var hours = $"{Clock(open)} - {Clock(close)}";
        if (days.Count == 0) return hours;
        if (days.Count == 7) return hours + ", tất cả các ngày";

        // Gộp các ngày liền nhau theo thứ tự Thứ 2 → Chủ nhật
        var groups = new List<List<DayOfWeek>>();
        foreach (var d in WeekOrder.Where(days.Contains))
        {
            var last = groups.LastOrDefault();
            if (last != null && Array.IndexOf(WeekOrder, last[^1]) + 1 == Array.IndexOf(WeekOrder, d)) last.Add(d);
            else groups.Add(new List<DayOfWeek> { d });
        }
        var parts = groups.Select(g => g.Count >= 3
            ? $"{DayName(g[0])} - {DayName(g[^1])}"
            : string.Join(", ", g.Select(DayName)));
        return hours + ", " + string.Join(", ", parts);
    }

    /// <summary>Lúc mở cửa lại, nói theo kiểu người: "8:00 sáng nay", "8:00 sáng mai", "8:00 sáng Thứ 2 (01/12)".</summary>
    public static string NextOpenText(DateTime next, DateTime now)
    {
        var clock = Clock(TimeOnly.FromDateTime(next)) + " " + PartOfDay(next.Hour);
        var days = (next.Date - now.Date).Days;
        return days switch
        {
            0 => clock + " nay",
            1 => clock + " mai",
            _ => $"{clock} {DayName(next.DayOfWeek)} ({next:dd/MM})"
        };
    }

    /// <summary>Câu báo ngoài giờ đã thay {gio_lam_viec} và {mo_cua_lai}.</summary>
    public static string AfterHoursText(BotSetting s, DateTime now)
    {
        var template = string.IsNullOrWhiteSpace(s.AfterHoursMessage) ? BotSetting.DefaultAfterHoursMessage : s.AfterHoursMessage;
        var next = NextOpen(s, now);
        return template
            .Replace("{gio_lam_viec}", s.WorkingHours)
            .Replace("{mo_cua_lai}", next is { } n ? NextOpenText(n, now) : "giờ làm việc tiếp theo");
    }

    private static string Clock(TimeOnly t) => t.Minute == 0 ? $"{t.Hour}:00" : $"{t.Hour}:{t.Minute:00}";

    private static string PartOfDay(int hour) => hour switch
    {
        < 11 => "sáng",
        < 14 => "trưa",
        < 18 => "chiều",
        _ => "tối"
    };
}

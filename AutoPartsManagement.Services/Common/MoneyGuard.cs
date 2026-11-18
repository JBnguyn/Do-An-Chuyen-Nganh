using System.Globalization;
using System.Text.RegularExpressions;

namespace AutoPartsManagement.Services.Common;

/// <summary>
/// Chặn số tiền "bịa": tìm các số tiền AI viết trong câu trả lời và so với giá thật trong database.
/// Có số tiền không khớp giá nào thì không gửi câu trả lời đó cho khách.
/// </summary>
public static partial class MoneyGuard
{
    // 1.250.000đ | 1,250,000 VND | 250000 đồng
    [GeneratedRegex(@"(?<![\d.,])(\d{1,3}(?:[.,]\d{3})+|\d{4,})\s*(?:đ|₫|vnđ|vnd|đồng|dong)(?![\p{L}])", RegexOptions.IgnoreCase)]
    private static partial Regex DongRegex();

    // 250k | 250 nghìn | 1,5 triệu | 2tr
    [GeneratedRegex(@"(?<![\d.,])(\d+(?:[.,]\d+)?)\s*(k|nghìn|ngàn|nghin|ngan|tr|triệu|trieu)(?![\p{L}])", RegexOptions.IgnoreCase)]
    private static partial Regex ShortRegex();

    /// <summary>Các số tiền (đồng) xuất hiện trong câu.</summary>
    public static List<decimal> ExtractAmounts(string? text)
    {
        var result = new List<decimal>();
        if (string.IsNullOrWhiteSpace(text)) return result;

        foreach (Match m in DongRegex().Matches(text))
        {
            var digits = m.Groups[1].Value.Replace(".", "").Replace(",", "");
            if (decimal.TryParse(digits, NumberStyles.None, CultureInfo.InvariantCulture, out var v)) result.Add(v);
        }
        foreach (Match m in ShortRegex().Matches(text))
        {
            var number = m.Groups[1].Value.Replace(',', '.');
            if (!decimal.TryParse(number, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var v)) continue;
            var unit = m.Groups[2].Value.ToLowerInvariant();
            result.Add(unit is "tr" or "triệu" or "trieu" ? v * 1_000_000m : v * 1_000m);
        }
        return result;
    }

    /// <summary>
    /// Các số tiền trong câu mà không khớp giá thật nào.
    /// Cho phép: đúng giá, giá × số lượng (tối đa 10 cái), tổng tiền được cung cấp.
    /// </summary>
    public static List<decimal> FindUnknownAmounts(string? text, IEnumerable<decimal> knownPrices, IEnumerable<decimal>? knownTotals = null)
    {
        var allowed = new HashSet<decimal>();
        foreach (var p in knownPrices)
            for (var q = 1; q <= 10; q++) allowed.Add(p * q);
        foreach (var t in knownTotals ?? Enumerable.Empty<decimal>()) allowed.Add(t);

        return ExtractAmounts(text).Where(a => !allowed.Contains(a)).Distinct().ToList();
    }
}

using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using AutoPartsManagement.Data.Models;

namespace AutoPartsManagement.Services.Common;

/// <summary>
/// Xử lý chữ tiếng Việt trong khung chat: bỏ dấu, hiểu teencode, so khớp cụm từ, đổi xưng hô.
/// </summary>
public static class ChatText
{
    /// <summary>Teencode / viết tắt hay gặp -> từ đầy đủ (đã bỏ dấu).</summary>
    private static readonly Dictionary<string, string> Teencode = new()
    {
        ["ko"] = "khong", ["k"] = "khong", ["kh"] = "khong", ["hok"] = "khong", ["khg"] = "khong", ["kg"] = "khong",
        ["dc"] = "duoc", ["dk"] = "duoc", ["đc"] = "duoc",
        ["bn"] = "bao nhieu", ["bnh"] = "bao nhieu", ["bnhieu"] = "bao nhieu",
        ["mk"] = "minh", ["mik"] = "minh", ["mh"] = "minh",
        ["j"] = "gi", ["z"] = "vay", ["r"] = "roi", ["cx"] = "cung", ["ns"] = "noi",
        ["nv"] = "nhan vien", ["sp"] = "san pham", ["dt"] = "dien thoai",
        ["oke"] = "ok", ["okie"] = "ok", ["okela"] = "ok", ["oki"] = "ok", ["okay"] = "ok",
        ["uk"] = "u", ["uh"] = "u", ["um"] = "u", ["uhm"] = "u", ["un"] = "u",
        ["tks"] = "cam on", ["thanks"] = "cam on", ["thank"] = "cam on", ["thx"] = "cam on", ["camon"] = "cam on",
        ["sz"] = "size", ["ship"] = "ship", ["vs"] = "voi", ["ntn"] = "nhu the nao", ["bh"] = "bao gio"
    };

    /// <summary>
    /// Chữ thường, bỏ dấu, bỏ ký tự đặc biệt, gộp khoảng trắng, đổi teencode ("ko" -> "khong").
    /// Vd: "Má phanh Vios bn tiền z?" -> "ma phanh vios bao nhieu tien vay".
    /// </summary>
    public static string Normalize(string? s)
    {
        if (string.IsNullOrWhiteSpace(s)) return string.Empty;
        var words = RemoveDiacritics(s).Split(' ', StringSplitOptions.RemoveEmptyEntries)
            .Select(w => Teencode.TryGetValue(w, out var full) ? full : w);
        return string.Join(' ', words);
    }

    /// <summary>Chữ thường, bỏ dấu, ký tự không phải chữ/số thành khoảng trắng (không đổi teencode).</summary>
    public static string RemoveDiacritics(string s)
    {
        var d = s.ToLowerInvariant().Replace('đ', 'd').Normalize(NormalizationForm.FormD);
        var sb = new StringBuilder(d.Length);
        foreach (var c in d)
        {
            if (CharUnicodeInfo.GetUnicodeCategory(c) == UnicodeCategory.NonSpacingMark) continue;
            sb.Append(char.IsLetterOrDigit(c) ? c : ' ');
        }
        return Regex.Replace(sb.ToString(), @"\s+", " ").Trim();
    }

    /// <summary>Câu (đã Normalize) có chứa nguyên cụm từ nào trong danh sách không.</summary>
    public static bool HasAny(string normalized, params string[] phrases)
    {
        var q = " " + normalized + " ";
        return phrases.Any(p => q.Contains(" " + p + " "));
    }

    /// <summary>Câu chỉ gồm các cụm trong danh sách (vd "ok", "ok roi", "dung roi a").</summary>
    public static bool IsOnly(string normalized, string[] phrases, params string[] fillers)
    {
        var rest = " " + normalized + " ";
        foreach (var p in phrases.Concat(fillers).OrderByDescending(p => p.Length))
            rest = rest.Replace(" " + p + " ", " ");
        return rest.Trim().Length == 0 && normalized.Length > 0;
    }

    /// <summary>
    /// Đổi xưng hô "mình / bạn" trong câu trả lời có sẵn theo cấu hình bot, thêm emoji nếu chọn "Nhiều".
    /// </summary>
    public static string Personalize(string text, BotSetting s)
    {
        text = ReplaceWord(text, "mình", s.BotPronoun);
        text = ReplaceWord(text, "bạn", s.CustomerPronoun);
        if (s.EmojiLevel == EmojiLevel.Many) text += " 😊";
        return text;
    }

    /// <summary>Thay cả từ (không thay khi nằm trong từ khác), giữ chữ hoa ở đầu câu.</summary>
    private static string ReplaceWord(string text, string word, string replacement)
    {
        if (string.IsNullOrWhiteSpace(replacement) || replacement == word) return text;
        var upper = char.ToUpper(replacement[0]) + replacement[1..];
        text = Regex.Replace(text, $@"(?<!\p{{L}}){char.ToUpper(word[0])}{word[1..]}(?!\p{{L}})", upper);
        return Regex.Replace(text, $@"(?<!\p{{L}}){word}(?!\p{{L}})", replacement);
    }

    public static string Money(decimal amount) => amount.ToString("N0", CultureInfo.GetCultureInfo("vi-VN")) + "đ";
}

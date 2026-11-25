using System.Text.RegularExpressions;

namespace AutoPartsManagement.Services.Common;

/// <summary>Thông tin nhận hàng đọc được từ một tin nhắn của khách.</summary>
public class ParsedCustomerInfo
{
    public string? Name { get; set; }
    public string? Phone { get; set; }
    public string? Address { get; set; }
    public string? Email { get; set; }

    /// <summary>Tên do đoán (khách không ghi "Họ tên:"), không được ghi đè tên đã có.</summary>
    public bool NameGuessed { get; set; }

    /// <summary>Các mục khách có gửi nhưng sai (vd SĐT thiếu số). Key = "name" | "phone" | "address" | "email".</summary>
    public Dictionary<string, string> Errors { get; } = new();

    public bool IsEmpty => Name == null && Phone == null && Address == null && Email == null && Errors.Count == 0;
}

/// <summary>
/// Đọc họ tên, số điện thoại, địa chỉ, email từ tin nhắn tự do hoặc theo mẫu
/// ("Họ tên: ... / SĐT: ... / Địa chỉ: ...") và kiểm tra từng mục.
/// </summary>
public static partial class CustomerInfoParser
{
    // Nhãn khách hay gõ trước từng mục (so trên chữ đã bỏ dấu)
    private static readonly (string Field, string[] Labels)[] LabelMap =
    {
        ("name", new[] { "ho va ten", "ho ten", "ten nguoi nhan", "nguoi nhan", "ten" }),
        ("phone", new[] { "so dien thoai", "dien thoai", "sdt", "dt", "phone", "so dt" }),
        ("email", new[] { "email", "e mail", "mail" }),
        ("address", new[] { "dia chi giao hang", "dia chi nhan hang", "dia chi", "d c", "dc" })
    };

    /// <summary>Từ hay gặp trong địa chỉ (đã bỏ dấu).</summary>
    private static readonly string[] AddressWords =
    {
        "duong", "pho", "phuong", "quan", "huyen", "tinh", "tp", "thanh pho", "xa", "thi xa", "thi tran", "so nha",
        "ngo", "ngach", "hem", "kiet", "thon", "ap", "xom", "khu", "chung cu", "toa", "kp", "khu pho", "to",
        "hcm", "ha noi", "da nang", "can tho", "hai phong", "q1", "q2", "q3", "q7", "binh thanh", "tan binh", "go vap"
    };

    /// <summary>Những câu không thể là tên người ("rồi", "ok", "đổi thông tin"...).</summary>
    private static readonly HashSet<string> NotNames = new()
    {
        "ok", "roi", "co", "khong", "dung", "dung roi", "u", "vang", "da", "chot", "chot don", "len don", "dat hang",
        "doi", "sua", "doi thong tin", "thong tin", "giao ve day", "nhu cu", "nhu lan truoc", "duoc", "minh", "ban",
        "shop", "admin", "khach", "toi", "em", "anh", "chi", "a", "thoi", "huy", "cam on"
    };

    [GeneratedRegex(@"(?<!\d)(?:\+?84|0)(?:[\s.\-]?\d){9}(?!\d)")]
    private static partial Regex PhoneRegex();

    /// <summary>Dãy số giống số điện thoại nhưng sai độ dài (để báo khách nhập lại).</summary>
    [GeneratedRegex(@"(?<!\d)(?:\+?84|0)\d(?:[\s.\-]?\d){5,11}(?!\d)")]
    private static partial Regex PhoneLikeRegex();

    [GeneratedRegex(@"[^\s@,;:<>()]+@[^\s@,;:<>()]+")]
    private static partial Regex EmailLikeRegex();

    [GeneratedRegex(@"^[^@\s]+@[^@\s]+\.[A-Za-z]{2,}$")]
    private static partial Regex EmailRegex();

    public static ParsedCustomerInfo Parse(string? text)
    {
        var result = new ParsedCustomerInfo();
        if (string.IsNullOrWhiteSpace(text)) return result;
        text = text.Trim();

        // 1) Có nhãn: "Họ tên: A / SĐT: 09... / Địa chỉ: ..."
        var labeled = ReadLabeled(text);
        foreach (var (field, value) in labeled)
            Accept(result, field, value);

        // 2) Không nhãn: tìm SĐT, email trong câu; phần còn lại đoán tên / địa chỉ
        var rest = labeled.Count > 0 ? string.Empty : text;
        if (rest.Length > 0)
        {
            var phone = PhoneRegex().Match(rest);
            if (phone.Success)
            {
                Accept(result, "phone", phone.Value);
                rest = rest.Remove(phone.Index, phone.Length).Insert(phone.Index, "\n"); // chỗ SĐT là ranh giới tên | địa chỉ
            }
            else
            {
                var phoneLike = PhoneLikeRegex().Match(rest);
                if (phoneLike.Success)
                {
                    Accept(result, "phone", phoneLike.Value);
                    rest = rest.Remove(phoneLike.Index, phoneLike.Length).Insert(phoneLike.Index, "\n");
                }
            }

            var email = EmailLikeRegex().Match(rest);
            if (email.Success)
            {
                Accept(result, "email", email.Value);
                rest = rest.Remove(email.Index, email.Length).Insert(email.Index, "\n");
            }

            GuessNameAndAddress(result, rest);
        }
        return result;
    }

    // ===== Kiểm tra từng mục =====

    /// <summary>Đúng 10 số, bắt đầu bằng 0 (nhận cả +84). Trả về dạng 0xxxxxxxxx hoặc null.</summary>
    public static string? NormalizePhone(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw)) return null;
        var digits = new string(raw.Where(char.IsDigit).ToArray());
        if (raw.TrimStart().StartsWith("+84") || (digits.StartsWith("84") && digits.Length == 11))
            digits = "0" + digits[2..];
        return digits.Length == 10 && digits[0] == '0' && "35789".Contains(digits[1]) ? digits : null;
    }

    public static bool IsValidEmail(string? email) => !string.IsNullOrWhiteSpace(email) && EmailRegex().IsMatch(email.Trim());

    /// <summary>Tên người: chỉ có chữ, 1-6 từ, không phải "ok" / "rồi" / "đổi thông tin"...</summary>
    public static bool IsPlausibleName(string? name)
    {
        if (string.IsNullOrWhiteSpace(name)) return false;
        name = name.Trim();
        if (name.Length < 2 || name.Length > 60) return false;
        if (!name.All(c => char.IsLetter(c) || c == ' ' || c == '.')) return false;
        var words = name.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (words.Length > 6) return false;
        var plain = ChatText.Normalize(name);
        if (NotNames.Contains(plain)) return false;
        // Câu nói thường ("mình muốn đổi địa chỉ") chứ không phải tên
        return !ChatText.HasAny(plain, NotNameWords);
    }

    /// <summary>Từ gần như không bao giờ có trong tên người mà hay có trong câu nói.</summary>
    private static readonly string[] NotNameWords =
    {
        // Không đưa vào đây các từ cũng là tên người: Minh, Đạt, Tiến, Lâm, Hằng, Gia...
        "muon", "doi", "sua", "dia chi", "giao", "cho", "khong", "nha", "nhe", "oi", "roi", "duoc", "giup",
        "luon", "shop", "lay", "mua", "chot", "don", "bao nhieu", "gi", "the nao", "ship",
        "ok", "vay", "xe", "nhan vien", "dien thoai", "email", "thoi", "hay", "nhu", "lan truoc", "san pham"
    };

    /// <summary>Địa chỉ giao được: đủ dài, có số nhà (hoặc thôn/ấp/xóm) và có ít nhất 3 từ.</summary>
    public static bool IsDeliverableAddress(string? address)
    {
        if (string.IsNullOrWhiteSpace(address)) return false;
        address = address.Trim();
        var plain = ChatText.RemoveDiacritics(address);
        var words = plain.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        var hasNumberOrVillage = address.Any(char.IsDigit) || ChatText.HasAny(plain, "thon", "ap", "xom", "ban", "lang");
        var hasArea = words.Length >= 4 || address.Contains(',');
        return address.Length >= 10 && hasNumberOrVillage && hasArea;
    }

    // ===== Đọc theo nhãn =====

    private static List<(string Field, string Value)> ReadLabeled(string text)
    {
        // Tìm vị trí các nhãn có dấu ":" hoặc "-" phía sau. So trên bản bỏ dấu nhưng cùng độ dài để lấy lại chữ gốc.
        var plain = SameLengthPlain(text);
        var found = new List<(int Start, int ValueStart, string Field)>();
        foreach (var (field, labels) in LabelMap)
        {
            foreach (var label in labels)
            {
                var pattern = @"(?<![a-z0-9])" + Regex.Escape(label).Replace(@"\ ", @"[\s/.]*") + @"\s*[:：=\-]\s*";
                foreach (Match m in Regex.Matches(plain, pattern))
                {
                    if (found.Any(f => m.Index >= f.Start && m.Index < f.ValueStart)) continue; // nằm trong nhãn dài hơn
                    found.Add((m.Index, m.Index + m.Length, field));
                }
            }
        }
        found = found.OrderBy(f => f.Start).ToList();

        var result = new List<(string, string)>();
        for (var i = 0; i < found.Count; i++)
        {
            var end = i + 1 < found.Count ? found[i + 1].Start : text.Length;
            var value = text[found[i].ValueStart..end].Trim().TrimEnd(',', ';', '.', '/', '|').Trim();
            if (value.Length > 0) result.Add((found[i].Field, value));
        }
        return result;
    }

    /// <summary>Bỏ dấu nhưng giữ nguyên độ dài chuỗi (mỗi ký tự -> 1 ký tự) để vị trí khớp với chuỗi gốc.</summary>
    private static string SameLengthPlain(string text)
    {
        var chars = text.ToLowerInvariant().Select(c =>
        {
            if (c == 'đ') return 'd';
            var d = c.ToString().Normalize(System.Text.NormalizationForm.FormD);
            return d.Length > 0 ? d[0] : c;
        });
        return new string(chars.ToArray());
    }

    // ===== Đoán khi không có nhãn =====

    private static void GuessNameAndAddress(ParsedCustomerInfo result, string rest)
    {
        var parts = rest.Split(new[] { '\n', '\r', '|' }, StringSplitOptions.RemoveEmptyEntries)
            .Select(p => p.Trim().Trim(',', ';', '.', '-').Trim())
            .Where(p => p.Length > 0)
            .ToList();

        // Một dòng có dấu phẩy: "Nguyễn Văn A, 12 Lê Lợi, Q1, HCM" -> tách phần đầu nếu giống tên
        if (parts.Count == 1 && parts[0].Contains(','))
        {
            var idx = parts[0].IndexOf(',');
            var head = parts[0][..idx].Trim();
            var tail = parts[0][(idx + 1)..].Trim();
            if (IsPlausibleName(head) && LooksLikeAddress(tail))
                parts = new List<string> { head, tail };
        }

        foreach (var part in parts)
        {
            // Không có số mà giống tên -> tên trước (tránh "Trần Văn Quân" bị hiểu là "quận")
            if (result.Name == null && !part.Any(char.IsDigit) && IsPlausibleName(part))
            {
                result.Name = TitleCase(part);
                result.NameGuessed = true;
            }
            else if (result.Address == null && LooksLikeAddress(part))
                Accept(result, "address", part); // phần sau đúng thì xóa lỗi của phần trước
        }
    }

    private static bool LooksLikeAddress(string s)
    {
        var plain = ChatText.RemoveDiacritics(s);
        return (s.Any(char.IsDigit) && plain.Split(' ').Length >= 2) || AddressWords.Any(w => ChatText.HasAny(plain, w));
    }

    private static void Accept(ParsedCustomerInfo result, string field, string value)
    {
        value = value.Trim();
        switch (field)
        {
            case "phone":
                var phone = NormalizePhone(value);
                if (phone != null) { result.Phone = phone; result.Errors.Remove("phone"); }
                else result.Errors["phone"] = "Số điện thoại cần đủ 10 số, bắt đầu bằng 0 (vd 0912345678)";
                break;
            case "email":
                if (IsValidEmail(value)) { result.Email = value; result.Errors.Remove("email"); }
                else result.Errors["email"] = $"Email \"{value}\" chưa đúng dạng (vd ten@gmail.com)";
                break;
            case "name":
                if (IsPlausibleName(value)) result.Name = TitleCase(value);
                else result.Errors["name"] = "Họ tên chỉ gồm chữ cái (vd Nguyễn Văn An)";
                break;
            case "address":
                if (IsDeliverableAddress(value)) { result.Address = value; result.Errors.Remove("address"); }
                else result.Errors["address"] = "Địa chỉ cần có số nhà, tên đường, phường/xã và tỉnh/thành";
                break;
        }
    }

    private static string TitleCase(string name) =>
        string.Join(' ', name.Split(' ', StringSplitOptions.RemoveEmptyEntries)
            .Select(w => char.ToUpper(w[0]) + w[1..].ToLower()));
}

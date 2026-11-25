using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using AutoPartsManagement.Data.Models;
using AutoPartsManagement.Services.Models;

namespace AutoPartsManagement.Services.Common;

/// <summary>
/// Khách Zalo không có tài khoản trên web, nên dùng mã "zalo:{chat_id}" thay cho AspNetUsers.Id.
/// Hội thoại, giỏ hàng trong chat và đơn hàng (Customer.UserId) đều gắn với mã này.
/// </summary>
public static class ZaloIds
{
    public const string Prefix = "zalo:";

    public static string ToUserId(string chatId) => Prefix + chatId;

    /// <summary>Link chat với bot hợp lệ: https và thuộc tên miền của Zalo (không cho trỏ sang trang lạ).</summary>
    public static bool IsValidChatLink(string? link)
    {
        if (!Uri.TryCreate(link?.Trim(), UriKind.Absolute, out var uri) || uri.Scheme != Uri.UriSchemeHttps) return false;
        var host = uri.Host.ToLowerInvariant();
        return host is "zalo.me" or "zaloplatforms.com" or "zaloapp.com"
               || host.EndsWith(".zalo.me") || host.EndsWith(".zaloplatforms.com") || host.EndsWith(".zaloapp.com");
    }

    /// <summary>Lấy lại chat_id của Zalo từ mã khách; không phải khách Zalo thì null.</summary>
    public static string? FromUserId(string? userId) =>
        userId != null && userId.StartsWith(Prefix, StringComparison.Ordinal) && userId.Length > Prefix.Length
            ? userId[Prefix.Length..]
            : null;
}

/// <summary>Một tin khách gửi cho bot Zalo (Zalo Bot Platform) qua webhook.</summary>
/// <param name="EventName">Tên sự kiện, vd "message.text.received", "message.image.received".</param>
/// <param name="ChatId">chat.id - nơi gửi trả lời, cũng là mã khách.</param>
/// <param name="DisplayName">Tên Zalo của khách (from.display_name).</param>
/// <param name="Text">Chữ khách gửi (với ảnh là chú thích kèm theo, nếu có).</param>
/// <param name="ImageUrl">Link ảnh khách gửi (photo_url).</param>
/// <param name="MessageId">message_id - để bỏ qua khi Zalo gửi lại cùng một tin.</param>
public record ZaloIncoming(string EventName, string ChatId, string? DisplayName, string? Text, string? ImageUrl, string? MessageId);

/// <summary>Đọc và kiểm tra dữ liệu Zalo Bot Platform gửi vào webhook.</summary>
public static class ZaloWebhook
{
    /// <summary>Zalo gửi lại secret_token (đặt lúc gọi setWebhook) trong header này.</summary>
    public const string SecretHeader = "X-Bot-Api-Secret-Token";

    /// <summary>Secret token: 8 - 256 ký tự (quy định của Zalo).</summary>
    public static bool IsValidSecret(string? secret) => secret is { Length: >= 8 and <= 256 };

    /// <summary>Header khớp secret đã đặt = đúng là Zalo gửi. So sánh thời gian cố định.</summary>
    public static bool VerifySecret(string? header, string? secret)
    {
        if (!IsValidSecret(secret) || string.IsNullOrEmpty(header)) return false;
        return CryptographicOperations.FixedTimeEquals(Encoding.UTF8.GetBytes(header), Encoding.UTF8.GetBytes(secret!));
    }

    /// <summary>
    /// Đọc sự kiện từ body JSON. Trả null khi không cần trả lời: tin trong nhóm, tin của bot khác,
    /// sự kiện không phải tin nhắn, JSON hỏng. Sticker, ghi âm, file... vẫn trả về (Text/ImageUrl = null)
    /// để bot nhắn khách gửi chữ hoặc ảnh.
    /// </summary>
    public static ZaloIncoming? Parse(string body)
    {
        try
        {
            using var doc = JsonDocument.Parse(body);
            var root = doc.RootElement;
            // getUpdates bọc trong { ok, result }, webhook thì không
            if (Obj(root, "result") is { } wrapped) root = wrapped;

            var name = Str(root, "event_name");
            if (string.IsNullOrEmpty(name) || !name.StartsWith("message.", StringComparison.Ordinal)) return null;

            var message = Obj(root, "message");
            var chat = Obj(message, "chat");
            var from = Obj(message, "from");
            var chatId = Str(chat, "id");
            if (string.IsNullOrEmpty(chatId)) return null;
            if (Str(chat, "chat_type") is { } type && type != "PRIVATE") return null; // chỉ trả lời chat riêng
            if (from is { } f && f.TryGetProperty("is_bot", out var isBot) && isBot.ValueKind == JsonValueKind.True) return null;

            var text = name == "message.image.received" ? Str(message, "caption") : Str(message, "text");
            var imageUrl = name == "message.image.received" ? Str(message, "photo_url") : null;

            return new ZaloIncoming(name, chatId, Str(from, "display_name"),
                string.IsNullOrWhiteSpace(text) ? null : text, string.IsNullOrWhiteSpace(imageUrl) ? null : imageUrl,
                Str(message, "message_id"));
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private static JsonElement? Obj(JsonElement? e, string prop) =>
        e is { ValueKind: JsonValueKind.Object } o && o.TryGetProperty(prop, out var v) && v.ValueKind == JsonValueKind.Object
            ? v
            : null;

    private static string? Str(JsonElement? e, string prop)
    {
        if (e is not { ValueKind: JsonValueKind.Object } o || !o.TryGetProperty(prop, out var v)) return null;
        return v.ValueKind switch
        {
            JsonValueKind.String => v.GetString(),
            JsonValueKind.Number => v.GetRawText(),
            _ => null
        };
    }
}

/// <summary>Một ảnh sản phẩm gửi qua sendPhoto: link https công khai + chú thích.</summary>
/// <param name="Url">Link https để Zalo tự tải (ảnh ở web khác); null nếu là ảnh upload của web.</param>
/// <param name="LocalPath">Đường dẫn ảnh upload của web (vd /uploads/products/a.png) - gửi bằng cách tải file lên Zalo,
/// vì Zalo không tải được ảnh qua ngrok bản miễn phí (bị trang cảnh báo của ngrok chặn).</param>
public record ZaloPhoto(string? Url, string? LocalPath, string Caption);

/// <summary>Một tin của bot đổi sang Zalo: phần chữ gửi trước, sau đó từng ảnh sản phẩm.</summary>
public record ZaloOutgoing(string Text, IReadOnlyList<ZaloPhoto> Photos);

/// <summary>
/// Đổi tin nhắn của bot / nhân viên sang Zalo. Zalo không có thẻ sản phẩm / nút bấm, nên sản phẩm
/// có ảnh thì gửi thành ảnh kèm chú thích, còn lại liệt kê bằng chữ. Số thứ tự giữ đúng như trên web
/// để khách nói "lấy cái thứ 2" vẫn hiểu.
/// </summary>
public static class ZaloText
{
    /// <summary>Zalo giới hạn tin chữ / chú thích ảnh 2000 ký tự.</summary>
    public const int MaxLength = 2000;

    /// <summary>Tối đa số ảnh sản phẩm mỗi lượt trả lời (nhiều hơn thì liệt kê bằng chữ).</summary>
    public const int MaxPhotos = 4;

    private static readonly CultureInfo Vi = CultureInfo.GetCultureInfo("vi-VN");

    /// <summary>
    /// Chia tin thành phần chữ + các ảnh. Sản phẩm có ảnh thì thành ảnh, tối đa <see cref="MaxPhotos"/>;
    /// sản phẩm còn lại nằm trong phần chữ. Không kèm link trang sản phẩm.
    /// </summary>
    public static ZaloOutgoing Plan(string content, IReadOnlyList<ChatProduct> products)
    {
        var sb = new StringBuilder(StripMarkdown(content).Trim());
        var photos = new List<ZaloPhoto>();

        for (var i = 0; i < products.Count; i++)
        {
            var p = products[i];
            var local = photos.Count < MaxPhotos ? LocalImagePath(p.ImageUrl) : null;
            var url = photos.Count < MaxPhotos && local == null ? PhotoUrl(p.ImageUrl, null) : null;
            if (local != null || url != null)
            {
                photos.Add(new ZaloPhoto(url, local, Truncate(Describe(i + 1, p))));
            }
            else
            {
                if (sb.Length > 0) sb.Append("\n\n");
                sb.Append(Describe(i + 1, p));
            }
        }
        return new ZaloOutgoing(Truncate(sb.ToString()), photos);
    }

    /// <summary>Cả tin bằng chữ (không gửi ảnh) - dùng khi gửi ảnh lỗi hoặc không cần ảnh.</summary>
    public static string Format(string content, IReadOnlyList<ChatProduct> products) =>
        Plan(content, products.Select(p => p with { ImageUrl = null }).ToList()).Text;

    /// <summary>
    /// Link ảnh Zalo tải được: link https sẵn có, hoặc ảnh upload của web (/uploads/...) ghép với địa chỉ công khai.
    /// Zalo chỉ nhận JPG / PNG / WEBP nên bỏ GIF.
    /// </summary>
    public static string? PhotoUrl(string? imageUrl, string? publicBaseUrl)
    {
        if (string.IsNullOrWhiteSpace(imageUrl)) return null;
        var path = imageUrl.Trim();
        var noQuery = path.Split('?', '#')[0];
        if (noQuery.EndsWith(".gif", StringComparison.OrdinalIgnoreCase)) return null;

        if (path.StartsWith("https://", StringComparison.OrdinalIgnoreCase)) return path;
        var baseUrl = BaseUrl(publicBaseUrl);
        if (baseUrl == null || !path.StartsWith('/') || path.StartsWith("//")) return null;
        return baseUrl + path;
    }

    /// <summary>Ảnh upload của web (/uploads/...) gửi được qua Zalo (JPG / PNG / WEBP); không phải thì null.</summary>
    public static string? LocalImagePath(string? imageUrl)
    {
        if (string.IsNullOrWhiteSpace(imageUrl)) return null;
        var path = imageUrl.Trim().Split('?', '#')[0];
        if (!path.StartsWith("/uploads/", StringComparison.OrdinalIgnoreCase) || path.Contains("..")) return null;
        var ext = Path.GetExtension(path).ToLowerInvariant();
        return ext is ".jpg" or ".jpeg" or ".png" or ".webp" ? path : null;
    }

    /// <summary>Tin cần gửi sang Zalo: của bot và nhân viên (tin của khách và dòng hệ thống thì không).</summary>
    public static bool ShouldSend(ChatSender sender) => sender is ChatSender.Bot or ChatSender.Staff;

    public static string Money(decimal amount) => amount.ToString("N0", Vi) + "đ";

    /// <summary>"2. Tên (mã)" + giá, tồn kho.</summary>
    private static string Describe(int number, ChatProduct p) =>
        $"{number}. {p.Name} ({p.PartNumber})\n   Giá: {Money(p.Price)} · {(p.Stock > 0 ? $"còn {p.Stock}" : "hết hàng")}";

    private static string? BaseUrl(string? publicBaseUrl) =>
        string.IsNullOrWhiteSpace(publicBaseUrl) ? null : publicBaseUrl.Trim().TrimEnd('/');

    private static string Truncate(string text) => text.Length <= MaxLength ? text : text[..(MaxLength - 1)] + "…";

    /// <summary>Bỏ dấu ** / __ của markdown (Zalo hiện nguyên ký tự).</summary>
    private static string StripMarkdown(string s) => s.Replace("**", "").Replace("__", "");
}

/// <summary>
/// Gom các tin khách nhắn liên tiếp (vd "má phanh" / "vios" / "bn tiền") thành một lượt để bot trả lời một lần.
/// Ảnh luôn là một lượt riêng (giữ đúng thứ tự); sticker, file... bỏ đi nếu đợt đó đã có chữ hoặc ảnh.
/// </summary>
public static class ZaloBatch
{
    /// <summary>Khách ngừng nhắn chừng này thì trả lời.</summary>
    public static readonly TimeSpan QuietFor = TimeSpan.FromSeconds(2.5);

    /// <summary>Khách nhắn liên tục thì chờ tối đa chừng này kể từ tin đầu.</summary>
    public static readonly TimeSpan MaxWait = TimeSpan.FromSeconds(8);

    /// <summary>Lúc nên trả lời: im lặng <see cref="QuietFor"/> sau tin cuối, nhưng không quá <see cref="MaxWait"/> từ tin đầu.</summary>
    public static DateTime DueAt(DateTime first, DateTime last) =>
        last + QuietFor < first + MaxWait ? last + QuietFor : first + MaxWait;

    public static List<ZaloIncoming> Merge(IReadOnlyList<ZaloIncoming> items)
    {
        var result = new List<ZaloIncoming>();
        var texts = new List<string>();
        ZaloIncoming? lastText = null;

        void FlushText()
        {
            if (lastText == null) return;
            result.Add(lastText with { Text = string.Join("\n", texts) });
            texts.Clear();
            lastText = null;
        }

        foreach (var m in items)
        {
            if (m.ImageUrl != null)
            {
                FlushText();
                result.Add(m);
            }
            else if (m.Text != null)
            {
                texts.Add(m.Text);
                lastText = m;
            }
        }
        FlushText();

        // Cả đợt chỉ toàn sticker / file... -> giữ một tin để bot nhắc khách gửi chữ
        if (result.Count == 0 && items.Count > 0) result.Add(items[^1]);
        return result;
    }
}

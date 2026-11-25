using System.Text.Json;
using AutoPartsManagement.Services.Common;

namespace AutoPartsManagement.Web.Services;

/// <summary>
/// Cấu hình bot Zalo dự phòng (mục "Zalo" trong appsettings / User Secrets).
/// Bình thường Admin kết nối bot ở trang Kết nối Zalo (lưu trong database); mục này chỉ dùng khi trang đó chưa cài.
/// </summary>
public class ZaloOptions
{
    public string BotToken { get; set; } = string.Empty;
    public string WebhookSecret { get; set; } = string.Empty;
    public string PublicBaseUrl { get; set; } = string.Empty;
    public string ChatLink { get; set; } = string.Empty;
}

/// <summary>Kết quả gọi API Zalo.</summary>
public record ZaloResult(bool Ok, string? Error = null, JsonElement? Result = null)
{
    public static readonly ZaloResult Success = new(true);
    public static ZaloResult Fail(string error) => new(false, error);
}

/// <summary>Thông tin bot (getMe).</summary>
public record ZaloBotInfo(string? Id, string? Name, string? AccountName, string? AccountType);

/// <summary>
/// Gọi Zalo Bot API (bot-api.zaloplatforms.com): gửi chữ / ảnh, báo "đang soạn tin", tải ảnh khách gửi,
/// đăng ký / gỡ webhook. Token nằm trong đường dẫn: /bot{BOT_TOKEN}/{tên hàm}.
/// </summary>
public class ZaloClient
{
    private const string BaseUrl = "https://bot-api.zaloplatforms.com/bot";
    private const long MaxImageBytes = 5 * 1024 * 1024;

    private readonly HttpClient _http;
    private readonly ZaloConnectionStore _store;
    private readonly ILogger<ZaloClient> _logger;

    public ZaloClient(HttpClient http, ZaloConnectionStore store, ILogger<ZaloClient> logger)
    {
        _http = http;
        _store = store;
        _logger = logger;
    }

    public Task<ZaloConnection?> GetConnectionAsync(CancellationToken ct = default) => _store.GetAsync(ct);

    // ===================== Gửi tin =====================

    /// <summary>Gửi tin chữ (tối đa 2000 ký tự).</summary>
    public async Task<ZaloResult> SendTextAsync(string chatId, string text, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(text)) return ZaloResult.Success;
        if (text.Length > ZaloText.MaxLength) text = text[..ZaloText.MaxLength];
        var res = await CallAsync(null, "sendMessage", new { chat_id = chatId, text }, ct);
        if (!res.Ok) _logger.LogWarning("Gửi tin Zalo cho {Chat} thất bại: {Error}", chatId, res.Error);
        return res;
    }

    /// <summary>Gửi ảnh theo link https công khai (Zalo tự tải, tối đa 2MB), kèm chú thích.</summary>
    public async Task<ZaloResult> SendPhotoAsync(string chatId, string photoUrl, string? caption, CancellationToken ct = default)
    {
        object body = string.IsNullOrWhiteSpace(caption)
            ? new { chat_id = chatId, photo = photoUrl }
            : new { chat_id = chatId, photo = photoUrl, caption = caption.Length > ZaloText.MaxLength ? caption[..ZaloText.MaxLength] : caption };
        var res = await CallAsync(null, "sendPhoto", body, ct);
        if (!res.Ok) _logger.LogWarning("Gửi ảnh Zalo cho {Chat} thất bại: {Error}", chatId, res.Error);
        return res;
    }

    /// <summary>Gửi ảnh bằng cách tải file lên Zalo (multipart/form-data, trường "photo", tối đa 10MB).</summary>
    public async Task<ZaloResult> SendPhotoFileAsync(string chatId, byte[] bytes, string fileName, string mediaType,
        string? caption, CancellationToken ct = default)
    {
        var token = (await _store.GetAsync(ct))?.BotToken;
        if (string.IsNullOrWhiteSpace(token)) return ZaloResult.Fail("Chưa kết nối bot Zalo.");

        using var form = new MultipartFormDataContent();
        form.Add(new StringContent(chatId), "chat_id");
        if (!string.IsNullOrWhiteSpace(caption))
            form.Add(new StringContent(caption.Length > ZaloText.MaxLength ? caption[..ZaloText.MaxLength] : caption), "caption");
        var file = new ByteArrayContent(bytes);
        file.Headers.ContentType = new System.Net.Http.Headers.MediaTypeHeaderValue(mediaType);
        form.Add(file, "photo", fileName);

        var res = await SendAsync(new HttpRequestMessage(HttpMethod.Post, BaseUrl + token.Trim() + "/sendPhoto") { Content = form }, ct);
        if (!res.Ok) _logger.LogWarning("Gửi ảnh Zalo cho {Chat} thất bại: {Error}", chatId, res.Error);
        return res;
    }

    /// <summary>Hiện "đang soạn tin..." cho khách. Lỗi thì thôi.</summary>
    public Task SendTypingAsync(string chatId, CancellationToken ct = default) =>
        CallAsync(null, "sendChatAction", new { chat_id = chatId, action = "typing" }, ct);

    // ===================== Quản lý bot =====================

    /// <summary>Thông tin bot. Truyền <paramref name="token"/> để kiểm tra một token mới chưa lưu.</summary>
    public async Task<(ZaloBotInfo? Info, string? Error)> GetMeAsync(string? token = null, CancellationToken ct = default)
    {
        var res = await CallAsync(token, "getMe", new { }, ct);
        if (!res.Ok || res.Result is not { ValueKind: JsonValueKind.Object } r) return (null, res.Error ?? "Zalo không trả thông tin bot.");
        var accountName = Str(r, "account_name");
        // display_name là tên khách nhìn thấy; không có thì dùng account_name
        return (new ZaloBotInfo(Str(r, "id"), Str(r, "display_name") ?? accountName, accountName, Str(r, "account_type")), null);
    }

    /// <summary>Đăng ký địa chỉ webhook kèm secret (Zalo gửi lại secret trong header mỗi tin).</summary>
    public async Task<ZaloResult> SetWebhookAsync(string token, string url, string secret, CancellationToken ct = default)
    {
        if (!url.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
            return ZaloResult.Fail("Địa chỉ webhook phải là https công khai (vd link ngrok).");
        if (!ZaloWebhook.IsValidSecret(secret))
            return ZaloResult.Fail("Webhook secret phải dài 8 - 256 ký tự.");

        var res = await CallAsync(token, "setWebhook", new { url, secret_token = secret }, ct);
        if (!res.Ok) return res;

        // Zalo lưu URL rồi gọi thử; gọi thử không được thì báo lại để Admin kiểm tra
        if (res.Result is { ValueKind: JsonValueKind.Object } r && r.TryGetProperty("verification", out var v)
            && v.ValueKind == JsonValueKind.Object && v.TryGetProperty("ok", out var ok) && ok.ValueKind == JsonValueKind.False)
            return ZaloResult.Fail($"Zalo đã lưu webhook nhưng gọi thử không được: {Str(v, "outcome")} - {Str(v, "hint")}");
        return res;
    }

    /// <summary>Gỡ webhook (khi ngắt kết nối bot).</summary>
    public Task<ZaloResult> DeleteWebhookAsync(string token, CancellationToken ct = default) =>
        CallAsync(token, "deleteWebhook", new { }, ct);

    /// <summary>Tải ảnh khách gửi. Chỉ nhận https, tối đa 5MB.</summary>
    public async Task<byte[]?> DownloadImageAsync(string url, CancellationToken ct = default)
    {
        if (!Uri.TryCreate(url, UriKind.Absolute, out var uri) || uri.Scheme != Uri.UriSchemeHttps) return null;
        try
        {
            using var res = await _http.GetAsync(uri, HttpCompletionOption.ResponseHeadersRead, ct);
            if (!res.IsSuccessStatusCode || res.Content.Headers.ContentLength > MaxImageBytes) return null;

            await using var stream = await res.Content.ReadAsStreamAsync(ct);
            using var ms = new MemoryStream();
            var buffer = new byte[81920];
            int read;
            while ((read = await stream.ReadAsync(buffer, ct)) > 0)
            {
                ms.Write(buffer, 0, read);
                if (ms.Length > MaxImageBytes) return null;
            }
            return ms.ToArray();
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException)
        {
            _logger.LogWarning(ex, "Không tải được ảnh Zalo");
            return null;
        }
    }

    // ===================== Gọi API =====================

    /// <summary>POST JSON tới /bot{token}/{method}. Zalo trả { ok, result } hoặc { ok:false, error_code, description }.</summary>
    private async Task<ZaloResult> CallAsync(string? token, string method, object body, CancellationToken ct)
    {
        token ??= (await _store.GetAsync(ct))?.BotToken;
        if (string.IsNullOrWhiteSpace(token)) return ZaloResult.Fail("Chưa kết nối bot Zalo.");
        return await SendAsync(new HttpRequestMessage(HttpMethod.Post, BaseUrl + token.Trim() + "/" + method)
        {
            Content = JsonContent.Create(body)
        }, ct);
    }

    /// <summary>Gửi request và đọc kết quả dạng { ok, result } / { ok:false, error_code, description }.</summary>
    private async Task<ZaloResult> SendAsync(HttpRequestMessage request, CancellationToken ct)
    {
        try
        {
            using var req = request;
            using var res = await _http.SendAsync(req, ct);
            var text = await res.Content.ReadAsStringAsync(ct);
            using var doc = JsonDocument.Parse(string.IsNullOrWhiteSpace(text) ? "{}" : text);
            var root = doc.RootElement;

            if (root.TryGetProperty("ok", out var ok) && ok.ValueKind == JsonValueKind.True)
                return new ZaloResult(true, null, root.TryGetProperty("result", out var r) ? r.Clone() : null);

            var code = root.TryGetProperty("error_code", out var c) ? c.GetRawText() : ((int)res.StatusCode).ToString();
            return ZaloResult.Fail($"Zalo báo lỗi {code}: {Str(root, "description") ?? res.ReasonPhrase}");
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or JsonException)
        {
            // Không ghi URL vào log / lỗi vì trong URL có token
            return ZaloResult.Fail("Không kết nối được Zalo (" + ex.GetType().Name + ").");
        }
    }

    private static string? Str(JsonElement e, string prop) =>
        e.ValueKind == JsonValueKind.Object && e.TryGetProperty(prop, out var v) && v.ValueKind != JsonValueKind.Null
            ? (v.ValueKind == JsonValueKind.String ? v.GetString() : v.GetRawText())
            : null;
}

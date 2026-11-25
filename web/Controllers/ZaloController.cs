using System.Text;
using AutoPartsManagement.Services.Common;
using AutoPartsManagement.Services.Interfaces;
using AutoPartsManagement.Web.Identity;
using AutoPartsManagement.Web.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace AutoPartsManagement.Web.Controllers;

/// <summary>
/// Kết nối bot Zalo (tạo bằng Zalo Bot Manager):
///   - /zalo/webhook: Zalo gửi tin của khách vào đây (không cần đăng nhập, kiểm tra bằng secret token).
///   - /Zalo: trang Admin dán Bot Token, web tự kiểm tra bot, sinh secret, đăng ký webhook.
/// </summary>
[Authorize(Roles = AppRoles.Admin)]
public class ZaloController : Controller
{
    private const int MaxBodyBytes = 64 * 1024;

    private readonly ZaloClient _zalo;
    private readonly ZaloConnectionStore _store;
    private readonly ZaloInbox _inbox;
    private readonly ILogger<ZaloController> _logger;

    public ZaloController(ZaloClient zalo, ZaloConnectionStore store, ZaloInbox inbox, ILogger<ZaloController> logger)
    {
        _zalo = zalo;
        _store = store;
        _inbox = inbox;
        _logger = logger;
    }

    // ===================== Webhook =====================

    // GET: /zalo/webhook  -> kiểm tra địa chỉ còn sống (mở bằng trình duyệt)
    [HttpGet(ZaloConnectionStore.WebhookPath)]
    [AllowAnonymous]
    public IActionResult WebhookPing() => Content("ok");

    // POST: /zalo/webhook  (Zalo gửi sự kiện dạng JSON, header X-Bot-Api-Secret-Token)
    [HttpPost(ZaloConnectionStore.WebhookPath)]
    [AllowAnonymous]
    [IgnoreAntiforgeryToken]
    [RequestSizeLimit(MaxBodyBytes)]
    public async Task<IActionResult> Webhook(CancellationToken ct)
    {
        var conn = await _store.GetAsync(ct);
        if (!ZaloWebhook.VerifySecret(Request.Headers[ZaloWebhook.SecretHeader], conn?.WebhookSecret))
        {
            _logger.LogWarning("Webhook Zalo sai hoặc thiếu secret token - bỏ qua.");
            return StatusCode(StatusCodes.Status403Forbidden);
        }

        string body;
        using (var reader = new StreamReader(Request.Body, Encoding.UTF8))
            body = await reader.ReadToEndAsync(ct);

        var incoming = ZaloWebhook.Parse(body);
        if (incoming != null) _inbox.Add(incoming);

        // Luôn trả 200 nhanh, bot trả lời ở nền
        return Ok();
    }

    // ===================== Trang Admin =====================

    // GET: /Zalo
    public async Task<IActionResult> Index([FromServices] IZaloCareService care, CancellationToken ct)
    {
        var conn = await _store.GetAsync(ct);
        var model = new ZaloPageModel
        {
            Connection = conn,
            PublicBaseUrl = conn?.PublicBaseUrl,
            LinkedCustomers = await care.CountLinksAsync(),
            RecentReminders = await care.RecentRemindersAsync(15)
        };
        if (conn != null)
        {
            var (info, error) = await _zalo.GetMeAsync(null, ct);
            model.Bot = info;
            model.BotError = error;
        }
        return View(model);
    }

    // POST: /Zalo/Connect   (form: botToken, publicBaseUrl) -> kiểm tra token, lưu (mã hóa), đăng ký webhook
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Connect(string? botToken, string? publicBaseUrl, CancellationToken ct)
    {
        botToken = botToken?.Trim();
        if (string.IsNullOrEmpty(botToken))
            return Fail("Vui lòng dán Bot Token mà Zalo Bot Manager gửi cho bạn.");
        if (ValidateUrl(publicBaseUrl) is { } urlError)
            return Fail(urlError);

        var (info, error) = await _zalo.GetMeAsync(botToken, ct);
        if (info == null)
            return Fail("Zalo không nhận Bot Token này. " + error);

        var secret = await _store.SaveAsync(botToken, publicBaseUrl!, info.Id, info.Name);
        return await RegisterAsync(botToken, publicBaseUrl!, secret, $"Đã kết nối bot \"{info.Name}\".", ct);
    }

    // POST: /Zalo/UpdateUrl   (form: publicBaseUrl) -> đổi link ngrok rồi đăng ký lại webhook
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> UpdateUrl(string? publicBaseUrl, CancellationToken ct)
    {
        var conn = await _store.GetAsync(ct);
        if (conn is not { FromDatabase: true }) return Fail("Chưa kết nối bot trên trang này.");
        if (ValidateUrl(publicBaseUrl) is { } urlError) return Fail(urlError);

        var (info, _) = await _zalo.GetMeAsync(conn.BotToken, ct);
        var secret = await _store.UpdateUrlAsync(publicBaseUrl!, info?.Name);
        return await RegisterAsync(conn.BotToken, publicBaseUrl!, secret!, "Đã cập nhật địa chỉ.", ct);
    }

    // POST: /Zalo/SaveChatLink   (form: chatLink) -> link cho nút "Chat qua Zalo" ở khung chat web; để trống = ẩn nút
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> SaveChatLink(string? chatLink)
    {
        if (!string.IsNullOrWhiteSpace(chatLink) && !ZaloIds.IsValidChatLink(chatLink))
            return Fail("Link phải bắt đầu bằng https:// và là link của Zalo (vd https://zalo.me/...).");
        if (!await _store.SaveChatLinkAsync(chatLink)) return Fail("Hãy kết nối bot trên trang này trước.");

        TempData["Success"] = string.IsNullOrWhiteSpace(chatLink)
            ? "Đã ẩn nút \"Chat qua Zalo\" ở khung chat web."
            : "Đã lưu. Khung chat trên web giờ có nút \"Chat qua Zalo\".";
        return RedirectToAction(nameof(Index));
    }

    // POST: /Zalo/RunReminders  -> chạy nhắc bảo dưỡng ngay (không chờ 9:00), để demo
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> RunReminders([FromServices] ZaloReminderSender sender, bool ignoreCooldown, CancellationToken ct)
    {
        var r = await sender.RunAsync(ignoreCooldown, ct);
        if (r.Vehicles == 0)
            TempData["Success"] = "Không có xe nào cần nhắc lúc này (chưa có khách liên kết Zalo, xe chưa tới hạn, " +
                                  "chưa tới khoảng 1 tuần trước hạn, hoặc đã nhắc rồi - tick \"Bỏ qua giới hạn (để demo)\" để nhắc lại).";
        else
            TempData[r.Failed == 0 ? "Success" : "Error"] = $"Đã nhắc {r.Vehicles} xe: gửi được {r.Sent}, lỗi {r.Failed}.";
        return RedirectToAction(nameof(Index));
    }

    // POST: /Zalo/Disconnect  -> gỡ webhook trên Zalo và xóa token khỏi database
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Disconnect(CancellationToken ct)
    {
        var conn = await _store.GetAsync(ct);
        if (conn is { FromDatabase: true })
        {
            var res = await _zalo.DeleteWebhookAsync(conn.BotToken, ct);
            if (!res.Ok) _logger.LogWarning("Gỡ webhook Zalo thất bại: {Error}", res.Error);
        }
        await _store.DeleteAsync();
        TempData["Success"] = "Đã ngắt kết nối bot Zalo. Khách nhắn cho bot sẽ không được trả lời nữa.";
        return RedirectToAction(nameof(Index));
    }

    private async Task<IActionResult> RegisterAsync(string token, string publicBaseUrl, string secret, string okPrefix, CancellationToken ct)
    {
        var url = ZaloConnectionStore.WebhookUrlFor(publicBaseUrl)!;
        var res = await _zalo.SetWebhookAsync(token, url, secret, ct);
        if (res.Ok)
        {
            await _store.MarkWebhookRegisteredAsync();
            TempData["Success"] = $"{okPrefix} Đã đăng ký webhook {url}. Nhắn thử cho bot trên Zalo nhé.";
        }
        else
        {
            TempData["Error"] = $"{okPrefix} Nhưng đăng ký webhook chưa được: {res.Error} " +
                                "Kiểm tra ngrok còn chạy và địa chỉ đúng, rồi bấm \"Đăng ký lại\".";
        }
        return RedirectToAction(nameof(Index));
    }

    private IActionResult Fail(string message)
    {
        TempData["Error"] = message;
        return RedirectToAction(nameof(Index));
    }

    private static string? ValidateUrl(string? url)
    {
        if (string.IsNullOrWhiteSpace(url)) return "Vui lòng nhập địa chỉ https công khai của web (vd link ngrok).";
        if (!Uri.TryCreate(url.Trim(), UriKind.Absolute, out var uri) || uri.Scheme != Uri.UriSchemeHttps)
            return "Địa chỉ phải bắt đầu bằng https:// (vd https://xxxx.ngrok-free.app).";
        if (uri.IsLoopback) return "Zalo không gọi được localhost, hãy dùng địa chỉ ngrok.";
        return null;
    }
}

/// <summary>Dữ liệu trang Kết nối Zalo.</summary>
public class ZaloPageModel
{
    public ZaloConnection? Connection { get; set; }
    public ZaloBotInfo? Bot { get; set; }
    public string? BotError { get; set; }
    public string? PublicBaseUrl { get; set; }

    /// <summary>Số khách đã liên kết Zalo với tài khoản web (nhận nhắc bảo dưỡng).</summary>
    public int LinkedCustomers { get; set; }
    public List<AutoPartsManagement.Data.Models.MaintenanceReminder> RecentReminders { get; set; } = new();
}

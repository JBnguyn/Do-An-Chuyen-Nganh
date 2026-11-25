using System.Security.Claims;
using AutoPartsManagement.Data.Models;
using AutoPartsManagement.Services.Interfaces;
using AutoPartsManagement.Services.Models;
using AutoPartsManagement.Web.Services;
using Microsoft.AspNetCore.Mvc;

namespace AutoPartsManagement.Web.Controllers;

/// <summary>
/// API cho khung chat ở góc màn hình cửa hàng. Tin nhắn được lưu trong database
/// nên khách tải lại trang vẫn thấy, và nhân viên xem / trả lời được ở trang Hộp thư.
/// </summary>
public class ChatController : Controller
{
    private const long MaxImageBytes = 5 * 1024 * 1024;

    private readonly IChatAssistant _assistant;
    private readonly IConversationService _conversations;

    public ChatController(IChatAssistant assistant, IConversationService conversations)
    {
        _assistant = assistant;
        _conversations = conversations;
    }

    private string UserId => User.FindFirstValue(ClaimTypes.NameIdentifier)!;

    public class AskRequest
    {
        public string? Message { get; set; }
    }

    // GET: /Chat/History  -> toàn bộ tin của cuộc trò chuyện đang mở
    [HttpGet]
    public async Task<IActionResult> History()
    {
        var conv = await _conversations.GetOrCreateAsync(UserId, User.Identity?.Name);
        var messages = await _conversations.GetMessagesAsync(conv.Id);
        return ToJson(messages, conv.Mode);
    }

    // GET: /Chat/Poll?after=123  -> tin mới (vd nhân viên vừa trả lời)
    [HttpGet]
    public async Task<IActionResult> Poll(int after)
    {
        var conv = await _conversations.GetOrCreateAsync(UserId, User.Identity?.Name);
        var messages = await _conversations.GetMessagesAsync(conv.Id, after);
        return ToJson(messages, conv.Mode);
    }

    // POST: /Chat/Ask   body: { "message": "..." }
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Ask([FromBody] AskRequest request, CancellationToken ct)
    {
        var result = await _assistant.SendAsync(UserId, User.Identity?.Name, request?.Message ?? string.Empty, ct);
        return ToJson(result.Messages, result.Mode);
    }

    // POST: /Chat/AskImage   (multipart/form-data: image, message, thumb)
    [HttpPost]
    [ValidateAntiForgeryToken]
    [RequestSizeLimit(8_000_000)]
    public async Task<IActionResult> AskImage(IFormFile? image, string? message, string? thumb, CancellationToken ct)
    {
        if (image == null || image.Length == 0) return BadRequest(new { error = "Bạn chọn ảnh giúp mình nha." });
        if (image.Length > MaxImageBytes) return BadRequest(new { error = "Ảnh lớn quá (tối đa 5MB), bạn chọn ảnh nhỏ hơn nha." });

        using var ms = new MemoryStream();
        await image.CopyToAsync(ms, ct);
        var bytes = ms.ToArray();

        var mediaType = DetectImageType(bytes);
        if (mediaType == null) return BadRequest(new { error = "Mình chỉ đọc được ảnh JPG, PNG, WEBP hoặc GIF thôi bạn ơi." });

        var note = message?.Length > 300 ? message[..300] : message;
        var result = await _assistant.SendImageAsync(UserId, User.Identity?.Name, bytes, mediaType, note, thumb, ct);
        return ToJson(result.Messages, result.Mode);
    }

    // POST: /Chat/Reset  -> đóng cuộc cũ, bắt đầu cuộc trò chuyện mới
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Reset()
    {
        await _conversations.CloseOpenAsync(UserId);
        return ToJson(Array.Empty<ChatMessageView>(), ChatMode.Bot);
    }

    /// <summary>Xác định loại ảnh theo vài byte đầu file (không tin phần mở rộng / Content-Type).</summary>
    private static string? DetectImageType(byte[] b)
    {
        if (b.Length > 3 && b[0] == 0xFF && b[1] == 0xD8 && b[2] == 0xFF) return "image/jpeg";
        if (b.Length > 8 && b[0] == 0x89 && b[1] == 0x50 && b[2] == 0x4E && b[3] == 0x47) return "image/png";
        if (b.Length > 12 && b[0] == 'R' && b[1] == 'I' && b[2] == 'F' && b[3] == 'F' && b[8] == 'W' && b[9] == 'E' && b[10] == 'B' && b[11] == 'P') return "image/webp";
        if (b.Length > 6 && b[0] == 'G' && b[1] == 'I' && b[2] == 'F') return "image/gif";
        return null;
    }

    private IActionResult ToJson(IEnumerable<ChatMessageView> messages, ChatMode mode)
    {
        return Json(new
        {
            mode = mode == ChatMode.Human ? "human" : "bot",
            messages = messages.Select(m => ToJsonMessage(m, Url))
        });
    }

    /// <summary>Dạng JSON của một tin nhắn, dùng chung cho khung chat khách và hộp thư nhân viên.</summary>
    public static object ToJsonMessage(ChatMessageView m, IUrlHelper url) => new
    {
        id = m.Id,
        sender = m.Sender switch
        {
            ChatSender.Customer => "user",
            ChatSender.Staff => "staff",
            ChatSender.System => "system",
            _ => "bot"
        },
        content = m.Content,
        staffName = m.StaffName,
        img = m.ImageDataUrl,
        at = new DateTimeOffset(m.CreatedAt).ToUnixTimeMilliseconds(),
        products = m.Products.Select(p => new
        {
            id = p.Id,
            name = p.Name,
            partNumber = p.PartNumber,
            price = p.Price,
            stock = p.Stock,
            imageUrl = p.ImageUrl,
            url = url.Action("Detail", "Shop", new { id = p.Id })
        })
    };
}

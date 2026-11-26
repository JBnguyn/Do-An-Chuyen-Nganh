using AutoPartsManagement.Data.Models;
using AutoPartsManagement.Services.Interfaces;
using AutoPartsManagement.Services.Common;
using AutoPartsManagement.Services.Models;
using AutoPartsManagement.Web.Identity;
using AutoPartsManagement.Web.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;

namespace AutoPartsManagement.Web.Controllers;

/// <summary>
/// Hộp thư nhân viên: xem các cuộc trò chuyện của khách với bot, nhắn thay bot,
/// trả cuộc trò chuyện lại cho bot. Trang chi tiết tự hỏi server vài giây một lần để lấy tin mới.
/// </summary>
[Authorize(Roles = AppRoles.Admin)]
public class InboxController : Controller
{
    private const int PageSize = 20;

    private readonly IConversationService _conversations;
    private readonly IOrderService _orders;
    private readonly ZaloBot _zalo;
    private readonly IZaloCareService _care;
    private readonly IMaintenanceService _maintenance;
    private readonly IBotSettingService _settings;
    private readonly UserManager<IdentityUser> _users;

    public InboxController(IConversationService conversations, IOrderService orders, ZaloBot zalo,
        IZaloCareService care, IMaintenanceService maintenance, IBotSettingService settings, UserManager<IdentityUser> users)
    {
        _conversations = conversations;
        _orders = orders;
        _zalo = zalo;
        _care = care;
        _maintenance = maintenance;
        _settings = settings;
        _users = users;
    }

    private string StaffName => User.Identity?.Name ?? "Nhân viên";

    // GET: /Inbox?filter=NeedsAttention&search=...
    public async Task<IActionResult> Index(InboxFilter filter = InboxFilter.All, string? search = null, int page = 1)
    {
        ViewData["Filter"] = filter;
        ViewData["Search"] = search;
        ViewData["WaitingCount"] = await _conversations.CountNeedsAttentionAsync();
        return View(await _conversations.GetInboxAsync(filter, search, page, PageSize));
    }

    // GET: /Inbox/Detail/5?accountSearch=...
    public async Task<IActionResult> Detail(int id, string? accountSearch = null)
    {
        var conv = await _conversations.GetAsync(id);
        if (conv == null) return NotFound();

        await _conversations.MarkSeenByStaffAsync(id);
        ViewData["Orders"] = (await _orders.GetByUserAsync(conv.UserId)).Take(5).ToList();
        ViewData["State"] = await _conversations.LoadStateAsync(id);

        // Khách Zalo: cho Admin liên kết thay khách với tài khoản web
        if (conv.Channel == ChatChannel.Zalo && ZaloIds.FromUserId(conv.UserId) is { } chatId)
        {
            var link = await _care.GetLinkByChatAsync(chatId);
            ViewData["LinkedUser"] = link == null ? null : (await _users.FindByIdAsync(link.UserId))?.UserName ?? link.UserId;
            ViewData["AccountSearch"] = accountSearch;
            ViewData["Accounts"] = await _care.SearchAccountsAsync(accountSearch);
        }
        return View(conv);
    }

    // POST: /Inbox/LinkAccount/5   (form: userId)  -> Admin liên kết Zalo của khách với tài khoản web
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> LinkAccount(int id, string userId)
    {
        var conv = await _conversations.GetAsync(id);
        if (conv == null) return NotFound();
        if (conv.Channel != ChatChannel.Zalo || ZaloIds.FromUserId(conv.UserId) is not { } chatId)
        {
            TempData["Error"] = "Chỉ liên kết được cuộc trò chuyện từ Zalo.";
            return RedirectToAction(nameof(Detail), new { id });
        }

        var zaloName = conv.CustomerName?.StartsWith("Zalo · ") == true ? conv.CustomerName["Zalo · ".Length..] : conv.CustomerName;
        var result = await _care.AdminLinkAsync(userId, chatId, zaloName);
        if (!result.Succeeded)
        {
            TempData["Error"] = result.Message;
            return RedirectToAction(nameof(Detail), new { id });
        }

        // Báo cho khách biết trên Zalo (tin vẫn lưu vào cuộc trò chuyện dù gửi lỗi)
        var text = ChatText.Personalize(ZaloCare.LinkedMessage(await _maintenance.GetVehiclesAsync(userId), byStaff: true),
            await _settings.GetAsync());
        var saved = await _conversations.AddMessageAsync(id, ChatSender.Bot, text);
        var sent = await _zalo.SendMessageAsync(chatId, saved);

        TempData["Success"] = result.Message + (sent.Ok ? " Đã nhắn báo cho khách trên Zalo." : "");
        if (!sent.Ok) TempData["Error"] = "Đã liên kết nhưng chưa nhắn báo được cho khách. " + sent.Error;
        return RedirectToAction(nameof(Detail), new { id });
    }

    // POST: /Inbox/UnlinkAccount/5
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> UnlinkAccount(int id)
    {
        var conv = await _conversations.GetAsync(id);
        if (conv == null) return NotFound();
        if (ZaloIds.FromUserId(conv.UserId) is not { } chatId) return RedirectToAction(nameof(Detail), new { id });

        var result = await _care.UnlinkChatAsync(chatId);
        TempData[result.Succeeded ? "Success" : "Error"] = result.Message;
        return RedirectToAction(nameof(Detail), new { id });
    }

    // GET: /Inbox/Messages/5?after=10  -> tin mới (JSON) cho trang chi tiết
    [HttpGet]
    public async Task<IActionResult> Messages(int id, int after = 0)
    {
        var conv = await _conversations.GetAsync(id);
        if (conv == null) return NotFound();
        var messages = await _conversations.GetMessagesAsync(id, after);
        if (messages.Any(m => m.Sender == ChatSender.Customer)) await _conversations.MarkSeenByStaffAsync(id);
        return Json(new
        {
            mode = conv.Mode == ChatMode.Human ? "human" : "bot",
            closed = conv.IsClosed,
            needsAttention = conv.NeedsAttention,
            messages = messages.Select(m => ChatController.ToJsonMessage(m, Url))
        });
    }

    // POST: /Inbox/Send/5   (form: text)  -> nhân viên nhắn cho khách
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Send(int id, string? text)
    {
        var result = await _conversations.StaffReplyAsync(id, StaffName, (text ?? string.Empty).Trim());

        // Khách nhắn từ Zalo -> gửi tin của nhân viên sang Zalo (tin đã lưu dù gửi lỗi)
        string? warning = null;
        if (result.Succeeded) warning = await PushToZaloAsync(id);

        if (IsAjax) return result.Succeeded ? Json(new { warning }) : BadRequest(new { error = result.Message });
        if (!result.Succeeded) TempData["Error"] = result.Message;
        else if (warning != null) TempData["Error"] = warning;
        return RedirectToAction(nameof(Detail), new { id });
    }

    // POST: /Inbox/ReturnToBot/5
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> ReturnToBot(int id)
    {
        var result = await _conversations.ReturnToBotAsync(id, StaffName);
        TempData[result.Succeeded ? "Success" : "Error"] = result.Succeeded ? "Đã chuyển cuộc trò chuyện lại cho bot." : result.Message;
        return RedirectToAction(nameof(Detail), new { id });
    }

    // GET: /Inbox/WaitingCount  -> số cuộc chờ nhân viên (cho số đỏ trên menu)
    [HttpGet]
    public async Task<IActionResult> WaitingCount() => Json(new { count = await _conversations.CountNeedsAttentionAsync() });

    /// <summary>Gửi tin nhân viên vừa nhắn sang Zalo nếu là khách Zalo. Lỗi thì trả câu cảnh báo.</summary>
    private async Task<string?> PushToZaloAsync(int conversationId)
    {
        var conv = await _conversations.GetAsync(conversationId);
        if (conv?.Channel != ChatChannel.Zalo || ZaloIds.FromUserId(conv.UserId) is not { } chatId) return null;

        var last = (await _conversations.GetMessagesAsync(conversationId))
            .LastOrDefault(m => m.Sender == ChatSender.Staff);
        if (last == null) return null;

        var sent = await _zalo.SendMessageAsync(chatId, last);
        return sent.Ok ? null : "Tin đã lưu nhưng chưa gửi được sang Zalo. " + sent.Error;
    }

    private bool IsAjax => Request.Headers["X-Requested-With"] == "XMLHttpRequest";
}

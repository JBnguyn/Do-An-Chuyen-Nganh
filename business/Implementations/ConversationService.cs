using System.Text.Json;
using AutoPartsManagement.Data.Context;
using AutoPartsManagement.Data.Models;
using AutoPartsManagement.Services.Common;
using AutoPartsManagement.Services.Interfaces;
using AutoPartsManagement.Services.Models;
using Microsoft.EntityFrameworkCore;

namespace AutoPartsManagement.Services.Implementations;

public class ConversationService : IConversationService
{
    private const int MaxContentLength = 2000;
    private const int MaxMessagesReturned = 200;

    private readonly ApplicationDbContext _db;

    public ConversationService(ApplicationDbContext db)
    {
        _db = db;
    }

    public async Task<ChatConversation> GetOrCreateAsync(string userId, string? customerName, ChatChannel channel = ChatChannel.Web)
    {
        var conv = await _db.ChatConversations
            .Where(c => c.UserId == userId && !c.IsClosed)
            .OrderByDescending(c => c.Id)
            .FirstOrDefaultAsync();
        if (conv != null) return conv;

        conv = new ChatConversation
        {
            UserId = userId,
            Channel = channel,
            CustomerName = customerName?.Length > 200 ? customerName[..200] : customerName,
            CreatedAt = DateTime.Now,
            LastMessageAt = DateTime.Now
        };
        _db.ChatConversations.Add(conv);
        await _db.SaveChangesAsync();
        return conv;
    }

    public Task<ChatConversation?> GetAsync(int id) =>
        _db.ChatConversations.AsNoTracking().FirstOrDefaultAsync(c => c.Id == id);

    public async Task RenameCustomerAsync(int conversationId, string customerName)
    {
        var conv = await _db.ChatConversations.FirstOrDefaultAsync(c => c.Id == conversationId);
        if (conv == null) return;
        conv.CustomerName = customerName.Length > 200 ? customerName[..200] : customerName;
        await _db.SaveChangesAsync();
    }

    public async Task<List<ChatMessageView>> GetMessagesAsync(int conversationId, int afterId = 0)
    {
        var rows = await _db.ConversationMessages
            .AsNoTracking()
            .Where(m => m.ConversationId == conversationId && m.Id > afterId)
            .OrderByDescending(m => m.Id)
            .Take(MaxMessagesReturned)
            .ToListAsync();
        return rows.OrderBy(m => m.Id).Select(ToView).ToList();
    }

    public async Task<ChatMessageView> AddMessageAsync(int conversationId, ChatSender sender, string content,
        IReadOnlyList<ChatProduct>? products = null, string? staffName = null, bool usedAi = false, string? imageDataUrl = null)
    {
        var conv = await _db.ChatConversations.FirstAsync(c => c.Id == conversationId);
        content = (content ?? string.Empty).Trim();
        if (content.Length > MaxContentLength) content = content[..MaxContentLength];

        var msg = new ConversationMessage
        {
            ConversationId = conversationId,
            Sender = sender,
            Content = content,
            ProductsJson = products is { Count: > 0 } ? JsonSerializer.Serialize(products) : null,
            StaffName = staffName,
            UsedAi = usedAi,
            ImageDataUrl = imageDataUrl,
            CreatedAt = DateTime.Now
        };
        _db.ConversationMessages.Add(msg);

        conv.LastMessageAt = msg.CreatedAt;
        if (sender == ChatSender.Customer)
        {
            conv.UnreadForStaff++;
            if (conv.Mode == ChatMode.Human) conv.NeedsAttention = true; // khách nhắn tiếp, nhân viên cần trả lời
        }
        await _db.SaveChangesAsync();
        return ToView(msg);
    }

    public async Task<ChatState> LoadStateAsync(int conversationId)
    {
        var json = await _db.ChatConversations.Where(c => c.Id == conversationId).Select(c => c.StateJson).FirstOrDefaultAsync();
        if (string.IsNullOrWhiteSpace(json)) return new ChatState();
        try { return JsonSerializer.Deserialize<ChatState>(json) ?? new ChatState(); }
        catch (JsonException) { return new ChatState(); } // dữ liệu cũ hỏng thì bắt đầu lại
    }

    public async Task SaveStateAsync(int conversationId, ChatState state)
    {
        var conv = await _db.ChatConversations.FirstAsync(c => c.Id == conversationId);
        conv.StateJson = JsonSerializer.Serialize(state);
        await _db.SaveChangesAsync();
    }

    public async Task HandoffAsync(int conversationId, string reason)
    {
        var conv = await _db.ChatConversations.FirstAsync(c => c.Id == conversationId);
        var alreadyWaiting = conv.Mode == ChatMode.Human && conv.NeedsAttention;
        conv.Mode = ChatMode.Human;
        conv.NeedsAttention = true;
        conv.HandoffAt = DateTime.Now;
        conv.StaffActiveAt = null;
        conv.HandoffReason = reason.Length > 200 ? reason[..200] : reason;

        if (!alreadyWaiting)
        {
            _db.Notifications.Add(new Notification
            {
                Type = NotificationTypes.ChatHandoff,
                Title = "Khách cần nhân viên hỗ trợ",
                Message = $"{conv.CustomerName ?? "Khách"}: {conv.HandoffReason}",
                Link = $"/Inbox/Detail/{conv.Id}",
                CreatedAt = DateTime.Now
            });
        }
        await _db.SaveChangesAsync();
    }

    public async Task RequestStaffLaterAsync(int conversationId, string reason)
    {
        var conv = await _db.ChatConversations.FirstAsync(c => c.Id == conversationId);
        var alreadyWaiting = conv.NeedsAttention;
        conv.NeedsAttention = true;
        var label = reason + " (ngoài giờ)";
        conv.HandoffReason = label.Length > 200 ? label[..200] : label;

        if (!alreadyWaiting)
        {
            _db.Notifications.Add(new Notification
            {
                Type = NotificationTypes.ChatHandoff,
                Title = "Khách cần nhân viên (ngoài giờ)",
                Message = $"{conv.CustomerName ?? "Khách"}: {reason}. Bot đang trả lời tạm, liên hệ lại khi vào ca.",
                Link = $"/Inbox/Detail/{conv.Id}",
                CreatedAt = DateTime.Now
            });
        }
        await _db.SaveChangesAsync();
    }

    public async Task<ServiceResult> StaffReplyAsync(int conversationId, string staffName, string text)
    {
        if (string.IsNullOrWhiteSpace(text)) return ServiceResult.Failure("Vui lòng nhập nội dung tin nhắn.");
        var conv = await _db.ChatConversations.FirstOrDefaultAsync(c => c.Id == conversationId);
        if (conv == null) return ServiceResult.Failure("Không tìm thấy cuộc trò chuyện.");
        if (conv.IsClosed) return ServiceResult.Failure("Khách đã kết thúc cuộc trò chuyện này.");

        if (conv.Mode != ChatMode.Human)
        {
            _db.ConversationMessages.Add(new ConversationMessage
            {
                ConversationId = conv.Id, Sender = ChatSender.System,
                Content = $"Nhân viên {staffName} đã tham gia cuộc trò chuyện", CreatedAt = DateTime.Now
            });
            conv.Mode = ChatMode.Human;
            conv.HandoffAt ??= DateTime.Now;
        }
        conv.NeedsAttention = false;
        conv.UnreadForStaff = 0;
        conv.StaffActiveAt = DateTime.Now;
        await _db.SaveChangesAsync();

        await AddMessageAsync(conv.Id, ChatSender.Staff, text, staffName: staffName);
        return ServiceResult.Success();
    }

    public async Task<ServiceResult> ReturnToBotAsync(int conversationId, string? staffName = null)
    {
        var conv = await _db.ChatConversations.FirstOrDefaultAsync(c => c.Id == conversationId);
        if (conv == null) return ServiceResult.Failure("Không tìm thấy cuộc trò chuyện.");
        if (conv.Mode == ChatMode.Bot) return ServiceResult.Success();

        conv.Mode = ChatMode.Bot;
        conv.NeedsAttention = false;
        conv.HandoffReason = null;
        _db.ConversationMessages.Add(new ConversationMessage
        {
            ConversationId = conv.Id, Sender = ChatSender.System,
            Content = staffName == null
                ? "Trợ lý tự động tiếp tục hỗ trợ bạn"
                : $"Nhân viên {staffName} đã chuyển lại cho trợ lý tự động",
            CreatedAt = DateTime.Now
        });
        await _db.SaveChangesAsync();
        return ServiceResult.Success("Đã chuyển lại cho bot.");
    }

    public async Task<bool> AutoReturnIfIdleAsync(int conversationId, TimeSpan idle)
    {
        var conv = await _db.ChatConversations.AsNoTracking().FirstOrDefaultAsync(c => c.Id == conversationId);
        if (conv == null || conv.Mode != ChatMode.Human) return false;
        var lastStaff = conv.StaffActiveAt ?? conv.HandoffAt ?? conv.LastMessageAt;
        if (DateTime.Now - lastStaff < idle) return false;
        await ReturnToBotAsync(conversationId);
        return true;
    }

    public async Task MarkSeenByStaffAsync(int conversationId)
    {
        var conv = await _db.ChatConversations.FirstOrDefaultAsync(c => c.Id == conversationId);
        if (conv == null || conv.UnreadForStaff == 0) return;
        conv.UnreadForStaff = 0;
        await _db.SaveChangesAsync();
    }

    public async Task CloseOpenAsync(string userId)
    {
        var open = await _db.ChatConversations.Where(c => c.UserId == userId && !c.IsClosed).ToListAsync();
        foreach (var c in open)
        {
            c.IsClosed = true;
            c.NeedsAttention = false;
        }
        await _db.SaveChangesAsync();
    }

    public Task<PagedResult<ChatConversation>> GetInboxAsync(InboxFilter filter, string? search, int page, int pageSize)
    {
        IQueryable<ChatConversation> query = _db.ChatConversations.AsNoTracking()
            .Where(c => c.Messages.Any(m => m.Sender == ChatSender.Customer)); // bỏ cuộc mới mở mà khách chưa nhắn

        query = filter switch
        {
            InboxFilter.NeedsAttention => query.Where(c => c.NeedsAttention),
            InboxFilter.Human => query.Where(c => c.Mode == ChatMode.Human && !c.IsClosed),
            _ => query
        };

        if (!string.IsNullOrWhiteSpace(search))
        {
            var s = search.Trim();
            query = int.TryParse(s.TrimStart('#'), out var id)
                ? query.Where(c => c.Id == id)
                : query.Where(c => c.CustomerName != null && c.CustomerName.Contains(s)
                                   || c.Messages.Any(m => m.Content.Contains(s)));
        }

        return query
            .OrderByDescending(c => c.NeedsAttention)
            .ThenByDescending(c => c.LastMessageAt)
            .ToPagedResultAsync(page, pageSize);
    }

    public Task<int> CountNeedsAttentionAsync() => _db.ChatConversations.CountAsync(c => c.NeedsAttention && !c.IsClosed);

    private static ChatMessageView ToView(ConversationMessage m)
    {
        IReadOnlyList<ChatProduct> products = Array.Empty<ChatProduct>();
        if (!string.IsNullOrEmpty(m.ProductsJson))
        {
            try { products = JsonSerializer.Deserialize<List<ChatProduct>>(m.ProductsJson) ?? new(); }
            catch (JsonException) { /* bỏ qua thẻ hỏng */ }
        }
        return new ChatMessageView(m.Id, m.Sender, m.Content, products, m.ImageDataUrl, m.StaffName, m.CreatedAt);
    }
}

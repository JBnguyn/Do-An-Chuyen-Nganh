using AutoPartsManagement.Data.Models;
using AutoPartsManagement.Services.Common;
using AutoPartsManagement.Services.Models;

namespace AutoPartsManagement.Services.Interfaces;

/// <summary>Lưu cuộc trò chuyện, tin nhắn; chuyển qua lại giữa bot và nhân viên.</summary>
public interface IConversationService
{
    /// <summary>Cuộc trò chuyện đang mở của khách, chưa có thì tạo mới.</summary>
    Task<ChatConversation> GetOrCreateAsync(string userId, string? customerName);

    Task<ChatConversation?> GetAsync(int id);

    /// <summary>Tin nhắn có Id lớn hơn afterId (để trình duyệt lấy tin mới), cũ trước.</summary>
    Task<List<ChatMessageView>> GetMessagesAsync(int conversationId, int afterId = 0);

    Task<ChatMessageView> AddMessageAsync(int conversationId, ChatSender sender, string content,
        IReadOnlyList<ChatProduct>? products = null, string? staffName = null, bool usedAi = false, string? imageDataUrl = null);

    Task<ChatState> LoadStateAsync(int conversationId);
    Task SaveStateAsync(int conversationId, ChatState state);

    /// <summary>Chuyển cho nhân viên (khách khiếu nại / đòi gặp người) và báo cho Admin.</summary>
    Task HandoffAsync(int conversationId, string reason);

    /// <summary>Nhân viên nhắn cho khách; cuộc trò chuyện chuyển sang chế độ nhân viên.</summary>
    Task<ServiceResult> StaffReplyAsync(int conversationId, string staffName, string text);

    /// <summary>Nhân viên trả cuộc trò chuyện lại cho bot.</summary>
    Task<ServiceResult> ReturnToBotAsync(int conversationId, string? staffName = null);

    /// <summary>Đang ở chế độ nhân viên mà nhân viên không nhắn gì quá <paramref name="idle"/> thì trả lại cho bot.</summary>
    Task<bool> AutoReturnIfIdleAsync(int conversationId, TimeSpan idle);

    Task MarkSeenByStaffAsync(int conversationId);

    /// <summary>Khách bắt đầu cuộc trò chuyện mới: đóng cuộc đang mở.</summary>
    Task CloseOpenAsync(string userId);

    Task<PagedResult<ChatConversation>> GetInboxAsync(InboxFilter filter, string? search, int page, int pageSize);

    /// <summary>Số cuộc trò chuyện đang chờ nhân viên.</summary>
    Task<int> CountNeedsAttentionAsync();
}

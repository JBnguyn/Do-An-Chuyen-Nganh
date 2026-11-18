using System.ComponentModel.DataAnnotations;

namespace AutoPartsManagement.Data.Models;

/// <summary>
/// Một cuộc trò chuyện giữa khách (tài khoản đăng nhập) với cửa hàng trong khung chat.
/// Bot trả lời tự động; khi khách cần gặp người thật thì nhân viên tiếp nhận (Mode = Human).
/// </summary>
public class ChatConversation
{
    public int Id { get; set; }

    /// <summary>Tài khoản của khách (AspNetUsers.Id).</summary>
    [Required, StringLength(450)]
    public string UserId { get; set; } = string.Empty;

    /// <summary>Tên hiển thị trong hộp thư nhân viên (email đăng nhập hoặc tên khách).</summary>
    [StringLength(200)]
    public string? CustomerName { get; set; }

    /// <summary>Ai đang trả lời khách: bot hay nhân viên.</summary>
    public ChatMode Mode { get; set; } = ChatMode.Bot;

    /// <summary>Khách đang chờ nhân viên trả lời.</summary>
    public bool NeedsAttention { get; set; }

    /// <summary>Số tin của khách nhân viên chưa xem.</summary>
    public int UnreadForStaff { get; set; }

    /// <summary>Khách bấm "Cuộc trò chuyện mới" thì cuộc cũ được đóng lại.</summary>
    public bool IsClosed { get; set; }

    /// <summary>Lý do chuyển cho nhân viên (vd: khách khiếu nại).</summary>
    [StringLength(200)]
    public string? HandoffReason { get; set; }

    /// <summary>Trạng thái đặt hàng trong chat (giỏ, thông tin nhận hàng...) dạng JSON.</summary>
    public string? StateJson { get; set; }

    public DateTime? HandoffAt { get; set; }

    /// <summary>Lần cuối nhân viên nhắn trong cuộc này (để tự trả lại cho bot khi nhân viên vắng).</summary>
    public DateTime? StaffActiveAt { get; set; }

    public DateTime CreatedAt { get; set; } = DateTime.Now;
    public DateTime LastMessageAt { get; set; } = DateTime.Now;

    public virtual ICollection<ConversationMessage> Messages { get; set; } = new List<ConversationMessage>();
}

public enum ChatMode
{
    [Display(Name = "Bot")] Bot = 0,
    [Display(Name = "Nhân viên")] Human = 1
}

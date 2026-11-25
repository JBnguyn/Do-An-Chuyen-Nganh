using System.ComponentModel.DataAnnotations;

namespace AutoPartsManagement.Data.Models;

/// <summary>Một tin nhắn trong cuộc trò chuyện.</summary>
public class ConversationMessage
{
    public int Id { get; set; }

    public int ConversationId { get; set; }

    public ChatSender Sender { get; set; }

    [Required, StringLength(2000)]
    public string Content { get; set; } = string.Empty;

    /// <summary>Thẻ sản phẩm kèm theo tin của bot (JSON), lưu lại để hiện đúng như lúc gửi.</summary>
    public string? ProductsJson { get; set; }

    /// <summary>Ảnh nhỏ khách gửi (data URL, đã thu nhỏ trên trình duyệt).</summary>
    public string? ImageDataUrl { get; set; }

    /// <summary>Tên nhân viên đã nhắn (khi Sender = Staff).</summary>
    [StringLength(100)]
    public string? StaffName { get; set; }

    /// <summary>Tin của bot do AI viết (false = trả lời theo mẫu / code).</summary>
    public bool UsedAi { get; set; }

    public DateTime CreatedAt { get; set; } = DateTime.Now;

    public virtual ChatConversation? Conversation { get; set; }
}

public enum ChatSender
{
    Customer = 0,
    Bot = 1,
    Staff = 2,
    /// <summary>Dòng thông báo của hệ thống, vd "Nhân viên đã tham gia".</summary>
    System = 3
}

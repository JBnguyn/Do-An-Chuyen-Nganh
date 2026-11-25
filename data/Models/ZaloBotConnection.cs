using System.ComponentModel.DataAnnotations;

namespace AutoPartsManagement.Data.Models;

/// <summary>
/// Bot Zalo đang gắn với cửa hàng (tạo bằng Zalo Bot Manager). Bảng chỉ có 1 dòng, Admin cài ở trang Kết nối Zalo.
/// Bot Token và webhook secret được mã hóa (ASP.NET Data Protection) trước khi lưu, database chỉ giữ bản mã hóa.
/// </summary>
public class ZaloBotConnection
{
    public int Id { get; set; }

    /// <summary>Bot Token đã mã hóa.</summary>
    [Required]
    public string BotTokenProtected { get; set; } = string.Empty;

    /// <summary>Secret gửi kèm setWebhook (tự sinh ngẫu nhiên), đã mã hóa.</summary>
    [Required]
    public string WebhookSecretProtected { get; set; } = string.Empty;

    /// <summary>Địa chỉ https công khai của web lúc đăng ký webhook (vd link ngrok).</summary>
    [StringLength(300)]
    public string? PublicBaseUrl { get; set; }

    /// <summary>Mã bot (getMe.id).</summary>
    [StringLength(100)]
    public string? BotId { get; set; }

    /// <summary>Tên bot hiện cho khách.</summary>
    [StringLength(200)]
    public string? BotName { get; set; }

    /// <summary>Link mở chat với bot trên Zalo (vd https://zalo.me/...) - nút "Chat qua Zalo" ở khung chat web.</summary>
    [StringLength(300)]
    public string? ChatLink { get; set; }

    /// <summary>Lần đăng ký webhook thành công gần nhất.</summary>
    public DateTime? WebhookRegisteredAt { get; set; }

    public DateTime ConnectedAt { get; set; } = DateTime.Now;
}

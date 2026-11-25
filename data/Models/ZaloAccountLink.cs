using System.ComponentModel.DataAnnotations;

namespace AutoPartsManagement.Data.Models;

/// <summary>
/// Liên kết tài khoản web của khách với Zalo (khách nhắn mã liên kết cho bot Zalo).
/// Nhờ đó bot biết xe của khách (Xe của tôi) để tự nhắc bảo dưỡng qua Zalo và gợi ý đúng xe khi chẩn đoán.
/// Mỗi tài khoản web liên kết với tối đa 1 Zalo và ngược lại.
/// </summary>
public class ZaloAccountLink
{
    public int Id { get; set; }

    /// <summary>Tài khoản web (AspNetUsers.Id).</summary>
    [Required, StringLength(450)]
    public string UserId { get; set; } = string.Empty;

    /// <summary>chat_id của khách trên bot Zalo.</summary>
    [Required, StringLength(100)]
    public string ChatId { get; set; } = string.Empty;

    /// <summary>Tên Zalo của khách lúc liên kết.</summary>
    [StringLength(200)]
    public string? ZaloName { get; set; }

    public DateTime LinkedAt { get; set; } = DateTime.Now;
}

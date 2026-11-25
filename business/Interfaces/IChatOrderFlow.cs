using AutoPartsManagement.Services.Models;

namespace AutoPartsManagement.Services.Interfaces;

/// <summary>
/// Phần chatbot do code xử lý (không để AI làm): đặt hàng trong khung chat, tra cứu đơn, gửi ảnh sản phẩm.
/// </summary>
public interface IChatOrderFlow
{
    /// <summary>
    /// Xử lý một tin nhắn của khách. Trả về null nếu tin này không thuộc phần code lo
    /// (khi đó bot trả lời như bình thường: tư vấn, hỏi đáp).
    /// </summary>
    /// <param name="mentionedProductIds">Sản phẩm tìm được theo nội dung tin nhắn, khớp nhất trước.</param>
    Task<FlowReply?> HandleAsync(string userId, ChatState state, string message, IReadOnlyList<int> mentionedProductIds);
}

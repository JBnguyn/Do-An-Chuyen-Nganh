using AutoPartsManagement.Data.Models;

namespace AutoPartsManagement.Services.Models;

/// <summary>Sản phẩm hiển thị dạng thẻ trong khung chat.</summary>
public record ChatProduct(int Id, string Name, string PartNumber, decimal Price, int Stock, string? ImageUrl);

/// <summary>Bước đặt hàng trong khung chat.</summary>
public enum ChatStage
{
    /// <summary>Khách đang xem / hỏi sản phẩm.</summary>
    Browsing = 0,
    /// <summary>Giỏ trong chat đã có hàng, đang hỏi khách mua thêm hay lên đơn.</summary>
    CartOpen = 1,
    /// <summary>Đã hỏi khách có giao về địa chỉ của đơn trước không.</summary>
    AskSavedInfo = 2,
    /// <summary>Đang hỏi tên, số điện thoại, địa chỉ.</summary>
    CollectingInfo = 3,
    /// <summary>Đã đọc lại đơn, chờ khách đồng ý.</summary>
    Confirming = 4
}

/// <summary>
/// Trạng thái đặt hàng của một cuộc trò chuyện, lưu dạng JSON trong ChatConversation.StateJson.
/// </summary>
public class ChatState
{
    public ChatStage Stage { get; set; } = ChatStage.Browsing;

    /// <summary>Giỏ hàng trong chat (chỉ code sửa, không để AI sửa).</summary>
    public List<CartLine> Cart { get; set; } = new();

    public string? Name { get; set; }
    public string? Phone { get; set; }
    public string? Address { get; set; }
    public string? Email { get; set; }

    /// <summary>Các sản phẩm bot vừa gửi thẻ (theo thứ tự) - để hiểu "cái thứ 2", "cái này".</summary>
    public List<int> Focus { get; set; } = new();

    /// <summary>Bot vừa hỏi lại để chẩn đoán (vd "xe kêu lúc nào?"): mã câu hỏi, xem CarDiagnosis.Clarifications.</summary>
    public string? PendingDiagnosis { get; set; }
    public DateTime? PendingDiagnosisAt { get; set; }

    /// <summary>Lần nhắc bảo dưỡng gần nhất qua Zalo (để hiểu khách trả lời "thay rồi" / số km).</summary>
    public int? ReminderVehicleId { get; set; }
    public List<string> ReminderItems { get; set; } = new();
    public DateTime? ReminderAt { get; set; }

    /// <summary>Đã báo "hết giờ làm việc" cho kỳ nghỉ nào (lúc mở cửa lại) - mỗi kỳ nghỉ chỉ báo một lần.</summary>
    public DateTime? AfterHoursNoticeUntil { get; set; }

    /// <summary>Đơn vừa tạo trong chat - chống tạo trùng khi khách "chốt" lại lần nữa.</summary>
    public int? LastOrderId { get; set; }
    public string? LastOrderKey { get; set; }
    public DateTime? LastOrderAt { get; set; }

    public bool HasAllInfo => !string.IsNullOrWhiteSpace(Name) && !string.IsNullOrWhiteSpace(Phone) && !string.IsNullOrWhiteSpace(Address);

    public void ClearCheckout()
    {
        Stage = ChatStage.Browsing;
        Cart.Clear();
    }
}

/// <summary>Kết quả xử lý một tin nhắn bằng code (đặt hàng, tra đơn...).</summary>
public record FlowReply(string Text, IReadOnlyList<int> ProductIds, int? OrderId = null)
{
    public static FlowReply Say(string text) => new(text, Array.Empty<int>());
}

/// <summary>Một tin nhắn trả về cho trình duyệt.</summary>
public record ChatMessageView(int Id, ChatSender Sender, string Content, IReadOnlyList<ChatProduct> Products,
    string? ImageDataUrl, string? StaffName, DateTime CreatedAt);

/// <summary>Bộ lọc ở hộp thư nhân viên.</summary>
public enum InboxFilter
{
    All = 0,
    NeedsAttention = 1,
    Human = 2
}

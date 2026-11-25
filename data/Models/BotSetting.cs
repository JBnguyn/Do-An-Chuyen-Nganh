using System.ComponentModel.DataAnnotations;

namespace AutoPartsManagement.Data.Models;

/// <summary>
/// Cấu hình trợ lý chat của cửa hàng. Bảng chỉ có 1 dòng, Admin sửa ở trang Cấu hình bot.
/// </summary>
public class BotSetting
{
    public int Id { get; set; }

    /// <summary>Tắt thì khung chat chỉ trả lời bằng danh sách sản phẩm tìm được, không gọi AI.</summary>
    public bool AiEnabled { get; set; } = true;

    [Required(ErrorMessage = "Vui lòng nhập tên bot")]
    [StringLength(50)]
    [Display(Name = "Tên bot")]
    public string BotName { get; set; } = "Trợ lý H AUTO";

    [Required(ErrorMessage = "Vui lòng nhập cách bot xưng hô")]
    [StringLength(20)]
    [Display(Name = "Bot xưng là")]
    public string BotPronoun { get; set; } = "mình";

    [Required(ErrorMessage = "Vui lòng nhập cách gọi khách")]
    [StringLength(20)]
    [Display(Name = "Gọi khách là")]
    public string CustomerPronoun { get; set; } = "bạn";

    [StringLength(200)]
    [Display(Name = "Giọng điệu")]
    public string Tone { get; set; } = "thân thiện, ngắn gọn";

    [Display(Name = "Mức dùng emoji")]
    public EmojiLevel EmojiLevel { get; set; } = EmojiLevel.Few;

    /// <summary>Giờ làm việc dạng chữ để bot nói với khách, tự ghép từ giờ mở / đóng và ngày làm việc khi lưu.</summary>
    [StringLength(200)]
    [Display(Name = "Giờ làm việc")]
    public string WorkingHours { get; set; } = "8:00 - 17:30, Thứ 2 - Thứ 7";

    /// <summary>Giờ nhân viên bắt đầu làm việc (giờ Việt Nam).</summary>
    [Display(Name = "Giờ bắt đầu")]
    public TimeOnly OpenTime { get; set; } = new(8, 0);

    /// <summary>Giờ nhân viên nghỉ (giờ Việt Nam).</summary>
    [Display(Name = "Giờ kết thúc")]
    public TimeOnly CloseTime { get; set; } = new(17, 30);

    /// <summary>Các ngày làm việc, theo số DayOfWeek (0 = Chủ nhật, 1 = Thứ 2 ... 6 = Thứ 7), cách nhau dấu phẩy.</summary>
    [StringLength(20)]
    [Display(Name = "Ngày làm việc")]
    public string WorkDays { get; set; } = "1,2,3,4,5,6";

    /// <summary>Ngoài giờ, lần đầu khách nhắn thì bot báo đã hết giờ làm việc của nhân viên (rồi vẫn tư vấn tiếp).</summary>
    [Display(Name = "Báo khách khi ngoài giờ làm việc")]
    public bool AfterHoursNotice { get; set; } = true;

    /// <summary>Câu bot nói khi ngoài giờ. {gio_lam_viec} và {mo_cua_lai} được thay bằng giờ thật.</summary>
    [StringLength(500)]
    [Display(Name = "Câu báo ngoài giờ")]
    public string? AfterHoursMessage { get; set; } = DefaultAfterHoursMessage;

    public const string DefaultAfterHoursMessage =
        "Dạ mình xin lỗi, hiện đã hết giờ làm việc của nhân viên cửa hàng (giờ làm việc {gio_lam_viec}). " +
        "Mình vẫn tư vấn phụ tùng, báo giá và lên đơn cho bạn bình thường nha. " +
        "Việc cần nhân viên xử lý sẽ được liên hệ lại lúc {mo_cua_lai}.";

    [StringLength(2000)]
    [Display(Name = "Chính sách đổi trả, bảo hành, giao hàng")]
    public string? Policies { get; set; } = "Giao hàng toàn quốc; bảo hành theo chính sách hãng.";

    public DateTime UpdatedAt { get; set; } = DateTime.Now;
}

public enum EmojiLevel
{
    [Display(Name = "Không dùng")] None = 0,
    [Display(Name = "Ít")] Few = 1,
    [Display(Name = "Nhiều")] Many = 2
}
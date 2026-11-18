using System.ComponentModel.DataAnnotations;

namespace AutoPartsManagement.Data.Models;

/// <summary>Câu hỏi thường gặp. Admin nhập, bot dùng để trả lời khách.</summary>
public class Faq
{
    public int Id { get; set; }

    [Required(ErrorMessage = "Vui lòng nhập câu hỏi")]
    [StringLength(300)]
    [Display(Name = "Câu hỏi")]
    public string Question { get; set; } = string.Empty;

    /// <summary>Các cụm từ khách hay dùng, cách nhau bởi dấu phẩy (vd: "doi tra, tra hang, hoan tien").</summary>
    [StringLength(300)]
    [Display(Name = "Từ khóa (cách nhau bởi dấu phẩy)")]
    public string? Keywords { get; set; }

    [Required(ErrorMessage = "Vui lòng nhập câu trả lời")]
    [StringLength(2000)]
    [Display(Name = "Câu trả lời")]
    public string Answer { get; set; } = string.Empty;

    [Display(Name = "Đang dùng")]
    public bool IsActive { get; set; } = true;

    [Display(Name = "Thứ tự")]
    public int SortOrder { get; set; }

    public DateTime UpdatedAt { get; set; } = DateTime.Now;
}

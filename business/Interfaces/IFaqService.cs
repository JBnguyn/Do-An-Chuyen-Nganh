using AutoPartsManagement.Data.Models;
using AutoPartsManagement.Services.Common;

namespace AutoPartsManagement.Services.Interfaces;

/// <summary>Câu hỏi thường gặp: Admin quản lý, bot dùng để trả lời.</summary>
public interface IFaqService
{
    Task<List<Faq>> GetAllAsync();
    Task<Faq?> GetByIdAsync(int id);
    Task<ServiceResult> CreateAsync(Faq faq);
    Task<ServiceResult> UpdateAsync(Faq faq);
    Task<ServiceResult> DeleteAsync(int id);

    /// <summary>Các câu hỏi đang dùng khớp với câu của khách, khớp nhiều nhất trước.</summary>
    Task<List<Faq>> FindAsync(string question, int take = 2);
}

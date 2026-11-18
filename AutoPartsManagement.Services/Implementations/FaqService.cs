using AutoPartsManagement.Data.Context;
using AutoPartsManagement.Data.Models;
using AutoPartsManagement.Services.Common;
using AutoPartsManagement.Services.Interfaces;
using Microsoft.EntityFrameworkCore;

namespace AutoPartsManagement.Services.Implementations;

public class FaqService : IFaqService
{
    private readonly ApplicationDbContext _db;

    public FaqService(ApplicationDbContext db)
    {
        _db = db;
    }

    public Task<List<Faq>> GetAllAsync() =>
        _db.Faqs.AsNoTracking().OrderBy(f => f.SortOrder).ThenBy(f => f.Id).ToListAsync();

    public Task<Faq?> GetByIdAsync(int id) => _db.Faqs.AsNoTracking().FirstOrDefaultAsync(f => f.Id == id);

    public async Task<ServiceResult> CreateAsync(Faq faq)
    {
        Clean(faq);
        faq.Id = 0;
        faq.UpdatedAt = DateTime.Now;
        _db.Faqs.Add(faq);
        await _db.SaveChangesAsync();
        return ServiceResult.Success("Đã thêm câu hỏi thường gặp.");
    }

    public async Task<ServiceResult> UpdateAsync(Faq faq)
    {
        var entity = await _db.Faqs.FirstOrDefaultAsync(f => f.Id == faq.Id);
        if (entity == null) return ServiceResult.Failure("Không tìm thấy câu hỏi.");
        Clean(faq);
        entity.Question = faq.Question;
        entity.Keywords = faq.Keywords;
        entity.Answer = faq.Answer;
        entity.IsActive = faq.IsActive;
        entity.SortOrder = faq.SortOrder;
        entity.UpdatedAt = DateTime.Now;
        await _db.SaveChangesAsync();
        return ServiceResult.Success("Đã lưu câu hỏi thường gặp.");
    }

    public async Task<ServiceResult> DeleteAsync(int id)
    {
        var entity = await _db.Faqs.FirstOrDefaultAsync(f => f.Id == id);
        if (entity == null) return ServiceResult.Failure("Không tìm thấy câu hỏi.");
        _db.Faqs.Remove(entity);
        await _db.SaveChangesAsync();
        return ServiceResult.Success("Đã xóa câu hỏi.");
    }

    /// <summary>
    /// Chấm điểm từng câu hỏi:
    /// - Khách gõ đúng một cụm từ khóa: +10 (cụm dài hơn được cộng thêm).
    /// - Trùng nhiều từ với câu hỏi mẫu (từ 60% số từ trở lên): + số từ trùng.
    /// </summary>
    public async Task<List<Faq>> FindAsync(string question, int take = 2)
    {
        var q = ChatText.Normalize(question);
        if (q.Length == 0) return new();
        var qWords = q.Split(' ').Where(w => w.Length >= 2 && !CommonWords.Contains(w)).ToHashSet();

        var faqs = await _db.Faqs.AsNoTracking().Where(f => f.IsActive).ToListAsync();
        return faqs
            .Select(f =>
            {
                var score = 0;
                foreach (var kw in (f.Keywords ?? "").Split(',', ';'))
                {
                    var k = ChatText.Normalize(kw);
                    if (k.Length >= 2 && ChatText.HasAny(q, k)) score += 10 + k.Split(' ').Length;
                }
                var fWords = ChatText.Normalize(f.Question).Split(' ')
                    .Where(w => w.Length >= 2 && !CommonWords.Contains(w)).ToHashSet();
                if (fWords.Count > 0)
                {
                    var same = fWords.Count(qWords.Contains);
                    if (same * 10 >= fWords.Count * 6) score += same;
                }
                return (f, score);
            })
            .Where(x => x.score > 0)
            .OrderByDescending(x => x.score)
            .ThenBy(x => x.f.SortOrder)
            .Take(take)
            .Select(x => x.f)
            .ToList();
    }

    private static readonly HashSet<string> CommonWords = new()
    {
        "co", "khong", "the", "duoc", "minh", "ban", "toi", "shop", "cho", "hoi", "la", "nao", "gi", "vay", "a", "oi",
        "nha", "nhe", "ah", "thi", "va", "voi", "cua", "bao", "nhieu", "sao", "lam", "muon", "can", "ve"
    };

    private static void Clean(Faq faq)
    {
        faq.Question = faq.Question.Trim();
        faq.Answer = faq.Answer.Trim();
        faq.Keywords = string.IsNullOrWhiteSpace(faq.Keywords) ? null : faq.Keywords.Trim();
    }
}

using AutoPartsManagement.Data.Context;
using AutoPartsManagement.Data.Models.Enums;
using AutoPartsManagement.Services.Interfaces;
using Microsoft.EntityFrameworkCore;

namespace AutoPartsManagement.Services.Implementations;

public class UserAccountService : IUserAccountService
{
    private readonly ApplicationDbContext _db;

    public UserAccountService(ApplicationDbContext db)
    {
        _db = db;
    }

    public async Task<Dictionary<string, UserActivity>> GetActivityAsync(IReadOnlyCollection<string> userIds)
    {
        if (userIds.Count == 0) return new();
        var ids = userIds.ToList();

        var customers = await _db.Customers.AsNoTracking()
            .Where(c => c.UserId != null && ids.Contains(c.UserId))
            .Select(c => new
            {
                UserId = c.UserId!,
                c.Name,
                c.Phone,
                Orders = c.Orders.Count,
                Spent = c.Orders.Where(o => o.Status != OrderStatus.Cancelled).Sum(o => (decimal?)o.TotalAmount) ?? 0
            })
            .ToListAsync();
        var vehicles = await _db.UserVehicles.AsNoTracking()
            .Where(v => ids.Contains(v.UserId))
            .GroupBy(v => v.UserId)
            .Select(g => new { UserId = g.Key, Count = g.Count() })
            .ToListAsync();
        var linked = await _db.ZaloAccountLinks.AsNoTracking()
            .Where(l => ids.Contains(l.UserId))
            .Select(l => new { l.UserId, Name = l.ZaloName ?? l.ChatId })
            .ToListAsync();

        return ids.Distinct().ToDictionary(id => id, id =>
        {
            var c = customers.FirstOrDefault(x => x.UserId == id);
            var zalo = linked.FirstOrDefault(l => l.UserId == id);
            return new UserActivity(
                c?.Orders ?? 0,
                c?.Spent ?? 0,
                vehicles.FirstOrDefault(v => v.UserId == id)?.Count ?? 0,
                zalo != null,
                c?.Name,
                c?.Phone,
                zalo?.Name);
        });
    }

    public async Task<UserDeletionSummary> DeleteUserDataAsync(string userId)
    {
        // Đơn hàng: giữ lại, chỉ bỏ gắn với tài khoản (thông tin người nhận vẫn còn trên đơn)
        var customers = await _db.Customers.Include(c => c.Orders).Where(c => c.UserId == userId).ToListAsync();
        foreach (var c in customers) c.UserId = null;
        var ordersKept = customers.Sum(c => c.Orders.Count);

        // Xe: xóa (lịch bảo dưỡng và lịch sử nhắc bị xóa theo nhờ cascade)
        var vehicles = await _db.UserVehicles.Where(v => v.UserId == userId).ToListAsync();
        _db.UserVehicles.RemoveRange(vehicles);

        // Hội thoại chat trên web của tài khoản (tin nhắn bị xóa theo)
        var conversations = await _db.ChatConversations.Where(c => c.UserId == userId).ToListAsync();
        _db.ChatConversations.RemoveRange(conversations);

        // Liên kết Zalo (cuộc trò chuyện trên Zalo là của khách Zalo, vẫn giữ trong Hộp thư)
        var links = await _db.ZaloAccountLinks.Where(l => l.UserId == userId).ToListAsync();
        _db.ZaloAccountLinks.RemoveRange(links);

        await _db.SaveChangesAsync();
        return new UserDeletionSummary(ordersKept, vehicles.Count, conversations.Count, links.Count > 0);
    }
}

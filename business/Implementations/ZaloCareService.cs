using AutoPartsManagement.Data.Context;
using AutoPartsManagement.Data.Models;
using AutoPartsManagement.Services.Common;
using AutoPartsManagement.Services.Interfaces;
using AutoPartsManagement.Services.Models;
using Microsoft.EntityFrameworkCore;

namespace AutoPartsManagement.Services.Implementations;

public class ZaloCareService : IZaloCareService
{
    private readonly ApplicationDbContext _db;
    private readonly IMaintenanceService _maintenance;

    public ZaloCareService(ApplicationDbContext db, IMaintenanceService maintenance)
    {
        _db = db;
        _maintenance = maintenance;
    }

    public Task<ZaloAccountLink?> GetLinkByUserAsync(string userId) =>
        _db.ZaloAccountLinks.AsNoTracking().FirstOrDefaultAsync(l => l.UserId == userId);

    public Task<ZaloAccountLink?> GetLinkByChatAsync(string chatId) =>
        _db.ZaloAccountLinks.AsNoTracking().FirstOrDefaultAsync(l => l.ChatId == chatId);

    public async Task LinkAsync(string userId, string chatId, string? zaloName)
    {
        // Một tài khoản - một Zalo: bỏ liên kết cũ của tài khoản này và của Zalo này
        var old = await _db.ZaloAccountLinks.Where(l => l.UserId == userId || l.ChatId == chatId).ToListAsync();
        _db.ZaloAccountLinks.RemoveRange(old);
        await _db.SaveChangesAsync();

        _db.ZaloAccountLinks.Add(new ZaloAccountLink
        {
            UserId = userId,
            ChatId = chatId,
            ZaloName = zaloName?.Length > 200 ? zaloName[..200] : zaloName,
            LinkedAt = DateTime.Now
        });
        await _db.SaveChangesAsync();
    }

    public async Task UnlinkAsync(string userId)
    {
        var links = await _db.ZaloAccountLinks.Where(l => l.UserId == userId).ToListAsync();
        _db.ZaloAccountLinks.RemoveRange(links);
        await _db.SaveChangesAsync();
    }

    public Task<int> CountLinksAsync() => _db.ZaloAccountLinks.CountAsync();

    public async Task<ServiceResult> AdminLinkAsync(string userId, string chatId, string? zaloName)
    {
        if (string.IsNullOrWhiteSpace(chatId)) return ServiceResult.Failure("Cuộc trò chuyện này không phải từ Zalo.");

        var user = await _db.Users.AsNoTracking().FirstOrDefaultAsync(u => u.Id == userId);
        if (user == null) return ServiceResult.Failure("Không tìm thấy tài khoản.");
        if (await AdminIds().ContainsAsync(userId))
            return ServiceResult.Failure("Không liên kết Zalo của khách với tài khoản Admin.");

        await LinkAsync(userId, chatId, zaloName);
        return ServiceResult.Success($"Đã liên kết Zalo với tài khoản {user.UserName}.");
    }

    public async Task<ServiceResult> UnlinkChatAsync(string chatId)
    {
        var links = await _db.ZaloAccountLinks.Where(l => l.ChatId == chatId).ToListAsync();
        if (links.Count == 0) return ServiceResult.Failure("Zalo này chưa liên kết với tài khoản nào.");
        _db.ZaloAccountLinks.RemoveRange(links);
        await _db.SaveChangesAsync();
        return ServiceResult.Success("Đã hủy liên kết Zalo.");
    }

    public async Task<List<LinkableAccount>> SearchAccountsAsync(string? term, int take = 10)
    {
        var adminIds = AdminIds();
        var users = _db.Users.AsNoTracking().Where(u => !adminIds.Contains(u.Id));

        if (!string.IsNullOrWhiteSpace(term))
        {
            var t = term.Trim();
            var byCustomer = _db.Customers.Where(c => c.UserId != null && (c.Name.Contains(t) || c.Phone.Contains(t)))
                .Select(c => c.UserId!);
            users = users.Where(u => u.UserName!.Contains(t)
                                     || (u.Email != null && u.Email.Contains(t))
                                     || (u.PhoneNumber != null && u.PhoneNumber.Contains(t))
                                     || byCustomer.Contains(u.Id));
        }

        var found = await users.OrderBy(u => u.UserName).Take(take)
            .Select(u => new { u.Id, u.UserName })
            .ToListAsync();
        var ids = found.Select(u => u.Id).ToList();

        var customers = await _db.Customers.AsNoTracking().Where(c => c.UserId != null && ids.Contains(c.UserId))
            .Select(c => new { UserId = c.UserId!, c.Name, c.Phone }).ToListAsync();
        var vehicles = await _db.UserVehicles.AsNoTracking().Where(v => ids.Contains(v.UserId))
            .GroupBy(v => v.UserId).Select(g => new { UserId = g.Key, Count = g.Count() }).ToListAsync();
        var links = await _db.ZaloAccountLinks.AsNoTracking().Where(l => ids.Contains(l.UserId)).ToListAsync();

        return found.Select(u =>
        {
            var c = customers.FirstOrDefault(x => x.UserId == u.Id);
            var link = links.FirstOrDefault(l => l.UserId == u.Id);
            return new LinkableAccount(u.Id, u.UserName ?? u.Id, c?.Name, c?.Phone,
                vehicles.FirstOrDefault(v => v.UserId == u.Id)?.Count ?? 0,
                link == null ? null : link.ZaloName ?? link.ChatId);
        }).ToList();
    }

    /// <summary>Id các tài khoản có vai trò Admin.</summary>
    private IQueryable<string> AdminIds() =>
        from ur in _db.UserRoles
        join r in _db.Roles on ur.RoleId equals r.Id
        where r.Name == "Admin"
        select ur.UserId;

    public async Task<List<ReminderPlan>> PlanRemindersAsync(DateTime now, bool ignoreCooldown = false)
    {
        var plans = new List<ReminderPlan>();
        var links = await _db.ZaloAccountLinks.AsNoTracking().ToListAsync();

        foreach (var link in links)
        {
            foreach (var vehicle in await _maintenance.GetVehiclesAsync(link.UserId))
            {
                var summary = await _maintenance.GetSummaryAsync(vehicle);
                var history = await _db.MaintenanceReminders.AsNoTracking()
                    .Where(r => r.UserVehicleId == vehicle.Id && r.Sent)
                    .Select(r => new { r.ItemKey, r.SentAt })
                    .ToListAsync();

                // Xe vừa nhận tin trong tuần qua thì để tuần sau (không nhắn dồn dập)
                if (!ignoreCooldown && ZaloCare.VehicleRecentlyReminded(history.Select(h => h.SentAt), now)) continue;

                var due = summary.Items
                    .Select(s => new { Status = s, Due = ZaloCare.EstimateDueDate(vehicle, s) })
                    .Where(x => x.Due != null)
                    .Where(x => ignoreCooldown
                        ? (x.Due!.Value.Date - now.Date).TotalDays <= ZaloCare.DaysBefore
                        : ZaloCare.ShouldRemind(
                            history.Where(h => h.ItemKey == x.Status.Item.Key).Select(h => h.SentAt).ToList(),
                            x.Status.LastDate, x.Due, now))
                    .OrderBy(x => x.Due)
                    .Take(ZaloCare.MaxItemsPerMessage)
                    .Select(x => new ReminderItem(x.Status, x.Due!.Value))
                    .ToList();
                if (due.Count == 0) continue;

                plans.Add(new ReminderPlan(link, vehicle, due, due[0].Status.Suggestions.Take(3).ToList()));
            }
        }
        return plans;
    }

    public async Task RecordReminderAsync(int vehicleId, IEnumerable<string> itemKeys, string chatId, bool sent, string? error)
    {
        foreach (var key in itemKeys)
        {
            _db.MaintenanceReminders.Add(new MaintenanceReminder
            {
                UserVehicleId = vehicleId,
                ItemKey = key,
                ChatId = chatId,
                Sent = sent,
                Error = error?.Length > 500 ? error[..500] : error,
                SentAt = DateTime.Now
            });
        }
        await _db.SaveChangesAsync();
    }

    public Task<List<MaintenanceReminder>> RecentRemindersAsync(int take) =>
        _db.MaintenanceReminders.AsNoTracking()
            .Include(r => r.UserVehicle)
            .OrderByDescending(r => r.SentAt)
            .Take(take)
            .ToListAsync();
}

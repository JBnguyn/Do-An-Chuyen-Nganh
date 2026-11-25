using AutoPartsManagement.Data.Context;
using AutoPartsManagement.Data.Models;
using AutoPartsManagement.Services.Common;
using AutoPartsManagement.Services.Interfaces;
using Microsoft.EntityFrameworkCore;

namespace AutoPartsManagement.Services.Implementations;

public class BotSettingService : IBotSettingService
{
    private readonly ApplicationDbContext _db;

    public BotSettingService(ApplicationDbContext db)
    {
        _db = db;
    }

    public async Task<BotSetting> GetAsync()
    {
        var setting = await _db.BotSettings.OrderBy(s => s.Id).FirstOrDefaultAsync();
        if (setting != null) return setting;

        // Lần đầu: tạo dòng mặc định (giá trị mặc định nằm trong model BotSetting)
        setting = new BotSetting();
        _db.BotSettings.Add(setting);
        await _db.SaveChangesAsync();
        return setting;
    }

    public async Task SaveAsync(BotSetting input)
    {
        var setting = await GetAsync();

        // Chỉ chép các trường Admin được sửa; bỏ khoảng trắng thừa
        setting.AiEnabled = input.AiEnabled;
        setting.BotName = input.BotName.Trim();
        setting.BotPronoun = input.BotPronoun.Trim();
        setting.CustomerPronoun = input.CustomerPronoun.Trim();
        setting.Tone = (input.Tone ?? string.Empty).Trim();
        setting.EmojiLevel = input.EmojiLevel;
        // Giờ làm việc: lưu giờ mở / đóng + ngày, câu chữ "8:00 - 17:30, Thứ 2 - Thứ 7" tự ghép từ đó
        setting.OpenTime = input.OpenTime;
        setting.CloseTime = input.CloseTime;
        setting.WorkDays = BusinessHours.FormatDays(BusinessHours.ParseDays(input.WorkDays));
        setting.WorkingHours = BusinessHours.Describe(setting.OpenTime, setting.CloseTime, setting.WorkDays);
        setting.AfterHoursNotice = input.AfterHoursNotice;
        setting.AfterHoursMessage = string.IsNullOrWhiteSpace(input.AfterHoursMessage)
            ? BotSetting.DefaultAfterHoursMessage
            : input.AfterHoursMessage.Trim();
        setting.Policies = string.IsNullOrWhiteSpace(input.Policies) ? null : input.Policies.Trim();
        setting.UpdatedAt = DateTime.Now;

        await _db.SaveChangesAsync();
    }
}
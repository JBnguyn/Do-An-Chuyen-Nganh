using AutoPartsManagement.Data.Models;
using AutoPartsManagement.Services.Common;
using AutoPartsManagement.Services.Interfaces;
using AutoPartsManagement.Web.Identity;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace AutoPartsManagement.Web.Controllers;

/// <summary>
/// Cấu hình trợ lý chat: tên bot, xưng hô, giọng điệu, giờ làm việc, chính sách.
/// </summary>
[Authorize(Roles = AppRoles.Admin)] // chỉ Admin
public class BotSettingsController : Controller
{
    private readonly IBotSettingService _service;

    public BotSettingsController(IBotSettingService service)
    {
        _service = service;
    }

    // GET: /BotSettings
    public async Task<IActionResult> Index()
    {
        var setting = await _service.GetAsync();
        return View(setting);
    }

    // POST: /BotSettings
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Index(
        [Bind("AiEnabled,BotName,BotPronoun,CustomerPronoun,Tone,EmojiLevel,OpenTime,CloseTime,AfterHoursNotice,AfterHoursMessage,Policies")] BotSetting input,
        int[]? workDays)
    {
        // Ngày làm việc gửi lên dạng các ô tick (0 = Chủ nhật ... 6 = Thứ 7)
        input.WorkDays = BusinessHours.FormatDays((workDays ?? Array.Empty<int>())
            .Where(d => d is >= 0 and <= 6).Select(d => (DayOfWeek)d));
        if (string.IsNullOrEmpty(input.WorkDays))
            ModelState.AddModelError(nameof(BotSetting.WorkDays), "Chọn ít nhất một ngày làm việc.");
        if (input.OpenTime == input.CloseTime)
            ModelState.AddModelError(nameof(BotSetting.CloseTime), "Giờ kết thúc phải khác giờ bắt đầu.");

        // Câu chữ giờ làm việc tự ghép, không nhập tay
        ModelState.Remove(nameof(BotSetting.WorkingHours));
        input.WorkingHours = BusinessHours.Describe(input.OpenTime, input.CloseTime, input.WorkDays);

        if (!ModelState.IsValid)
        {
            return View(input);
        }

        await _service.SaveAsync(input);
        TempData["Success"] = "Đã lưu cấu hình bot. Tin nhắn tiếp theo của khách sẽ dùng cấu hình mới.";
        return RedirectToAction(nameof(Index));
    }
}
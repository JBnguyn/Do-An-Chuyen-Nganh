using System.Security.Claims;
using AutoPartsManagement.Data.Models;
using AutoPartsManagement.Services.Interfaces;
using AutoPartsManagement.Web.Models;
using AutoPartsManagement.Web.Services;
using Microsoft.AspNetCore.Mvc;

namespace AutoPartsManagement.Web.Controllers;

/// <summary>
/// "Xe của tôi & lịch bảo dưỡng": khách lưu xe, cập nhật số km,
/// xem hạng mục sắp đến hạn và phụ tùng gợi ý.
/// </summary>
public class MaintenanceController : Controller
{
    private readonly IMaintenanceService _service;
    private readonly IZaloCareService _care;
    private readonly ZaloLinkCodes _linkCodes;
    private readonly ZaloConnectionStore _zaloStore;

    public MaintenanceController(IMaintenanceService service, IZaloCareService care, ZaloLinkCodes linkCodes,
        ZaloConnectionStore zaloStore)
    {
        _service = service;
        _care = care;
        _linkCodes = linkCodes;
        _zaloStore = zaloStore;
    }

    private string UserId => User.FindFirstValue(ClaimTypes.NameIdentifier)!;

    // GET: /Maintenance?id=3
    public async Task<IActionResult> Index(int? id)
    {
        var vm = new MaintenanceIndexViewModel { Vehicles = await _service.GetVehiclesAsync(UserId) };

        var selected = vm.Vehicles.FirstOrDefault(v => v.Id == id) ?? vm.Vehicles.FirstOrDefault();
        if (selected != null)
            vm.Summary = await _service.GetSummaryAsync(selected);

        await FillZaloAsync(vm);
        return View(vm);
    }

    // POST: /Maintenance/ZaloLinkCode  -> tạo mã 6 số để khách nhắn cho bot Zalo
    [HttpPost]
    [ValidateAntiForgeryToken]
    public IActionResult ZaloLinkCode()
    {
        var (code, expires) = _linkCodes.Create(UserId);
        TempData["ZaloCode"] = code;
        TempData["ZaloCodeExpires"] = expires.ToString("O");
        return RedirectToAction(nameof(Index));
    }

    // POST: /Maintenance/ZaloUnlink
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> ZaloUnlink()
    {
        await _care.UnlinkAsync(UserId);
        TempData["Success"] = "Đã hủy liên kết Zalo. Bot sẽ không nhắc bảo dưỡng qua Zalo nữa.";
        return RedirectToAction(nameof(Index));
    }

    /// <summary>Thông tin phần "Nhắc bảo dưỡng qua Zalo".</summary>
    private async Task FillZaloAsync(MaintenanceIndexViewModel vm)
    {
        var conn = await _zaloStore.GetAsync();
        vm.ZaloBotConnected = conn != null;
        if (conn == null) return;
        vm.ZaloChatLink = conn.ChatLink;
        vm.ZaloLink = await _care.GetLinkByUserAsync(UserId);
        if (vm.ZaloLink == null && TempData["ZaloCode"] is string code)
        {
            vm.LinkCode = code;
            vm.LinkCodeExpires = DateTime.TryParse(TempData["ZaloCodeExpires"] as string, null,
                System.Globalization.DateTimeStyles.RoundtripKind, out var exp) ? exp : null;
        }
    }

    // POST: /Maintenance/Create
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Create([Bind(Prefix = "NewVehicle")] UserVehicle input)
    {
        // UserId lấy từ tài khoản đăng nhập, không lấy từ form
        ModelState.Remove("NewVehicle.UserId");
        ModelState.Remove(nameof(UserVehicle.UserId));

        if (!ModelState.IsValid)
        {
            var vm = new MaintenanceIndexViewModel
            {
                Vehicles = await _service.GetVehiclesAsync(UserId),
                NewVehicle = input
            };
            var first = vm.Vehicles.FirstOrDefault();
            if (first != null) vm.Summary = await _service.GetSummaryAsync(first);
            await FillZaloAsync(vm);
            ViewData["ShowForm"] = true;
            return View(nameof(Index), vm);
        }

        var result = await _service.AddVehicleAsync(UserId, input);
        TempData[result.Succeeded ? "Success" : "Error"] = result.Message;
        return RedirectToAction(nameof(Index), new { id = result.Succeeded ? input.Id : (int?)null });
    }

    // POST: /Maintenance/UpdateKm/3
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> UpdateKm(int id, int km)
    {
        var result = await _service.UpdateKmAsync(id, UserId, km);
        TempData[result.Succeeded ? "Success" : "Error"] = result.Message;
        return RedirectToAction(nameof(Index), new { id });
    }

    // POST: /Maintenance/MarkDone/3
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> MarkDone(int id, string itemKey, int? km, DateTime? date)
    {
        var result = await _service.MarkDoneAsync(id, UserId, itemKey, km, date);
        TempData[result.Succeeded ? "Success" : "Error"] = result.Message;
        return RedirectToAction(nameof(Index), new { id });
    }

    // POST: /Maintenance/Delete/3
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Delete(int id)
    {
        var result = await _service.DeleteVehicleAsync(id, UserId);
        TempData[result.Succeeded ? "Success" : "Error"] = result.Message;
        return RedirectToAction(nameof(Index));
    }
}

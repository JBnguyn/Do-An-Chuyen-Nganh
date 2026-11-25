using System.Collections.Concurrent;
using System.Security.Cryptography;
using AutoPartsManagement.Data.Models;
using AutoPartsManagement.Services.Common;
using AutoPartsManagement.Services.Interfaces;
using AutoPartsManagement.Services.Models;

namespace AutoPartsManagement.Web.Services;

/// <summary>
/// Mã liên kết 6 số (dùng một lần, hết hạn sau 15 phút) để khách nối tài khoản web với Zalo:
/// khách lấy mã ở trang Xe của tôi rồi nhắn mã đó cho bot. Giữ trong bộ nhớ, khởi động lại web thì lấy mã mới.
/// </summary>
public class ZaloLinkCodes
{
    public static readonly TimeSpan Lifetime = TimeSpan.FromMinutes(15);

    private readonly ConcurrentDictionary<string, (string UserId, DateTime ExpiresAt)> _codes = new();

    /// <summary>Tạo mã mới cho tài khoản (mã cũ của tài khoản đó bị hủy).</summary>
    public (string Code, DateTime ExpiresAt) Create(string userId)
    {
        foreach (var (code, value) in _codes)
            if (value.UserId == userId || value.ExpiresAt < DateTime.Now) _codes.TryRemove(code, out _);

        while (true)
        {
            var code = RandomNumberGenerator.GetInt32(100_000, 1_000_000).ToString();
            var expires = DateTime.Now + Lifetime;
            if (_codes.TryAdd(code, (userId, expires))) return (code, expires);
        }
    }

    /// <summary>Dùng mã: đúng và còn hạn thì trả tài khoản web (mã bị xóa); không thì null.</summary>
    public string? Redeem(string code)
    {
        if (!_codes.TryRemove(code, out var value)) return null;
        return value.ExpiresAt >= DateTime.Now ? value.UserId : null;
    }
}

/// <summary>Kết quả một lần chạy nhắc bảo dưỡng.</summary>
public record ReminderRunResult(int Vehicles, int Sent, int Failed);

/// <summary>
/// Gửi tin nhắc bảo dưỡng qua Zalo: mỗi xe tới hạn một tin (hạng mục + ảnh phụ tùng hợp xe).
/// Tin được lưu vào cuộc trò chuyện Zalo của khách (hiện ở Hộp thư) và nhớ trong state, để khách trả lời
/// "lấy cái thứ 1" (đặt hàng), "thay rồi" (ghi nhận đã bảo dưỡng) hay số km mới thì bot hiểu.
/// </summary>
public class ZaloReminderSender
{
    private readonly IZaloCareService _care;
    private readonly IConversationService _conversations;
    private readonly IBotSettingService _settings;
    private readonly ZaloBot _bot;
    private readonly ZaloClient _zalo;
    private readonly ILogger<ZaloReminderSender> _logger;

    public ZaloReminderSender(IZaloCareService care, IConversationService conversations, IBotSettingService settings,
        ZaloBot bot, ZaloClient zalo, ILogger<ZaloReminderSender> logger)
    {
        _care = care;
        _conversations = conversations;
        _settings = settings;
        _bot = bot;
        _zalo = zalo;
        _logger = logger;
    }

    public async Task<ReminderRunResult> RunAsync(bool ignoreCooldown = false, CancellationToken ct = default)
    {
        if (await _zalo.GetConnectionAsync(ct) == null) return new(0, 0, 0);

        var setting = await _settings.GetAsync();
        var plans = await _care.PlanRemindersAsync(DateTime.Now, ignoreCooldown);
        int sent = 0, failed = 0;

        foreach (var plan in plans)
        {
            ct.ThrowIfCancellationRequested();
            var chatId = plan.Link.ChatId;
            var products = plan.Suggestions
                .Select(p => new ChatProduct(p.Id, p.Name, p.PartNumber, p.Price, p.Stock, p.ImageUrl))
                .ToList();
            var text = ChatText.Personalize(MaintenanceReminderText.Build(plan.Vehicle, plan.Items, products.Count > 0, DateTime.Now), setting);

            // Lưu vào cuộc trò chuyện Zalo của khách + nhớ để hiểu câu trả lời
            var name = "Zalo · " + (plan.Link.ZaloName ?? chatId);
            var conv = await _conversations.GetOrCreateAsync(ZaloIds.ToUserId(chatId), name, ChatChannel.Zalo);
            var message = await _conversations.AddMessageAsync(conv.Id, ChatSender.Bot, text, products);
            var state = await _conversations.LoadStateAsync(conv.Id);
            if (products.Count > 0) state.Focus = products.Select(p => p.Id).ToList();
            state.ReminderVehicleId = plan.Vehicle.Id;
            state.ReminderItems = plan.Items.Select(i => i.Status.Item.Key).ToList();
            state.ReminderAt = DateTime.Now;
            await _conversations.SaveStateAsync(conv.Id, state);

            var result = await _bot.SendMessageAsync(chatId, message, ct);
            await _care.RecordReminderAsync(plan.Vehicle.Id, state.ReminderItems, chatId, result.Ok, result.Error);
            if (result.Ok) sent++;
            else
            {
                failed++;
                _logger.LogWarning("Nhắc bảo dưỡng xe {Vehicle} qua Zalo thất bại: {Error}", plan.Vehicle.Id, result.Error);
            }
        }
        return new(plans.Count, sent, failed);
    }
}

/// <summary>
/// Chạy nền: mỗi ngày một lần, từ 9:00 (giờ Việt Nam), tìm xe còn khoảng 1 tuần nữa tới hạn bảo dưỡng và nhắn khách qua Zalo.
/// Job quét hằng ngày nhưng mỗi lần tới hạn chỉ nhắn một lần (xem ZaloCare), nên khách không bị nhắn mỗi ngày.
/// </summary>
public class ZaloReminderJob : BackgroundService
{
    private static readonly TimeSpan CheckEvery = TimeSpan.FromMinutes(10);

    private readonly IServiceScopeFactory _scopes;
    private readonly ILogger<ZaloReminderJob> _logger;
    private DateOnly? _lastRunDay;

    public ZaloReminderJob(IServiceScopeFactory scopes, ILogger<ZaloReminderJob> logger)
    {
        _scopes = scopes;
        _logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(CheckEvery);
        do
        {
            var now = BusinessHours.NowInVietnam();
            var today = DateOnly.FromDateTime(now);
            if (_lastRunDay != today && ZaloCare.InSendWindow(now))
            {
                _lastRunDay = today;
                try
                {
                    using var scope = _scopes.CreateScope();
                    var result = await scope.ServiceProvider.GetRequiredService<ZaloReminderSender>().RunAsync(false, stoppingToken);
                    if (result.Vehicles > 0)
                        _logger.LogInformation("Nhắc bảo dưỡng qua Zalo: {Vehicles} xe, gửi được {Sent}, lỗi {Failed}.",
                            result.Vehicles, result.Sent, result.Failed);
                }
                catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
                {
                    break;
                }
                catch (Exception ex)
                {
                    _logger.LogError(ex, "Lỗi khi chạy nhắc bảo dưỡng qua Zalo.");
                }
            }
        } while (await timer.WaitForNextTickAsync(stoppingToken));
    }
}

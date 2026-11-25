using System.Security.Cryptography;
using AutoPartsManagement.Data.Context;
using AutoPartsManagement.Data.Models;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Options;

namespace AutoPartsManagement.Web.Services;

/// <summary>Thông tin để gọi bot Zalo đang dùng (đã giải mã).</summary>
/// <param name="FromDatabase">true = Admin cài ở trang Kết nối Zalo; false = lấy từ appsettings / User Secrets.</param>
public record ZaloConnection(string BotToken, string WebhookSecret, string? PublicBaseUrl, string? BotName, string? BotId,
    DateTime? WebhookRegisteredAt, bool FromDatabase, string? ChatLink = null)
{
    /// <summary>Địa chỉ webhook = PublicBaseUrl + /zalo/webhook.</summary>
    public string? WebhookUrl => ZaloConnectionStore.WebhookUrlFor(PublicBaseUrl);
}

/// <summary>
/// Lưu / đọc kết nối bot Zalo. Token và secret được mã hóa bằng ASP.NET Data Protection trước khi ghi DB.
/// Chưa cài trên trang Admin thì dùng mục "Zalo" trong appsettings / User Secrets (cách cũ, vẫn chạy được).
/// Kết quả được nhớ tạm (mỗi tin Zalo đều cần đọc) và xóa ngay khi Admin lưu / ngắt kết nối.
/// </summary>
public class ZaloConnectionStore
{
    public const string WebhookPath = "/zalo/webhook";

    private const string CacheKey = "zalo:connection";
    private static readonly TimeSpan CacheFor = TimeSpan.FromMinutes(5);

    private readonly ApplicationDbContext _db;
    private readonly IDataProtector _protector;
    private readonly IMemoryCache _cache;
    private readonly ZaloOptions _options;
    private readonly ILogger<ZaloConnectionStore> _logger;

    public ZaloConnectionStore(ApplicationDbContext db, IDataProtectionProvider protection, IMemoryCache cache,
        IOptions<ZaloOptions> options, ILogger<ZaloConnectionStore> logger)
    {
        _db = db;
        _protector = protection.CreateProtector("AutoPartsManagement.ZaloBot.v1");
        _cache = cache;
        _options = options.Value;
        _logger = logger;
    }

    public static string? WebhookUrlFor(string? publicBaseUrl) =>
        string.IsNullOrWhiteSpace(publicBaseUrl) ? null : publicBaseUrl.Trim().TrimEnd('/') + WebhookPath;

    /// <summary>Kết nối đang dùng; chưa có bot nào thì null.</summary>
    public async Task<ZaloConnection?> GetAsync(CancellationToken ct = default)
    {
        if (_cache.TryGetValue(CacheKey, out ZaloConnection? cached)) return cached;

        ZaloConnection? conn = null;
        var row = await _db.ZaloBotConnections.AsNoTracking().OrderBy(z => z.Id).FirstOrDefaultAsync(ct);
        if (row != null)
        {
            try
            {
                conn = new ZaloConnection(_protector.Unprotect(row.BotTokenProtected), _protector.Unprotect(row.WebhookSecretProtected),
                    row.PublicBaseUrl, row.BotName, row.BotId, row.WebhookRegisteredAt, true, row.ChatLink);
            }
            catch (CryptographicException ex)
            {
                // Khóa mã hóa của máy đã đổi (vd chép DB sang máy khác) -> phải kết nối lại
                _logger.LogWarning(ex, "Không giải mã được Bot Token Zalo đã lưu. Vào trang Kết nối Zalo để kết nối lại.");
            }
        }
        else if (!string.IsNullOrWhiteSpace(_options.BotToken))
        {
            conn = new ZaloConnection(_options.BotToken.Trim(), _options.WebhookSecret, _options.PublicBaseUrl, null, null, null, false,
                string.IsNullOrWhiteSpace(_options.ChatLink) ? null : _options.ChatLink.Trim());
        }

        _cache.Set(CacheKey, conn, CacheFor);
        return conn;
    }

    /// <summary>Lưu bot mới (thay bot cũ nếu có). Trả về secret webhook mới sinh.</summary>
    public async Task<string> SaveAsync(string botToken, string publicBaseUrl, string? botId, string? botName)
    {
        var secret = NewSecret();
        var row = await _db.ZaloBotConnections.OrderBy(z => z.Id).FirstOrDefaultAsync();
        if (row == null)
        {
            row = new ZaloBotConnection();
            _db.ZaloBotConnections.Add(row);
        }
        row.BotTokenProtected = _protector.Protect(botToken.Trim());
        row.WebhookSecretProtected = _protector.Protect(secret);
        row.PublicBaseUrl = publicBaseUrl.Trim().TrimEnd('/');
        row.BotId = botId;
        row.BotName = botName;
        row.WebhookRegisteredAt = null;
        row.ConnectedAt = DateTime.Now;
        await _db.SaveChangesAsync();
        _cache.Remove(CacheKey);
        return secret;
    }

    /// <summary>Đổi địa chỉ công khai (vd ngrok đổi link) và sinh secret mới cho lần đăng ký webhook tới.</summary>
    public async Task<string?> UpdateUrlAsync(string publicBaseUrl, string? botName)
    {
        var row = await _db.ZaloBotConnections.OrderBy(z => z.Id).FirstOrDefaultAsync();
        if (row == null) return null;
        var secret = NewSecret();
        row.WebhookSecretProtected = _protector.Protect(secret);
        row.PublicBaseUrl = publicBaseUrl.Trim().TrimEnd('/');
        if (botName != null) row.BotName = botName;
        row.WebhookRegisteredAt = null;
        await _db.SaveChangesAsync();
        _cache.Remove(CacheKey);
        return secret;
    }

    /// <summary>Lưu link chat Zalo của bot (null = ẩn nút "Chat qua Zalo"). false nếu chưa kết nối bot trên trang Admin.</summary>
    public async Task<bool> SaveChatLinkAsync(string? chatLink)
    {
        var row = await _db.ZaloBotConnections.OrderBy(z => z.Id).FirstOrDefaultAsync();
        if (row == null) return false;
        row.ChatLink = string.IsNullOrWhiteSpace(chatLink) ? null : chatLink.Trim();
        await _db.SaveChangesAsync();
        _cache.Remove(CacheKey);
        return true;
    }

    public async Task MarkWebhookRegisteredAsync()
    {
        var row = await _db.ZaloBotConnections.OrderBy(z => z.Id).FirstOrDefaultAsync();
        if (row == null) return;
        row.WebhookRegisteredAt = DateTime.Now;
        await _db.SaveChangesAsync();
        _cache.Remove(CacheKey);
    }

    public async Task DeleteAsync()
    {
        var rows = await _db.ZaloBotConnections.ToListAsync();
        _db.ZaloBotConnections.RemoveRange(rows);
        await _db.SaveChangesAsync();
        _cache.Remove(CacheKey);
    }

    /// <summary>Secret ngẫu nhiên 43 ký tự (Zalo yêu cầu 8 - 256), chỉ gồm chữ, số, - và _.</summary>
    private static string NewSecret() =>
        Convert.ToBase64String(RandomNumberGenerator.GetBytes(32)).TrimEnd('=').Replace('+', '-').Replace('/', '_');
}

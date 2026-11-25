using System.Collections.Concurrent;
using System.Threading.Channels;
using AutoPartsManagement.Data.Models;
using AutoPartsManagement.Services.Common;
using AutoPartsManagement.Services.Interfaces;
using AutoPartsManagement.Services.Models;

namespace AutoPartsManagement.Web.Services;

/// <summary>
/// Hàng đợi tin Zalo. Webhook chỉ bỏ tin vào đây rồi trả 200 ngay (Zalo không chờ lâu).
/// Tin của cùng một khách nhắn liên tiếp được gom lại (<see cref="ZaloBatch"/>) rồi mới đưa cho bot,
/// để khách nhắn "má phanh" / "vios" / "bn tiền" thì bot trả lời một lần.
/// </summary>
public class ZaloInbox
{
    private static readonly TimeSpan DedupWindow = TimeSpan.FromMinutes(10);

    private readonly Channel<ZaloIncoming> _queue = Channel.CreateBounded<ZaloIncoming>(
        new BoundedChannelOptions(500) { FullMode = BoundedChannelFullMode.DropOldest });

    /// <summary>message_id đã nhận gần đây - Zalo gửi lại cùng một tin thì bỏ qua.</summary>
    private readonly ConcurrentDictionary<string, DateTime> _seen = new();

    /// <summary>Các tin đang chờ gom, theo chat_id.</summary>
    private readonly Dictionary<string, Pending> _pending = new();

    private readonly ILogger<ZaloInbox> _logger;

    public ZaloInbox(ILogger<ZaloInbox> logger)
    {
        _logger = logger;
    }

    public ChannelReader<ZaloIncoming> Reader => _queue.Reader;

    private sealed class Pending
    {
        public List<ZaloIncoming> Items { get; } = new();
        public DateTime First { get; init; }
        public DateTime Last { get; set; }
    }

    /// <summary>Nhận một tin từ webhook; false nếu tin này đã nhận rồi.</summary>
    public bool Add(ZaloIncoming incoming)
    {
        if (incoming.MessageId != null)
        {
            var now = DateTime.UtcNow;
            if (!_seen.TryAdd(incoming.MessageId, now)) return false;
            if (_seen.Count > 1000)
                foreach (var (key, at) in _seen)
                    if (now - at > DedupWindow) _seen.TryRemove(key, out _);
        }

        bool startTimer;
        lock (_pending)
        {
            var now = DateTime.UtcNow;
            startTimer = !_pending.TryGetValue(incoming.ChatId, out var p);
            if (startTimer)
            {
                p = new Pending { First = now };
                _pending[incoming.ChatId] = p;
            }
            p!.Items.Add(incoming);
            p.Last = now;
        }
        if (startTimer) _ = FlushWhenQuietAsync(incoming.ChatId);
        return true;
    }

    /// <summary>Chờ khách ngừng nhắn (hoặc chờ đủ lâu) rồi gộp các tin và đưa vào hàng đợi cho bot.</summary>
    private async Task FlushWhenQuietAsync(string chatId)
    {
        try
        {
            List<ZaloIncoming> items;
            while (true)
            {
                TimeSpan wait;
                lock (_pending)
                {
                    var p = _pending[chatId];
                    wait = ZaloBatch.DueAt(p.First, p.Last) - DateTime.UtcNow;
                    if (wait <= TimeSpan.Zero)
                    {
                        items = p.Items;
                        _pending.Remove(chatId);
                        break;
                    }
                }
                await Task.Delay(wait);
            }

            foreach (var turn in ZaloBatch.Merge(items))
                _queue.Writer.TryWrite(turn);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Lỗi khi gom tin Zalo của {Chat}", chatId);
            lock (_pending) _pending.Remove(chatId);
        }
    }
}

/// <summary>
/// Chạy nền: lấy từng lượt trong <see cref="ZaloInbox"/> và cho bot xử lý trong scope riêng (DbContext riêng).
/// Nhiều khách được xử lý song song (tối đa <see cref="MaxParallel"/>), còn tin của cùng một khách thì lần lượt, đúng thứ tự.
/// </summary>
public class ZaloWorker : BackgroundService
{
    private const int MaxParallel = 4;

    private readonly ZaloInbox _inbox;
    private readonly IServiceScopeFactory _scopes;
    private readonly ILogger<ZaloWorker> _logger;
    private readonly SemaphoreSlim _slots = new(MaxParallel, MaxParallel);

    /// <summary>Việc đang chạy / đang chờ của từng khách; việc mới nối vào sau việc cũ.</summary>
    private readonly Dictionary<string, Task> _chains = new();

    public ZaloWorker(ZaloInbox inbox, IServiceScopeFactory scopes, ILogger<ZaloWorker> logger)
    {
        _inbox = inbox;
        _scopes = scopes;
        _logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        await foreach (var turn in _inbox.Reader.ReadAllAsync(stoppingToken))
        {
            lock (_chains)
            {
                var previous = _chains.GetValueOrDefault(turn.ChatId) ?? Task.CompletedTask;
                var next = previous.ContinueWith(_ => RunAsync(turn, stoppingToken), CancellationToken.None,
                    TaskContinuationOptions.None, TaskScheduler.Default).Unwrap();
                _chains[turn.ChatId] = next;
                _ = next.ContinueWith(_ =>
                {
                    lock (_chains)
                        if (_chains.TryGetValue(turn.ChatId, out var current) && current == next) _chains.Remove(turn.ChatId);
                }, TaskScheduler.Default);
            }
        }
    }

    private async Task RunAsync(ZaloIncoming turn, CancellationToken stoppingToken)
    {
        await _slots.WaitAsync(stoppingToken);
        try
        {
            using var scope = _scopes.CreateScope();
            await scope.ServiceProvider.GetRequiredService<ZaloBot>().HandleAsync(turn, stoppingToken);
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Lỗi khi bot xử lý tin Zalo {Event} của {Chat}", turn.EventName, turn.ChatId);
        }
        finally
        {
            _slots.Release();
        }
    }
}

/// <summary>
/// Bot trên Zalo: dùng lại đúng bộ xử lý của khung chat web (<see cref="IChatAssistant"/>) nên
/// cấu hình bot, FAQ, chốt đơn, tra đơn, chuyển nhân viên... đều giống hệt. Chỉ khác chỗ nhận / gửi tin.
/// </summary>
public class ZaloBot
{
    /// <summary>Zalo tắt "đang soạn tin" sau vài giây, nên gửi lại theo nhịp này tới khi trả lời xong.</summary>
    private static readonly TimeSpan TypingEvery = TimeSpan.FromSeconds(4);

    /// <summary>Zalo nhận ảnh tải lên tối đa 10MB.</summary>
    private const long MaxUploadBytes = 10 * 1024 * 1024;

    private readonly IChatAssistant _assistant;
    private readonly IConversationService _conversations;
    private readonly IBotSettingService _settings;
    private readonly ZaloClient _zalo;
    private readonly IHttpClientFactory _httpFactory;
    private readonly IWebHostEnvironment _env;
    private readonly IZaloCareService _care;
    private readonly IMaintenanceService _maintenance;
    private readonly ZaloLinkCodes _linkCodes;
    private readonly ILogger<ZaloBot> _logger;

    public ZaloBot(IChatAssistant assistant, IConversationService conversations, IBotSettingService settings,
        ZaloClient zalo, IHttpClientFactory httpFactory, IWebHostEnvironment env, IZaloCareService care,
        IMaintenanceService maintenance, ZaloLinkCodes linkCodes, ILogger<ZaloBot> logger)
    {
        _env = env;
        _care = care;
        _maintenance = maintenance;
        _linkCodes = linkCodes;
        _assistant = assistant;
        _conversations = conversations;
        _settings = settings;
        _zalo = zalo;
        _httpFactory = httpFactory;
        _logger = logger;
    }

    public async Task HandleAsync(ZaloIncoming incoming, CancellationToken ct = default)
    {
        var conn = await _zalo.GetConnectionAsync(ct);
        if (conn == null)
        {
            _logger.LogWarning("Nhận tin Zalo nhưng chưa kết nối bot - bỏ qua.");
            return;
        }

        var userId = ZaloIds.ToUserId(incoming.ChatId);
        var name = "Zalo · " + (string.IsNullOrWhiteSpace(incoming.DisplayName) ? incoming.ChatId : incoming.DisplayName.Trim());

        // Tạo trước cuộc trò chuyện để ghi nhận kênh Zalo; khách đổi tên Zalo thì cập nhật
        var conv = await _conversations.GetOrCreateAsync(userId, name, ChatChannel.Zalo);
        if (incoming.DisplayName != null && conv.CustomerName != name)
            await _conversations.RenameCustomerAsync(conv.Id, name);

        // Chăm sóc xe: mã liên kết tài khoản web, trả lời tin nhắc bảo dưỡng ("thay rồi", số km)
        if (incoming.Text != null && incoming.ImageUrl == null && conv.Mode == ChatMode.Bot
            && await CareReplyAsync(incoming, conv.Id, ct) is { } careReply)
        {
            await _conversations.AddMessageAsync(conv.Id, ChatSender.Customer, incoming.Text);
            var saved = await _conversations.AddMessageAsync(conv.Id, ChatSender.Bot,
                ChatText.Personalize(careReply, await _settings.GetAsync()));
            await SendMessageAsync(incoming.ChatId, saved, ct);
            return;
        }

        // "Đang soạn tin..." chạy song song tới khi bot nghĩ xong (nhân viên đang chat thì không hiện)
        using var typingStop = CancellationTokenSource.CreateLinkedTokenSource(ct);
        var typing = conv.Mode == ChatMode.Bot ? KeepTypingAsync(conn.BotToken, incoming.ChatId, typingStop.Token) : Task.CompletedTask;

        ChatTurnResult? result;
        try
        {
            result = await AnswerAsync(incoming, userId, name, conv.Mode, ct);
        }
        finally
        {
            typingStop.Cancel();
            await typing;
        }
        if (result == null) return;

        foreach (var m in result.Messages.Where(m => ZaloText.ShouldSend(m.Sender)))
            await SendMessageAsync(incoming.ChatId, m, ct);
    }

    /// <summary>Tin nhắc bảo dưỡng còn hiệu lực trong khoảng này (khách trả lời "thay rồi" sau đó thì không tính).</summary>
    private static readonly TimeSpan ReminderReplyWindow = TimeSpan.FromDays(7);

    /// <summary>
    /// Tin liên quan chăm sóc xe, trả câu trả lời của bot; không liên quan thì null (đi tiếp luồng chat thường):
    /// <list type="bullet">
    /// <item>Mã liên kết 6 số -> nối Zalo với tài khoản web (để bot biết xe của khách).</item>
    /// <item>"thay rồi" sau tin nhắc -> ghi nhận đã bảo dưỡng các hạng mục vừa nhắc.</item>
    /// <item>"xe chạy 52.000 km" -> cập nhật số km (xe vừa nhắc, hoặc xe duy nhất của khách).</item>
    /// </list>
    /// </summary>
    private async Task<string?> CareReplyAsync(ZaloIncoming incoming, int conversationId, CancellationToken ct)
    {
        var text = incoming.Text!;

        if (ZaloCare.ReadLinkCode(text) is { } code)
        {
            var webUserId = _linkCodes.Redeem(code);
            if (webUserId == null)
                return "Mã liên kết không đúng hoặc đã hết hạn (mỗi mã dùng được 15 phút). " +
                       "Bạn vào trang \"Xe của tôi\" trên web lấy mã mới rồi nhắn lại cho mình nha.";

            await _care.LinkAsync(webUserId, incoming.ChatId, incoming.DisplayName);
            var vehicles = await _maintenance.GetVehiclesAsync(webUserId);
            return vehicles.Count == 0
                ? "Đã liên kết Zalo với tài khoản của bạn! Bạn thêm xe ở trang \"Xe của tôi\" để mình nhắc lịch bảo dưỡng qua Zalo nha."
                : $"Đã liên kết Zalo với tài khoản của bạn! Từ giờ xe {string.Join(", ", vehicles.Select(v => v.DisplayName))} " +
                  "tới hạn bảo dưỡng là mình nhắn nhắc ở đây. Xe có triệu chứng lạ (kêu, rung, khó nổ...) thì cứ tả cho mình nghe nha.";
        }

        var link = await _care.GetLinkByChatAsync(incoming.ChatId);
        if (link == null) return null;

        var state = await _conversations.LoadStateAsync(conversationId);
        var reminderActive = state.ReminderVehicleId != null && state.ReminderAt > DateTime.Now - ReminderReplyWindow;
        var q = ChatText.Normalize(text);

        // Khách báo đã bảo dưỡng các hạng mục vừa nhắc
        if (reminderActive && state.ReminderItems.Count > 0 && MaintenanceReminderText.IsDoneReply(q))
        {
            var vehicle = await _maintenance.GetVehicleAsync(state.ReminderVehicleId!.Value, link.UserId);
            if (vehicle == null) return null;
            var done = new List<string>();
            foreach (var key in state.ReminderItems)
            {
                var r = await _maintenance.MarkDoneAsync(vehicle.Id, link.UserId, key, vehicle.CurrentKm, DateTime.Today);
                if (r.Succeeded && MaintenanceSchedule.Find(key) is { } item) done.Add(item.Name.ToLowerInvariant());
            }
            state.ReminderItems.Clear();
            await _conversations.SaveStateAsync(conversationId, state);
            return $"Mình đã ghi nhận xe {vehicle.DisplayName} đã {string.Join(" và ", done)} ở khoảng " +
                   $"{MaintenanceReminderText.Km(vehicle.CurrentKm)}, lần tới mình sẽ nhắc tiếp nha. " +
                   "Số km thực tế khác thì bạn nhắn mình số km (vd \"52.000 km\") để mình tính lại.";
        }

        // Khách nhắn số km mới
        if (MaintenanceReminderText.ParseKm(text) is int km)
        {
            var vehicles = await _maintenance.GetVehiclesAsync(link.UserId);
            var vehicle = reminderActive ? vehicles.FirstOrDefault(v => v.Id == state.ReminderVehicleId) : null;
            vehicle ??= vehicles.Count == 1 ? vehicles[0] : null;
            if (vehicle == null) return null;

            var r = await _maintenance.UpdateKmAsync(vehicle.Id, link.UserId, km);
            if (!r.Succeeded) return r.Message;

            var updated = await _maintenance.GetVehicleAsync(vehicle.Id, link.UserId);
            var due = (await _maintenance.GetSummaryAsync(updated!)).Items.Where(s => s.NeedsAttention).ToList();
            return $"Đã cập nhật xe {updated!.DisplayName}: {MaintenanceReminderText.Km(km)}. " + (due.Count == 0
                ? "Hiện chưa có hạng mục nào tới hạn, mình sẽ nhắc khi gần tới nha."
                : "Các hạng mục cần chú ý: " + string.Join("; ", due.Take(3).Select(s => $"{s.Item.Name} ({MaintenanceReminderText.Due(s)})")) + ".");
        }

        return null;
    }

    /// <summary>Cho bộ xử lý chat trả lời. null = đã tự nhắn khách (ảnh lỗi, sticker...).</summary>
    private async Task<ChatTurnResult?> AnswerAsync(ZaloIncoming incoming, string userId, string name, ChatMode mode, CancellationToken ct)
    {
        if (incoming.ImageUrl != null)
        {
            var bytes = await _zalo.DownloadImageAsync(incoming.ImageUrl, ct);
            var mediaType = bytes == null ? null : ImageType(bytes);
            if (bytes == null || mediaType == null)
            {
                await SayAsync(incoming.ChatId, "Mình chưa mở được ảnh này, bạn gửi lại ảnh JPG/PNG (dưới 5MB) giúp mình nha.", ct);
                return null;
            }
            return await _assistant.SendImageAsync(userId, name, bytes, mediaType, incoming.Text, null, ct);
        }

        if (incoming.Text != null) return await _assistant.SendAsync(userId, name, incoming.Text, ct);

        // Sticker, ghi âm, file, link...
        if (mode == ChatMode.Bot)
            await SayAsync(incoming.ChatId, "Hiện mình chỉ đọc được tin nhắn chữ và ảnh thôi, bạn nhắn giúp mình bằng chữ nha.", ct);
        return null;
    }

    /// <summary>
    /// Gửi một tin đã lưu (của bot hoặc nhân viên) sang Zalo: phần chữ trước, rồi ảnh từng sản phẩm.
    /// Ảnh gửi lỗi thì gửi phần mô tả bằng chữ thay thế.
    /// </summary>
    public async Task<ZaloResult> SendMessageAsync(string chatId, ChatMessageView message, CancellationToken ct = default)
    {
        var plan = ZaloText.Plan(message.Content, message.Products);
        var result = ZaloResult.Success;
        if (plan.Text.Length > 0) result = await _zalo.SendTextAsync(chatId, plan.Text, ct);

        foreach (var photo in plan.Photos)
        {
            var sent = await SendPhotoAsync(chatId, photo, ct);
            if (!sent.Ok) sent = await _zalo.SendTextAsync(chatId, photo.Caption, ct);
            if (!sent.Ok && result.Ok) result = sent;
        }
        return result;
    }

    /// <summary>Ảnh upload của web thì đọc file và tải lên Zalo; ảnh ở web khác thì đưa link cho Zalo tự tải.</summary>
    private async Task<ZaloResult> SendPhotoAsync(string chatId, ZaloPhoto photo, CancellationToken ct)
    {
        if (photo.LocalPath != null)
        {
            var uploads = Path.GetFullPath(Path.Combine(_env.WebRootPath, "uploads"));
            var file = Path.GetFullPath(Path.Combine(_env.WebRootPath, photo.LocalPath.TrimStart('/')));
            if (!file.StartsWith(uploads + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase) || !File.Exists(file))
                return ZaloResult.Fail("Không tìm thấy file ảnh " + photo.LocalPath);
            if (new FileInfo(file).Length > MaxUploadBytes) return ZaloResult.Fail("Ảnh lớn hơn 10MB.");

            var bytes = await File.ReadAllBytesAsync(file, ct);
            var mediaType = ImageType(bytes);
            if (mediaType is not ("image/jpeg" or "image/png" or "image/webp")) return ZaloResult.Fail("Zalo chỉ nhận ảnh JPG / PNG / WEBP.");
            return await _zalo.SendPhotoFileAsync(chatId, bytes, Path.GetFileName(file), mediaType, photo.Caption, ct);
        }
        return photo.Url != null
            ? await _zalo.SendPhotoAsync(chatId, photo.Url, photo.Caption, ct)
            : ZaloResult.Fail("Ảnh không có đường dẫn.");
    }

    /// <summary>
    /// Gửi "đang soạn tin" ngay, rồi lặp lại mỗi <see cref="TypingEvery"/>. Dùng HttpClient riêng (không qua ZaloClient)
    /// vì chạy song song với phần trả lời, mà ZaloClient dùng chung DbContext của lượt này.
    /// </summary>
    private async Task KeepTypingAsync(string token, string chatId, CancellationToken stop)
    {
        var http = _httpFactory.CreateClient(ZaloTyping.HttpClientName);
        try
        {
            while (!stop.IsCancellationRequested)
            {
                await ZaloTyping.SendAsync(http, token, chatId, stop);
                await Task.Delay(TypingEvery, stop);
            }
        }
        catch (OperationCanceledException)
        {
        }
        catch (Exception ex)
        {
            _logger.LogDebug(ex, "Gửi trạng thái đang soạn tin Zalo thất bại");
        }
    }

    private async Task SayAsync(string chatId, string text, CancellationToken ct)
    {
        var s = await _settings.GetAsync();
        await _zalo.SendTextAsync(chatId, ChatText.Personalize(text, s), ct);
    }

    private static string? ImageType(byte[] b)
    {
        if (b.Length > 3 && b[0] == 0xFF && b[1] == 0xD8 && b[2] == 0xFF) return "image/jpeg";
        if (b.Length > 8 && b[0] == 0x89 && b[1] == 0x50 && b[2] == 0x4E && b[3] == 0x47) return "image/png";
        if (b.Length > 12 && b[0] == 'R' && b[1] == 'I' && b[2] == 'F' && b[3] == 'F' && b[8] == 'W' && b[9] == 'E' && b[10] == 'B' && b[11] == 'P')
            return "image/webp";
        if (b.Length > 6 && b[0] == 'G' && b[1] == 'I' && b[2] == 'F') return "image/gif";
        return null;
    }
}

/// <summary>Gửi "đang soạn tin" (sendChatAction) bằng HttpClient riêng, không đụng database.</summary>
public static class ZaloTyping
{
    public const string HttpClientName = "zalo-typing";

    public static async Task SendAsync(HttpClient http, string token, string chatId, CancellationToken ct)
    {
        using var res = await http.PostAsJsonAsync(
            "https://bot-api.zaloplatforms.com/bot" + token.Trim() + "/sendChatAction",
            new { chat_id = chatId, action = "typing" }, ct);
    }
}

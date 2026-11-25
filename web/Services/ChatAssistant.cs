using System.Globalization;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using AutoPartsManagement.Data.Context;
using AutoPartsManagement.Data.Models;
using AutoPartsManagement.Services.Common;
using AutoPartsManagement.Services.Interfaces;
using AutoPartsManagement.Services.Models;
using Microsoft.EntityFrameworkCore;

namespace AutoPartsManagement.Web.Services;

/// <summary>Một tin nhắn gửi cho AI (role = "user" hoặc "assistant").</summary>
public record ChatMessage(string Role, string Content);

/// <summary>Câu trả lời của bot cho một lượt.</summary>
public record ChatReply(string Reply, List<ChatProduct> Products, bool UsedAi);

/// <summary>Kết quả một lượt chat: các tin mới (của khách + của bot) và ai đang trả lời.</summary>
public record ChatTurnResult(IReadOnlyList<ChatMessageView> Messages, ChatMode Mode);

public interface IChatAssistant
{
    /// <summary>Khách gửi một tin nhắn chữ.</summary>
    Task<ChatTurnResult> SendAsync(string userId, string? userName, string text, CancellationToken ct = default);

    /// <summary>Khách gửi ảnh phụ tùng: nhận diện (cần API key) rồi tìm sản phẩm tương ứng trong kho.</summary>
    Task<ChatTurnResult> SendImageAsync(string userId, string? userName, byte[] image, string mediaType, string? note,
        string? thumbnailDataUrl, CancellationToken ct = default);
}

/// <summary>
/// Trợ lý chat của cửa hàng. Mỗi tin nhắn của khách đi qua các bước:
///   1. Lưu tin vào database. Nếu nhân viên đang trả lời (chế độ nhân viên) thì bot im lặng.
///   2. Khách đòi gặp người / khiếu nại -> chuyển cho nhân viên, báo Admin.
///   3. Phần code lo (ChatOrderFlow): đặt hàng trong chat, tra cứu đơn, gửi ảnh. Không dùng AI.
///   4. Còn lại là tư vấn: có Anthropic:ApiKey thì hỏi Claude (kèm sản phẩm thật + FAQ),
///      câu trả lời có số tiền không khớp giá thật thì bị chặn; không có key thì trả lời theo mẫu.
/// </summary>
public class ChatAssistant : IChatAssistant
{
    private const int MaxContextProducts = 8;
    private const int MaxHistory = 10;
    private const int MaxMessageLength = 1000;

    /// <summary>Nhân viên không nhắn gì quá khoảng này thì bot tự tiếp tục.</summary>
    public static readonly TimeSpan StaffIdleTimeout = TimeSpan.FromMinutes(30);

    /// <summary>Ngoài giờ làm việc: nhân viên không nhắn quá khoảng này thì bot tự tiếp tục.</summary>
    public static readonly TimeSpan AfterHoursStaffIdleTimeout = TimeSpan.FromMinutes(5);

    private readonly ApplicationDbContext _db;
    private readonly HttpClient _http;
    private readonly IConfiguration _config;
    private readonly ILogger<ChatAssistant> _logger;
    private readonly IBotSettingService _settings;
    private readonly IConversationService _conversations;
    private readonly IChatOrderFlow _flow;
    private readonly IFaqService _faqs;

    public ChatAssistant(ApplicationDbContext db, HttpClient http, IConfiguration config, ILogger<ChatAssistant> logger,
        IBotSettingService settings, IConversationService conversations, IChatOrderFlow flow, IFaqService faqs)
    {
        _db = db;
        _http = http;
        _config = config;
        _logger = logger;
        _settings = settings;
        _conversations = conversations;
        _flow = flow;
        _faqs = faqs;
    }

    // ===================== Một lượt chat =====================

    public async Task<ChatTurnResult> SendAsync(string userId, string? userName, string text, CancellationToken ct = default)
    {
        text = (text ?? string.Empty).Trim();
        if (text.Length > MaxMessageLength) text = text[..MaxMessageLength];

        var setting = await _settings.GetAsync();
        var now = BusinessHours.NowInVietnam();
        var open = BusinessHours.IsOpen(setting, now);

        // Ngoài giờ thì nhân viên không trực: chỉ cần vài phút nhân viên không nhắn là bot nhận lại cuộc trò chuyện
        var conv = await _conversations.GetOrCreateAsync(userId, userName);
        if (await _conversations.AutoReturnIfIdleAsync(conv.Id, open ? StaffIdleTimeout : AfterHoursStaffIdleTimeout))
            conv = (await _conversations.GetAsync(conv.Id))!;

        var result = new List<ChatMessageView>();
        if (text.Length == 0) return new(result, conv.Mode);
        result.Add(await _conversations.AddMessageAsync(conv.Id, ChatSender.Customer, text));

        // Nhân viên đang trả lời -> bot không chen vào
        if (conv.Mode == ChatMode.Human) return new(result, conv.Mode);

        var q = ChatText.Normalize(text);
        var state = await _conversations.LoadStateAsync(conv.Id);

        // Khách đòi gặp người / khiếu nại
        var handoff = HandoffReason(q);
        if (handoff != null)
        {
            if (!open)
            {
                // Ngoài giờ: xin lỗi, ghi lại cho nhân viên liên hệ khi vào ca, bot vẫn tiếp tục tư vấn
                await _conversations.RequestStaffLaterAsync(conv.Id, handoff);
                state.AfterHoursNoticeUntil = BusinessHours.NextOpen(setting, now);
                await _conversations.SaveStateAsync(conv.Id, state);
                result.Add(await _conversations.AddMessageAsync(conv.Id, ChatSender.Bot,
                    ChatText.Personalize(BusinessHours.AfterHoursText(setting, now), setting)));
                return new(result, ChatMode.Bot);
            }

            await _conversations.HandoffAsync(conv.Id, handoff);
            var msg = $"Mình đã báo nhân viên rồi nha, bạn đợi chút xíu sẽ có người nhắn lại bạn ngay trong khung chat này. " +
                      $"Cửa hàng làm việc {setting.WorkingHours}; ngoài giờ thì bạn gọi {Helpers.ShopUi.Hotline} giúp mình nha.";
            result.Add(await _conversations.AddMessageAsync(conv.Id, ChatSender.Bot, ChatText.Personalize(msg, setting)));
            return new(result, ChatMode.Human);
        }

        // Ngoài giờ: lần đầu khách nhắn trong kỳ nghỉ này thì báo trước, rồi trả lời câu hỏi như bình thường
        if (await AfterHoursNoticeAsync(conv.Id, state, setting, now, open) is { } notice) result.Add(notice);

        // Khách tả triệu chứng xe ("phanh kêu ken két") -> chẩn đoán theo bảng triệu chứng, không cần AI.
        // Đang đặt hàng (hỏi tên, địa chỉ...) thì không chẩn đoán để khỏi hiểu nhầm.
        if (state.Stage == ChatStage.Browsing && await DiagnoseAsync(userId, q, state, setting, ct) is { } diagnosis)
        {
            if (diagnosis.Products.Count > 0) state.Focus = diagnosis.Products.Select(p => p.Id).ToList();
            await _conversations.SaveStateAsync(conv.Id, state);
            result.Add(await _conversations.AddMessageAsync(conv.Id, ChatSender.Bot, diagnosis.Reply, diagnosis.Products));
            return new(result, ChatMode.Bot);
        }

        var history = await LoadHistoryAsync(conv.Id);

        // Tìm theo câu mới nhất; không ra thì ghép thêm các câu trước (vd: "bugi denso" -> "giá bao nhiêu")
        var products = await FindProductsAsync(text, ct);
        var fromContext = false;
        if (products.Count == 0)
        {
            var recent = string.Join(" ", history.Where(m => m.Role == "user").TakeLast(3).Select(m => m.Content));
            products = await FindProductsAsync(recent, ct);
            fromContext = products.Count > 0;
        }

        // Phần code lo: đặt hàng, tra đơn, xin ảnh
        ChatReply reply;
        var flow = await _flow.HandleAsync(userId, state, text, fromContext ? Array.Empty<int>() : products.Select(p => p.Id).ToList());
        if (flow != null)
        {
            var cards = await LoadProductsAsync(flow.ProductIds, ct);
            reply = new ChatReply(ChatText.Personalize(flow.Text, setting), cards, false);
        }
        else
        {
            reply = await AnswerAsync(history, products, fromContext, setting, ct);
        }

        // Nhớ các sản phẩm vừa gửi thẻ để hiểu "lấy cái thứ 2", "cho xem ảnh cái này"
        if (reply.Products.Count > 0) state.Focus = reply.Products.Select(p => p.Id).ToList();
        await _conversations.SaveStateAsync(conv.Id, state);

        result.Add(await _conversations.AddMessageAsync(conv.Id, ChatSender.Bot, reply.Reply, reply.Products, usedAi: reply.UsedAi));
        return new(result, ChatMode.Bot);
    }

    public async Task<ChatTurnResult> SendImageAsync(string userId, string? userName, byte[] image, string mediaType, string? note,
        string? thumbnailDataUrl, CancellationToken ct = default)
    {
        var setting = await _settings.GetAsync();
        var now = BusinessHours.NowInVietnam();
        var open = BusinessHours.IsOpen(setting, now);

        var conv = await _conversations.GetOrCreateAsync(userId, userName);
        if (await _conversations.AutoReturnIfIdleAsync(conv.Id, open ? StaffIdleTimeout : AfterHoursStaffIdleTimeout))
            conv = (await _conversations.GetAsync(conv.Id))!;

        var thumb = thumbnailDataUrl != null && thumbnailDataUrl.StartsWith("data:image/") && thumbnailDataUrl.Length < 200_000
            ? thumbnailDataUrl : null;
        var result = new List<ChatMessageView>
        {
            await _conversations.AddMessageAsync(conv.Id, ChatSender.Customer,
                string.IsNullOrWhiteSpace(note) ? "[Ảnh]" : "[Ảnh] " + note.Trim(), imageDataUrl: thumb)
        };
        if (conv.Mode == ChatMode.Human) return new(result, conv.Mode);

        var state = await _conversations.LoadStateAsync(conv.Id);
        if (await AfterHoursNoticeAsync(conv.Id, state, setting, now, open) is { } notice) result.Add(notice);

        var reply = await IdentifyImageAsync(image, mediaType, note, ct);
        if (reply.Products.Count > 0) state.Focus = reply.Products.Select(p => p.Id).ToList();
        await _conversations.SaveStateAsync(conv.Id, state);
        result.Add(await _conversations.AddMessageAsync(conv.Id, ChatSender.Bot, ChatText.Personalize(reply.Reply, setting),
            reply.Products, usedAi: reply.UsedAi));
        return new(result, ChatMode.Bot);
    }

    // ===================== Chẩn đoán theo triệu chứng =====================

    /// <summary>Câu hỏi lại để chẩn đoán chỉ có hiệu lực trong khoảng này.</summary>
    private static readonly TimeSpan DiagnosisAnswerWindow = TimeSpan.FromMinutes(10);

    /// <summary>
    /// Chẩn đoán tin của khách theo <see cref="CarDiagnosis"/>: khớp triệu chứng thì trả lời mức độ, nguyên nhân,
    /// lời khuyên và phụ tùng liên quan (ưu tiên đúng xe của khách); tả chung chung thì hỏi lại một câu.
    /// Không phải triệu chứng thì null (đi tiếp luồng thường).
    /// </summary>
    private async Task<ChatReply?> DiagnoseAsync(string userId, string q, ChatState state, BotSetting setting, CancellationToken ct)
    {
        Symptom? symptom;
        if (state.PendingDiagnosis is { } key && state.PendingDiagnosisAt > DateTime.Now - DiagnosisAnswerWindow
            && CarDiagnosis.FindClarification(key) is { } ask)
        {
            // Khách đang trả lời câu hỏi lại; trả lời lạc đề thì bỏ câu hỏi, xử lý như tin thường
            state.PendingDiagnosis = null;
            state.PendingDiagnosisAt = null;
            symptom = CarDiagnosis.Answer(ask, q);
            if (symptom == null) return null;
        }
        else
        {
            var found = CarDiagnosis.Diagnose(q);
            if (found == null) return null;
            if (found.Ask != null)
            {
                state.PendingDiagnosis = found.Ask.Key;
                state.PendingDiagnosisAt = DateTime.Now;
                return new ChatReply(ChatText.Personalize(found.Ask.Question, setting), new(), false);
            }
            symptom = found.Symptom!;
        }

        var vehicle = await FindCustomerVehicleAsync(userId, ct);
        var text = CarDiagnosis.Describe(symptom, setting.EmojiLevel != EmojiLevel.None, vehicle?.DisplayName);
        var parts = await FindPartsAsync(symptom.PartKeywords, vehicle, ct);
        if (parts.Count > 0)
            text += "\nPhụ tùng liên quan mình gửi bên dưới, cần thì nhắn \"lấy cái thứ 1\" là mình lên đơn nha.";
        return new ChatReply(ChatText.Personalize(text, setting), parts, false);
    }

    /// <summary>
    /// Xe của khách (Xe của tôi): khách web lấy theo tài khoản; khách Zalo lấy qua tài khoản đã liên kết.
    /// Có nhiều xe thì lấy xe cập nhật km gần nhất. Không có thì null.
    /// </summary>
    private async Task<UserVehicle?> FindCustomerVehicleAsync(string userId, CancellationToken ct)
    {
        var webUserId = ZaloIds.FromUserId(userId) is { } chatId
            ? await _db.ZaloAccountLinks.AsNoTracking().Where(l => l.ChatId == chatId).Select(l => l.UserId).FirstOrDefaultAsync(ct)
            : userId;
        if (webUserId == null) return null;
        return await _db.UserVehicles.AsNoTracking()
            .Where(v => v.UserId == webUserId)
            .OrderByDescending(v => v.KmUpdatedAt)
            .FirstOrDefaultAsync(ct);
    }

    /// <summary>
    /// Phụ tùng có tên chứa một trong các từ khóa (từ khóa đứng trước được ưu tiên), ưu tiên hàng ghi đúng dòng / hãng xe
    /// của khách và còn hàng. Tối đa 3 món.
    /// </summary>
    private async Task<List<ChatProduct>> FindPartsAsync(string[] keywords, UserVehicle? vehicle, CancellationToken ct)
    {
        var keys = keywords.Select(ChatText.RemoveDiacritics).Where(k => k.Length > 0).ToList();
        if (keys.Count == 0) return new();
        var model = vehicle == null ? "" : ChatText.RemoveDiacritics(vehicle.CarModel);
        var make = vehicle == null ? "" : ChatText.RemoveDiacritics(vehicle.Make);

        var all = await _db.Products.AsNoTracking()
            .Where(p => p.IsActive)
            .Select(p => new { p.Id, p.Name, p.PartNumber, p.Price, p.Stock, p.ImageUrl })
            .Take(1000)
            .ToListAsync(ct);

        return all
            .Select(p =>
            {
                var text = " " + ChatText.RemoveDiacritics(p.Name) + " ";
                var keyIndex = keys.FindIndex(k => text.Contains(" " + k + " ") || text.Contains(" " + k));
                if (keyIndex < 0) return (p, score: -1);
                var score = (keys.Count - keyIndex) * 10
                          + (model.Length > 0 && text.Contains(" " + model) ? 6 : 0)
                          + (make.Length > 0 && text.Contains(" " + make) ? 2 : 0)
                          + (p.Stock > 0 ? 1 : 0);
                return (p, score);
            })
            .Where(x => x.score >= 0)
            .OrderByDescending(x => x.score)
            .Take(3)
            .Select(x => new ChatProduct(x.p.Id, x.p.Name, x.p.PartNumber, x.p.Price, x.p.Stock, x.p.ImageUrl))
            .ToList();
    }

    /// <summary>
    /// Ngoài giờ làm việc và bật "Báo khách khi ngoài giờ": thêm câu báo (mỗi kỳ nghỉ một lần, nhớ trong state).
    /// Trong giờ hoặc đã báo rồi thì null.
    /// </summary>
    private async Task<ChatMessageView?> AfterHoursNoticeAsync(int conversationId, ChatState state, BotSetting setting,
        DateTime now, bool open)
    {
        if (open || !setting.AfterHoursNotice) return null;
        var next = BusinessHours.NextOpen(setting, now);
        if (state.AfterHoursNoticeUntil == next) return null;

        state.AfterHoursNoticeUntil = next; // state được lưu cùng lượt trả lời
        return await _conversations.AddMessageAsync(conversationId, ChatSender.Bot,
            ChatText.Personalize(BusinessHours.AfterHoursText(setting, now), setting));
    }

    /// <summary>Khách đòi gặp người thật hoặc khiếu nại -> lý do chuyển; không thì null.</summary>
    public static string? HandoffReason(string q)
    {
        if (ChatText.HasAny(q, "khieu nai", "phan nan", "buc xuc", "lua dao", "qua te", "te qua", "hang loi", "hang gia",
                "hang dom", "giao sai", "giao thieu", "hoan tien", "boc phot", "that vong"))
            return "Khách khiếu nại / phản ánh";
        if (ChatText.HasAny(q, "gap nhan vien", "gap nguoi that", "noi chuyen voi nguoi", "noi chuyen voi nhan vien",
                "goi nhan vien", "chuyen nhan vien", "can nhan vien", "nhan vien tu van", "tu van vien", "gap admin",
                "gap quan ly", "cho gap nguoi", "muon gap nguoi", "nguoi that tra loi", "nhan vien dau"))
            return "Khách muốn gặp nhân viên";
        return null;
    }

    /// <summary>Lịch sử gần đây dạng user/assistant cho AI (tin nhân viên tính là assistant).</summary>
    private async Task<List<ChatMessage>> LoadHistoryAsync(int conversationId)
    {
        var rows = await _db.ConversationMessages.AsNoTracking()
            .Where(m => m.ConversationId == conversationId && m.Sender != ChatSender.System)
            .OrderByDescending(m => m.Id)
            .Take(MaxHistory)
            .Select(m => new { m.Sender, m.Content })
            .ToListAsync();
        rows.Reverse();
        return rows
            .Select(m => new ChatMessage(m.Sender == ChatSender.Customer ? "user" : "assistant",
                m.Content.Length > MaxMessageLength ? m.Content[..MaxMessageLength] : m.Content))
            .SkipWhile(m => m.Role != "user")
            .ToList();
    }

    private async Task<List<ChatProduct>> LoadProductsAsync(IReadOnlyList<int> ids, CancellationToken ct)
    {
        if (ids.Count == 0) return new();
        var list = await _db.Products.AsNoTracking()
            .Where(p => ids.Contains(p.Id))
            .Select(p => new ChatProduct(p.Id, p.Name, p.PartNumber, p.Price, p.Stock, p.ImageUrl))
            .ToListAsync(ct);
        return ids.Select(id => list.FirstOrDefault(p => p.Id == id)).Where(p => p != null).Select(p => p!).ToList();
    }

    // ===================== Tư vấn / hỏi đáp =====================

    private async Task<ChatReply> AnswerAsync(List<ChatMessage> history, List<ChatProduct> products, bool fromContext,
        BotSetting setting, CancellationToken ct)
    {
        var question = history.LastOrDefault(m => m.Role == "user")?.Content ?? string.Empty;
        if (string.IsNullOrWhiteSpace(question))
            return new ChatReply("Bạn cần tìm phụ tùng gì nè? Cho mình biết tên phụ tùng hoặc dòng xe nha.", new(), false);

        var faqs = await _faqs.FindAsync(question);
        var apiKey = _config["Anthropic:ApiKey"];
        if (setting.AiEnabled && !string.IsNullOrWhiteSpace(apiKey))
        {
            try
            {
                var reply = await CallClaudeAsync(apiKey, history, products, faqs, setting, ct);
                if (!string.IsNullOrWhiteSpace(reply))
                {
                    // Chặn số tiền bịa: AI nêu số tiền không khớp giá thật -> dùng câu trả lời theo mẫu
                    var unknown = MoneyGuard.FindUnknownAmounts(reply, products.Select(p => p.Price));
                    if (unknown.Count > 0)
                    {
                        _logger.LogWarning("Chặn câu trả lời AI có số tiền không khớp giá thật: {Amounts}", string.Join(", ", unknown));
                    }
                    else
                    {
                        // Chỉ hiện thẻ sản phẩm mà AI có nhắc tới (theo mã hoặc tên) -> chào hỏi thì không hiện thẻ
                        var mentioned = products
                            .Where(p => reply.Contains(p.PartNumber, StringComparison.OrdinalIgnoreCase)
                                     || reply.Contains(p.Name, StringComparison.OrdinalIgnoreCase))
                            .Take(4)
                            .ToList();
                        return new ChatReply(reply, mentioned, true);
                    }
                }
            }
            catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or JsonException)
            {
                _logger.LogWarning(ex, "Gọi Claude API thất bại, chuyển sang trả lời đơn giản.");
            }
        }

        // Không dùng AI: có câu hỏi thường gặp khớp thì trả lời theo FAQ của cửa hàng
        if (faqs.Count > 0 && (products.Count == 0 || fromContext))
            return new ChatReply(ChatText.Personalize(faqs[0].Answer, setting), new(), false);

        return FallbackReply(question, products, fromContext, history.Count(m => m.Role == "user"), setting);
    }

    // ===================== Tìm phụ tùng bằng ảnh =====================

    private async Task<ChatReply> IdentifyImageAsync(byte[] image, string mediaType, string? note, CancellationToken ct)
    {
        var apiKey = _config["Anthropic:ApiKey"];
        if (string.IsNullOrWhiteSpace(apiKey))
        {
            return new ChatReply(
                "Tính năng tìm bằng ảnh cần bật trợ lý AI nên hiện chưa dùng được bạn ơi. " +
                "Bạn gõ giúp mình tên phụ tùng hoặc mã in trên vỏ (vd: IK20TT, 04465-0D020) là mình tìm liền nha!",
                new(), false);
        }

        var prompt =
            "Đây là ảnh khách gửi cho cửa hàng phụ tùng ô tô. Hãy nhận diện phụ tùng trong ảnh. " +
            "Nếu thấy chữ / mã in trên sản phẩm hoặc tem nhãn thì đọc chính xác. " +
            (string.IsNullOrWhiteSpace(note) ? "" : $"Khách ghi thêm: \"{note.Trim()}\". ") +
            "Chỉ trả về đúng một đối tượng JSON, không giải thích thêm, theo mẫu: " +
            "{\"is_car_part\": true, \"part_name_vi\": \"tên phụ tùng tiếng Việt, vd: má phanh, bugi, lọc gió\", " +
            "\"part_number\": \"mã đọc được hoặc null\", \"brand\": \"hãng đọc được hoặc null\", " +
            "\"vehicle_hint\": \"dòng xe nếu thấy hoặc null\", \"keywords\": [\"từ khóa tìm kiếm tiếng Việt\"], " +
            "\"confidence\": \"cao | trung bình | thấp\", \"note\": \"một câu mô tả ngắn tình trạng / đặc điểm\"}";

        var body = new
        {
            model = _config["Anthropic:Model"] ?? "claude-haiku-5-5",
            max_tokens = 400,
            messages = new object[]
            {
                new
                {
                    role = "user",
                    content = new object[]
                    {
                        new { type = "image", source = new { type = "base64", media_type = mediaType, data = Convert.ToBase64String(image) } },
                        new { type = "text", text = prompt }
                    }
                }
            }
        };

        ImageIdentification? info = null;
        try
        {
            var text = await SendToClaudeAsync(apiKey, body, ct);
            info = ParseIdentification(text);
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or JsonException)
        {
            _logger.LogWarning(ex, "Nhận diện ảnh thất bại.");
        }

        if (info == null)
            return new ChatReply("Xin lỗi, mình chưa xem được ảnh này. Bạn thử chụp lại rõ hơn, hoặc gõ tên phụ tùng giúp mình nha.", new(), true);

        if (info.IsCarPart == false)
            return new ChatReply("Hmm, mình chưa nhận ra phụ tùng ô tô nào trong ảnh này. Bạn chụp gần món phụ tùng, hoặc chụp tem mã trên hộp giúp mình nha.", new(), true);

        // Tìm trong kho theo mã, hãng, tên và từ khóa AI đưa ra
        var query = string.Join(" ", new[] { info.PartNumber, info.Brand, info.PartNameVi, info.VehicleHint }
            .Concat(info.Keywords ?? new List<string>())
            .Where(x => !string.IsNullOrWhiteSpace(x)));
        var products = await FindProductsAsync(query, ct);

        var name = string.IsNullOrWhiteSpace(info.PartNameVi) ? "một phụ tùng ô tô" : info.PartNameVi.Trim();
        var sb = new StringBuilder();
        sb.Append($"Ảnh này trông giống {name}");
        if (!string.IsNullOrWhiteSpace(info.Brand)) sb.Append($" hãng {info.Brand.Trim()}");
        if (!string.IsNullOrWhiteSpace(info.PartNumber)) sb.Append($", mình đọc được mã {info.PartNumber.Trim()}");
        sb.Append(". ");
        if (!string.IsNullOrWhiteSpace(info.Note)) sb.Append(info.Note.Trim().TrimEnd('.') + ". ");

        if (products.Count > 0)
            sb.Append(products.Count == 1
                ? "Bên mình có món này nè, bạn xem bên dưới nha."
                : $"Bên mình có {products.Count} món phù hợp, bạn xem bên dưới nha.");
        else
            sb.Append($"Tiếc là món này chưa có trên web. Bạn gọi {Helpers.ShopUi.Hotline} để bên mình kiểm tra kho giúp nha.");

        if (string.Equals(info.Confidence?.Trim(), "thấp", StringComparison.OrdinalIgnoreCase))
            sb.Append(" Mình chưa chắc lắm, bạn chụp rõ tem mã hoặc cho mình biết dòng xe để mình tìm chính xác hơn nhé.");
        else if (products.Count > 0 && string.IsNullOrWhiteSpace(info.VehicleHint))
            sb.Append(" Bạn đi xe gì để mình kiểm tra món nào lắp vừa nha?");

        return new ChatReply(sb.ToString(), products.Take(5).ToList(), true);
    }

    private sealed class ImageIdentification
    {
        [JsonPropertyName("is_car_part")] public bool? IsCarPart { get; set; }
        [JsonPropertyName("part_name_vi")] public string? PartNameVi { get; set; }
        [JsonPropertyName("part_number")] public string? PartNumber { get; set; }
        [JsonPropertyName("brand")] public string? Brand { get; set; }
        [JsonPropertyName("vehicle_hint")] public string? VehicleHint { get; set; }
        [JsonPropertyName("keywords")] public List<string>? Keywords { get; set; }
        [JsonPropertyName("confidence")] public string? Confidence { get; set; }
        [JsonPropertyName("note")] public string? Note { get; set; }
    }

    /// <summary>Lấy đối tượng JSON trong câu trả lời của AI (bỏ phần chữ thừa nếu có).</summary>
    private static ImageIdentification? ParseIdentification(string? text)
    {
        if (string.IsNullOrWhiteSpace(text)) return null;
        var start = text.IndexOf('{');
        var end = text.LastIndexOf('}');
        if (start < 0 || end <= start) return null;
        var json = text[start..(end + 1)];
        var info = JsonSerializer.Deserialize<ImageIdentification>(json);
        if (info == null) return null;
        // "null" dạng chuỗi -> null thật
        static string? Clean(string? s) => string.IsNullOrWhiteSpace(s) || s.Trim().Equals("null", StringComparison.OrdinalIgnoreCase) ? null : s;
        info.PartNumber = Clean(info.PartNumber);
        info.Brand = Clean(info.Brand);
        info.VehicleHint = Clean(info.VehicleHint);
        info.Note = Clean(info.Note);
        return info;
    }

    // ===================== Tìm sản phẩm liên quan =====================

    private async Task<List<ChatProduct>> FindProductsAsync(string question, CancellationToken ct)
    {
        var words = ChatText.Normalize(question)
            .Split(' ', StringSplitOptions.RemoveEmptyEntries)
            .Where(w => w.Length >= 2 && !StopWords.Contains(w))
            .Distinct()
            .ToList();
        if (words.Count == 0) return new();

        var all = await _db.Products
            .AsNoTracking()
            .Where(p => p.IsActive)
            .Select(p => new
            {
                p.Id, p.Name, p.PartNumber, p.Price, p.Stock, p.ImageUrl,
                Category = p.Category!.Name,
                Brand = p.Brand!.Name,
                p.OemNumber
            })
            .Take(1000)
            .ToListAsync(ct);

        var scored = all
            .Select(p =>
            {
                var text = ChatText.RemoveDiacritics($"{p.Name} {p.PartNumber} {p.OemNumber} {p.Category} {p.Brand}");
                var tokens = text.Split(' ', StringSplitOptions.RemoveEmptyEntries).ToHashSet();
                var score = 0;
                foreach (var w in words)
                {
                    if (tokens.Contains(w)) score += 2;                     // khớp nguyên từ
                    else if (w.Length >= 4 && text.Contains(w)) score += 1; // khớp một phần
                }
                // Khớp mã phụ tùng (vd "ik20tt", "d2228") được ưu tiên cao
                var code = ChatText.RemoveDiacritics(p.PartNumber).Replace(" ", "");
                if (words.Any(w => w.Length >= 4 && code.Contains(w))) score += 6;
                return (p, score);
            })
            .Where(x => x.score > 0)
            .ToList();
        if (scored.Count == 0) return new();

        // Bỏ các kết quả kém liên quan hơn hẳn kết quả tốt nhất
        var best = scored.Max(x => x.score);
        return scored
            .Where(x => x.score * 10 >= best * 6)
            .OrderByDescending(x => x.score)
            .ThenByDescending(x => x.p.Stock > 0)
            .Take(MaxContextProducts)
            .Select(x => new ChatProduct(x.p.Id, x.p.Name, x.p.PartNumber, x.p.Price, x.p.Stock, x.p.ImageUrl))
            .ToList();
    }

    private static readonly HashSet<string> StopWords = new()
    {
        "cho", "toi", "minh", "ban", "can", "mua", "tim", "co", "khong", "ko", "gia", "bao", "nhieu",
        "xe", "cua", "la", "va", "voi", "nao", "loai", "hang", "con", "nhe", "a", "oi", "shop", "di",
        "the", "gi", "duoc", "dung", "o", "to", "em", "anh", "chi", "hoi", "muon", "xin", "nay", "do",
        "alo", "chao", "hello", "hi", "hey", "ad", "admin", "cam", "on", "ok", "oke", "vang", "da", "uk", "u",
        "nha", "nhe", "vay", "ha", "a", "ah", "thi", "sao", "the", "nua", "them", "ve", "hien", "tai", "dang",
        "lam", "biet", "giup", "tu", "van", "ban", "ai", "tien", "re", "dat", "mac", "tot", "nhat", "cai", "bo",
        // từ hay gặp khi đặt hàng / tra đơn - không dùng để tìm sản phẩm
        "lay", "chot", "len", "don", "luon", "roi", "thu", "mau", "mon", "san", "pham", "hinh", "xem", "gui",
        // (không bỏ "dia" - đĩa phanh, "dien" - bơm điện)
        "thoai", "ten", "sdt", "email", "ship", "giao", "nhan", "vien", "gap"
    };

    // ===================== Gọi Claude API =====================

    private async Task<string?> CallClaudeAsync(string apiKey, List<ChatMessage> messages, List<ChatProduct> products,
        List<Faq> faqs, BotSetting setting, CancellationToken ct)
    {
        var body = new
        {
            model = _config["Anthropic:Model"] ?? "claude-haiku-5-5",
            max_tokens = 600,
            system = BuildSystemPrompt(products, faqs, setting),
            messages = messages.Select(m => new { role = m.Role, content = m.Content })
        };
        return await SendToClaudeAsync(apiKey, body, ct);
    }

    /// <summary>Gửi yêu cầu tới Claude Messages API, trả về đoạn text đầu tiên (null nếu lỗi).</summary>
    private async Task<string?> SendToClaudeAsync(string apiKey, object body, CancellationToken ct)
    {
        var version = _config["Anthropic:Version"] ?? "2026-10-21";
        using var req = new HttpRequestMessage(HttpMethod.Post, "https://api.anthropic.com/v1/messages")
        {
            Content = JsonContent.Create(body)
        };
        req.Headers.Add("x-api-key", apiKey);
        req.Headers.Add("anthropic-version", version);

        using var res = await _http.SendAsync(req, ct);
        if (!res.IsSuccessStatusCode)
        {
            _logger.LogWarning("Claude API trả về {Status}: {Body}", (int)res.StatusCode, await res.Content.ReadAsStringAsync(ct));
            return null;
        }

        var data = await res.Content.ReadFromJsonAsync<ClaudeResponse>(cancellationToken: ct);
        return data?.Content?
            .Where(c => c.Type == "text")
            .Select(c => c.Text)
            .FirstOrDefault()?
            .Trim();
    }

    private static string BuildSystemPrompt(List<ChatProduct> products, List<Faq> faqs, BotSetting s)
    {
        var vi = CultureInfo.GetCultureInfo("vi-VN");
        var me = s.BotPronoun;
        var you = s.CustomerPronoun;
        var emoji = s.EmojiLevel switch
        {
            EmojiLevel.None => "Không dùng emoji.",
            EmojiLevel.Many => "Dùng emoji thoải mái để tạo không khí vui vẻ (1-2 emoji mỗi tin).",
            _ => "Thỉnh thoảng mới dùng 1 emoji, không dùng ở mọi tin."
        };

        var sb = new StringBuilder();
        sb.AppendLine($"Bạn tên là \"{s.BotName}\", nhân viên tư vấn của cửa hàng phụ tùng ô tô H AUTO, đang nhắn tin trực tiếp với khách.");
        sb.AppendLine("Cách nói chuyện:");
        sb.AppendLine($"- Xưng \"{me}\" và gọi khách là \"{you}\". Giọng điệu: {s.Tone}.");
        sb.AppendLine("- Nói như người thật nhắn tin, câu ngắn, thường 1-3 câu; không gạch đầu dòng, không markdown, không lặp lại câu hỏi của khách.");
        sb.AppendLine($"- {emoji}");
        sb.AppendLine($"- Khách chào hỏi, cảm ơn, nói chuyện phiếm thì đáp lại tự nhiên rồi hỏi {you} đang cần phụ tùng gì; không liệt kê sản phẩm khi khách chưa hỏi.");
        sb.AppendLine("- Khi tư vấn, hỏi lại một câu cần thiết (dòng xe, đời xe) thay vì hỏi nhiều thứ cùng lúc.");
        sb.AppendLine("- Nhắc tên sản phẩm kèm mã phụ tùng khi giới thiệu để khách dễ tìm.");
        sb.AppendLine("Quy tắc:");
        sb.AppendLine("- Chỉ nêu giá, mã và tồn kho có trong DANH SÁCH SẢN PHẨM bên dưới. Không tự bịa sản phẩm, giá hay thông số, không tự tính tổng tiền.");
        sb.AppendLine("- Nếu không có sản phẩm phù hợp, nói rõ là cửa hàng chưa có trên web và mời khách gọi hotline " + Helpers.ShopUi.Hotline + ".");
        sb.AppendLine("- Không khẳng định phụ tùng chắc chắn lắp vừa xe nếu tên sản phẩm không ghi rõ dòng xe đó.");
        sb.AppendLine("- Khách đặt hàng được ngay trong khung chat: chỉ cần nhắn kiểu \"lấy cái này\", \"lấy 2 cái\" hoặc \"chốt đơn\", hệ thống sẽ hỏi thông tin nhận hàng và lên đơn. Cũng có thể bấm 'Thêm vào giỏ' rồi đặt trên web. Thanh toán khi nhận hàng (COD).");
        sb.AppendLine("- Bạn KHÔNG tự lên đơn và không bao giờ nói đơn đã được tạo / xác nhận; việc đó do hệ thống làm.");
        sb.AppendLine("- Khách hỏi tình trạng đơn thì mời khách nhắn \"kiểm tra đơn\" hoặc xem mục 'Đơn hàng của tôi'. Khách cần người thật thì mời nhắn \"gặp nhân viên\".");
        sb.AppendLine("- Câu hỏi về chính sách (đổi trả, bảo hành, giao hàng) chỉ trả lời theo phần CHÍNH SÁCH và CÂU HỎI THƯỜNG GẶP bên dưới; không có thì mời khách gọi hotline.");
        sb.AppendLine("- Chỉ trả lời các câu hỏi liên quan đến phụ tùng ô tô và mua hàng tại cửa hàng; câu hỏi ngoài lề thì lịch sự từ chối.");
        sb.AppendLine();
        sb.AppendLine($"Thông tin cửa hàng: giờ làm việc {s.WorkingHours}; hotline " + Helpers.ShopUi.Hotline + ".");
        var now = BusinessHours.NowInVietnam();
        if (!BusinessHours.IsOpen(s, now))
        {
            var next = BusinessHours.NextOpen(s, now);
            sb.AppendLine("HIỆN ĐANG NGOÀI GIỜ LÀM VIỆC: nhân viên không trực" +
                          (next is { } n ? $", mở lại lúc {BusinessHours.NextOpenText(n, now)}" : "") +
                          ". Bạn vẫn tự tư vấn, báo giá và hướng dẫn khách đặt hàng như bình thường; " +
                          "không hứa nhân viên sẽ nhắn hay gọi ngay. Đơn đặt ngoài giờ sẽ được cửa hàng xác nhận khi vào ca.");
        }
        sb.AppendLine("CHÍNH SÁCH: " + (string.IsNullOrWhiteSpace(s.Policies) ? "(cửa hàng chưa nhập)" : s.Policies));
        if (faqs.Count > 0)
        {
            sb.AppendLine("CÂU HỎI THƯỜNG GẶP (cửa hàng soạn sẵn, trả lời đúng theo nội dung này):");
            foreach (var f in faqs) sb.AppendLine($"- Hỏi: {f.Question} | Đáp: {f.Answer}");
        }
        sb.AppendLine();
        sb.AppendLine("DANH SÁCH SẢN PHẨM LIÊN QUAN (dữ liệu thật từ hệ thống):");
        if (products.Count == 0)
        {
            sb.AppendLine("(không tìm thấy sản phẩm nào khớp câu hỏi)");
        }
        foreach (var p in products)
        {
            var stock = p.Stock <= 0 ? "hết hàng" : p.Stock <= InventoryRules.LowStockThreshold ? $"còn {p.Stock} (sắp hết)" : "còn hàng";
            sb.AppendLine($"- {p.Name} | mã {p.PartNumber} | giá {p.Price.ToString("N0", vi)} đ | {stock}");
        }
        return sb.ToString();
    }

    private sealed class ClaudeResponse
    {
        [JsonPropertyName("content")] public List<ClaudeContent>? Content { get; set; }
    }

    private sealed class ClaudeContent
    {
        [JsonPropertyName("type")] public string? Type { get; set; }
        [JsonPropertyName("text")] public string? Text { get; set; }
    }

    // ===================== Trả lời khi không dùng AI =====================

    private static ChatReply FallbackReply(string question, List<ChatProduct> products, bool fromContext, int turn, BotSetting s)
    {
        var q = ChatText.Normalize(question);
        bool Has(params string[] phrases) => ChatText.HasAny(q, phrases);
        var vi = CultureInfo.GetCultureInfo("vi-VN");
        var hotline = Helpers.ShopUi.Hotline;
        // Mọi câu trả lời trong hàm này đều đi qua Text(...) -> đổi xưng hô, thêm emoji theo cấu hình
        ChatReply Text(string reply) => new(ChatText.Personalize(reply, s), new(), false);

        var greeting = Has("alo", "chao", "xin chao", "hello", "hi", "hey", "shop oi", "ad oi", "ban oi", "em oi");
        var thanks = Has("cam on");
        var bye = Has("tam biet", "bye", "bai", "hen gap lai");

        // --- Chào hỏi / cảm ơn / tạm biệt (khi không kèm câu hỏi sản phẩm) ---
        if (products.Count == 0 || fromContext)
        {
            if (thanks) return Text(Pick("Không có gì nè! Bạn cần thêm gì cứ nhắn mình nha.", "Dạ không có chi ạ, chúc bạn chạy xe êm nha!", "Rất vui được giúp bạn! Có gì cứ hỏi mình nhé."));
            if (bye) return Text(Pick("Chào bạn nha, hẹn gặp lại!", "Tạm biệt bạn, chúc bạn một ngày vui vẻ!"));
            if (greeting && q.Split(' ', StringSplitOptions.RemoveEmptyEntries).Length <= 4)
                return Text(turn <= 1
                    ? Pick($"Chào bạn! Mình là {s.BotName} của H AUTO đây. Bạn đang tìm phụ tùng gì, cho xe nào vậy?",
                           "Alo, mình nghe nè! Bạn cần tìm phụ tùng gì cho xe ạ?",
                           "Chào bạn nha! Hôm nay xe bạn cần thay gì nè?")
                    : Pick("Mình vẫn ở đây nè! Bạn cần hỏi thêm gì không?", "Dạ mình nghe đây ạ, bạn cứ hỏi nha."));
            if (Has("ok", "u", "vang", "da", "duoc", "ok roi"))
                return Text(Pick("Dạ vâng! Bạn cần mình tìm thêm gì không?", "Oke bạn! Có gì cứ nhắn mình nha."));
        }

        // --- Câu hỏi thường gặp ---
        if (Has("ban la ai", "bot", "nguoi that", "ai vay"))
            return Text($"Mình là {s.BotName}, trợ lý tự động của H AUTO. Mình giúp bạn tìm phụ tùng, xem giá, tồn kho và lên đơn ngay trong chat. Cần gặp người thật thì bạn nhắn \"gặp nhân viên\" nha.");
        if (Has("dat hang", "cach mua", "mua the nao", "mua sao", "thanh toan", "tra tien", "cod"))
            return Text("Dễ lắm bạn: tìm được món ưng ý thì nhắn mình \"lấy cái này\" (hoặc \"lấy 2 cái\"), mình hỏi thông tin nhận hàng rồi lên đơn luôn trong chat. Hoặc bấm \"Thêm vào giỏ\" rồi đặt trên web cũng được. Bạn trả tiền khi nhận hàng (COD) nha.");
        if (Has("giao hang", "ship", "van chuyen", "phi ship", "bao lau", "may ngay"))
            return Text("Bên mình giao hàng toàn quốc nha bạn. Sau khi đặt, cửa hàng sẽ gọi xác nhận và báo phí ship, thời gian giao luôn.");
        if (Has("bao hanh", "doi tra", "tra hang", "loi"))
            return Text(string.IsNullOrWhiteSpace(s.Policies)
                ? "Phụ tùng được bảo hành theo chính sách của hãng nha bạn. Có vấn đề gì bạn nhắn \"gặp nhân viên\" hoặc gọi " + hotline + " là được hỗ trợ liền."
                : "Chính sách của cửa hàng nè bạn: " + s.Policies + " Cần hỗ trợ thêm thì bạn nhắn \"gặp nhân viên\" nha.");
        if (Has("may gio", "mo cua", "gio mo cua", "gio lam viec", "lam viec", "dong cua", "chu nhat", "nghi le"))
            return Text($"Cửa hàng làm việc {s.WorkingHours} nha bạn. Đặt hàng trên web hay trong chat thì lúc nào cũng được.");
        if (Has("hotline", "so dien thoai", "sdt", "lien he", "dia chi", "zalo"))
            return Text("Bạn gọi hotline " + hotline + " hoặc nhắn \"gặp nhân viên\" ngay ở đây nha. Còn tìm phụ tùng thì cứ hỏi mình.");

        // --- Có sản phẩm phù hợp ---
        if (products.Count > 0)
        {
            var top = products[0];
            var stock = top.Stock <= 0 ? "đang tạm hết hàng"
                      : top.Stock <= InventoryRules.LowStockThreshold ? $"chỉ còn {top.Stock} cái thôi"
                      : "đang còn hàng";
            var price = top.Price.ToString("N0", vi) + "đ";
            var lead = greeting ? "Chào bạn! " : "";

            string reply;
            if (products.Count == 1)
                reply = lead + Pick(
                    $"Có nè bạn! {top.Name} (mã {top.PartNumber}) giá {price}, {stock}.",
                    $"Bên mình có {top.Name}, mã {top.PartNumber}, giá {price} và {stock} nha.");
            else
                reply = lead + Pick(
                    $"Có nè bạn! Mình tìm được {products.Count} món phù hợp. Ví dụ {top.Name} giá {price}, {stock}. Bạn xem thêm bên dưới nha.",
                    $"Bên mình đang có {products.Count} lựa chọn cho bạn, nổi bật là {top.Name} (mã {top.PartNumber}) giá {price}. Bạn xem danh sách bên dưới nhé.");

            reply += top.Stock <= 0
                ? " Món này hết rồi, bạn xem thử các lựa chọn khác hoặc gọi " + hotline + " để đặt trước nha."
                : " " + (products.Count == 1
                    ? Pick("Bạn đi xe gì, đời nào để mình kiểm tra cho chắc nha?", "Ưng thì bạn nhắn \"lấy cái này\", mình lên đơn luôn nha.")
                    : Pick("Bạn đi xe gì, đời nào để mình kiểm tra cho chắc nha?", "Ưng mẫu nào thì nhắn mình \"lấy cái 1\", \"lấy cái 2\"... là được nha."));
            return new ChatReply(ChatText.Personalize(reply, s), products.Take(5).ToList(), false);
        }

        // --- Không hiểu / không có sản phẩm ---
        if (greeting)
            return Text("Chào bạn! Bạn đang tìm phụ tùng gì nè? Ví dụ \"má phanh Vios\" hay \"bugi Toyota\" là mình tìm được liền.");

        return Text(Pick(
            "Hmm, mình chưa tìm thấy món này trên web. Bạn ghi rõ tên phụ tùng với dòng xe giúp mình nha, vd \"má phanh Fortuner\".",
            "Mình chưa hiểu ý bạn lắm. Bạn đang cần phụ tùng gì, cho xe nào vậy?",
            $"Món này hiện chưa có trên web bạn ơi. Bạn gọi {hotline} hoặc nhắn \"gặp nhân viên\" để bên mình kiểm tra kho giúp nha."));
    }

    private static string Pick(params string[] options) => options[Random.Shared.Next(options.Length)];
}

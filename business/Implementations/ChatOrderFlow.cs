using System.Text;
using System.Text.RegularExpressions;
using AutoPartsManagement.Data.Context;
using AutoPartsManagement.Data.Models;
using AutoPartsManagement.Data.Models.Enums;
using AutoPartsManagement.Services.Common;
using AutoPartsManagement.Services.Interfaces;
using AutoPartsManagement.Services.Models;
using Microsoft.EntityFrameworkCore;

namespace AutoPartsManagement.Services.Implementations;

/// <summary>
/// Đặt hàng ngay trong khung chat. Mọi bước đều do code làm, AI không được sửa giỏ hay tự tạo đơn:
///
///   Browsing --"lấy 2 cái này"--> CartOpen --"lên đơn"--> (AskSavedInfo) --> CollectingInfo --> Confirming --"ok"--> tạo đơn
///
/// - Giá và tổng tiền luôn đọc lại từ database.
/// - Tên / SĐT / địa chỉ được kiểm tra ngay khi khách gửi, mục nào sai thì hỏi lại đúng mục đó.
/// - Khách "chốt" lại lần nữa với cùng các món thì trả về đơn cũ, không tạo đơn trùng.
/// </summary>
public partial class ChatOrderFlow : IChatOrderFlow
{
    private const int MaxQuantity = 50;
    private static readonly TimeSpan DuplicateWindow = TimeSpan.FromMinutes(30);

    private readonly ApplicationDbContext _db;
    private readonly IOrderService _orders;

    public ChatOrderFlow(ApplicationDbContext db, IOrderService orders)
    {
        _db = db;
        _orders = orders;
    }

    public async Task<FlowReply?> HandleAsync(string userId, ChatState state, string message, IReadOnlyList<int> mentionedProductIds)
    {
        var q = ChatText.Normalize(message);
        if (q.Length == 0) return null;
        var mentioned = mentionedProductIds ?? Array.Empty<int>();

        // 1) Đang đặt dở mà khách muốn thôi
        if (state.Stage != ChatStage.Browsing && IsCancel(q))
        {
            state.ClearCheckout();
            return FlowReply.Say("Dạ mình đã hủy đơn đang đặt dở rồi nha. Bạn cần tìm phụ tùng gì khác cứ nhắn mình.");
        }

        // 2) Tra cứu đơn đã đặt
        if (IsOrderLookup(q)) return await LookupOrdersAsync(userId, q);

        // 3) Xin ảnh sản phẩm
        if (IsPhotoRequest(q)) return await PhotosAsync(state, q, mentioned);

        return state.Stage switch
        {
            ChatStage.Browsing => await BrowsingAsync(userId, state, q, mentioned),
            ChatStage.CartOpen => await CartOpenAsync(userId, state, q, message, mentioned),
            ChatStage.AskSavedInfo => await AskSavedInfoAsync(state, q, message, mentioned),
            ChatStage.CollectingInfo => await CollectingAsync(state, q, message, mentioned),
            ChatStage.Confirming => await ConfirmingAsync(userId, state, q, message, mentioned),
            _ => null
        };
    }

    // ===================== Các bước =====================

    private async Task<FlowReply?> BrowsingAsync(string userId, ChatState state, string q, IReadOnlyList<int> mentioned)
    {
        var buy = IsBuyIntent(q);
        var checkout = IsCheckoutIntent(q);
        if (!buy && !checkout) return null;

        var target = ResolveProducts(q, state.Focus, mentioned);
        if (target.Count == 0)
        {
            if (checkout && state.Cart.Count > 0) return await StartCheckoutAsync(userId, state);
            return FlowReply.Say("Bạn muốn đặt món nào nè? Bạn gõ tên phụ tùng hoặc mã giúp mình, mình tìm rồi lên đơn luôn cho bạn nha.");
        }
        if (target.Count > 1) return await AskWhichAsync(state, target);

        var added = await AddToCartAsync(state, target[0], ParseQuantity(q) ?? 1, addMore: true);
        if (added.Error != null) return FlowReply.Say(added.Error);

        if (checkout) return await StartCheckoutAsync(userId, state, added.Note);
        state.Stage = ChatStage.CartOpen;
        return FlowReply.Say($"{added.Note}\n{await CartSummaryAsync(state)}\nBạn cần thêm gì nữa không, hay mình lên đơn luôn nha?");
    }

    private async Task<FlowReply?> CartOpenAsync(string userId, ChatState state, string q, string raw, IReadOnlyList<int> mentioned)
    {
        var edit = await TryEditCartAsync(state, q, mentioned);
        if (edit != null)
        {
            if (state.Cart.Count == 0) return FlowReply.Say(edit + " Giỏ trong chat đang trống rồi, bạn cần tìm gì cứ nhắn mình nha.");
            return FlowReply.Say($"{edit}\n{await CartSummaryAsync(state)}\nBạn cần thêm gì nữa không, hay mình lên đơn luôn nha?");
        }

        // Khách gửi luôn thông tin nhận hàng -> coi như muốn lên đơn
        var info = CustomerInfoParser.Parse(raw);
        if (info.Phone != null || info.Address != null)
        {
            Apply(state, info);
            state.Stage = ChatStage.CollectingInfo;
            return await NextInfoStepAsync(state, info);
        }

        if (IsCheckoutIntent(q) || IsYes(q) || IsNoMore(q)) return await StartCheckoutAsync(userId, state);
        if (IsBuyIntent(q))
        {
            var target = ResolveProducts(q, state.Focus, mentioned);
            if (target.Count > 1) return await AskWhichAsync(state, target);
            if (target.Count == 1)
            {
                var added = await AddToCartAsync(state, target[0], ParseQuantity(q) ?? 1, addMore: true);
                if (added.Error != null) return FlowReply.Say(added.Error);
                return FlowReply.Say($"{added.Note}\n{await CartSummaryAsync(state)}\nBạn cần thêm gì nữa không, hay mình lên đơn luôn nha?");
            }
        }
        return null; // câu hỏi khác: để bot tư vấn, giỏ vẫn giữ nguyên
    }

    private async Task<FlowReply?> AskSavedInfoAsync(ChatState state, string q, string raw, IReadOnlyList<int> mentioned)
    {
        var edit = await TryEditCartAsync(state, q, mentioned);
        if (edit != null) return await ReadBackOrEmptyAsync(state, edit);

        var info = CustomerInfoParser.Parse(raw);
        if (!info.IsEmpty)
        {
            Apply(state, info);
            state.Stage = ChatStage.CollectingInfo;
            return await NextInfoStepAsync(state, info);
        }

        if (IsChangeRequest(q) || IsNo(q))
        {
            var field = FieldMentioned(q);
            if (field != null) ClearField(state, field);
            else { state.Name = null; state.Phone = null; state.Address = null; }
            state.Stage = ChatStage.CollectingInfo;
            return FlowReply.Say(AskMissing(state, null));
        }
        if (IsYes(q) || IsCheckoutIntent(q) || ChatText.HasAny(q, "giao ve day", "nhu cu", "nhu lan truoc", "dia chi cu"))
        {
            state.Stage = ChatStage.Confirming;
            return FlowReply.Say(await ReadBackAsync(state));
        }
        return null;
    }

    private async Task<FlowReply?> CollectingAsync(ChatState state, string q, string raw, IReadOnlyList<int> mentioned)
    {
        var edit = await TryEditCartAsync(state, q, mentioned);
        if (edit != null)
        {
            if (state.Cart.Count == 0) { state.ClearCheckout(); return FlowReply.Say(edit + " Giỏ trong chat đang trống rồi nha."); }
            return FlowReply.Say($"{edit}\n{await CartSummaryAsync(state)}\n{AskMissing(state, null)}");
        }

        var info = CustomerInfoParser.Parse(raw);
        if (info.IsEmpty)
        {
            // Khách hỏi chuyện khác giữa chừng -> để bot trả lời, lần sau vẫn tiếp tục hỏi thông tin
            if (IsQuestion(q, raw) || mentioned.Count > 0) return null;
            return FlowReply.Say(AskMissing(state, null));
        }
        Apply(state, info);
        return await NextInfoStepAsync(state, info);
    }

    private async Task<FlowReply?> ConfirmingAsync(string userId, ChatState state, string q, string raw, IReadOnlyList<int> mentioned)
    {
        var edit = await TryEditCartAsync(state, q, mentioned);
        if (edit != null) return await ReadBackOrEmptyAsync(state, edit);

        if (IsBuyIntent(q) && !IsCheckoutIntent(q))
        {
            var target = ResolveProducts(q, new List<int>(), mentioned);
            if (target.Count == 1)
            {
                var added = await AddToCartAsync(state, target[0], ParseQuantity(q) ?? 1, addMore: true);
                if (added.Error != null) return FlowReply.Say(added.Error);
                return FlowReply.Say(added.Note + "\n" + await ReadBackAsync(state));
            }
        }

        var info = CustomerInfoParser.Parse(raw);
        if (!info.IsEmpty)
        {
            Apply(state, info);
            return await NextInfoStepAsync(state, info);
        }

        if (IsChangeRequest(q))
        {
            var field = FieldMentioned(q);
            if (field == null)
                return FlowReply.Say("Bạn muốn sửa gì nè: món hàng, họ tên, số điện thoại hay địa chỉ? Bạn gửi thông tin mới luôn cũng được nha.");
            ClearField(state, field);
            state.Stage = ChatStage.CollectingInfo;
            return FlowReply.Say(AskMissing(state, null));
        }

        if (IsYes(q) || IsCheckoutIntent(q)) return await PlaceOrderAsync(userId, state);
        if (IsNo(q))
            return FlowReply.Say("Dạ, bạn muốn sửa gì nè: món hàng, họ tên, số điện thoại hay địa chỉ? Không đặt nữa thì bạn nói \"hủy\" giúp mình nha.");
        return null;
    }

    // ===================== Lên đơn =====================

    private async Task<FlowReply> StartCheckoutAsync(string userId, ChatState state, string? lead = null)
    {
        if (state.Cart.Count == 0)
        {
            state.Stage = ChatStage.Browsing;
            return FlowReply.Say("Giỏ trong chat đang trống nè. Bạn muốn đặt món nào, gõ tên hoặc mã phụ tùng giúp mình nha.");
        }
        var prefix = string.IsNullOrEmpty(lead) ? "" : lead + "\n";

        if (state.HasAllInfo)
        {
            state.Stage = ChatStage.Confirming;
            return FlowReply.Say(prefix + await ReadBackAsync(state));
        }

        // Khách từng đặt hàng: đề nghị giao về thông tin lần trước
        var saved = await _orders.GetCustomerByUserAsync(userId);
        if (saved != null && CustomerInfoParser.IsPlausibleName(saved.Name)
            && CustomerInfoParser.NormalizePhone(saved.Phone) != null
            && CustomerInfoParser.IsDeliverableAddress(saved.Address))
        {
            state.Name = saved.Name;
            state.Phone = CustomerInfoParser.NormalizePhone(saved.Phone);
            state.Address = saved.Address;
            state.Email ??= CustomerInfoParser.IsValidEmail(saved.Email) ? saved.Email : null;
            state.Stage = ChatStage.AskSavedInfo;
            return FlowReply.Say(prefix + await CartSummaryAsync(state) +
                $"\nMình giao về thông tin lần trước nha bạn:\nNgười nhận: {state.Name} - {state.Phone}\nĐịa chỉ: {state.Address}\n" +
                "Bạn xem đúng không, cần đổi gì thì cứ gửi thông tin mới cho mình nha.");
        }

        state.Stage = ChatStage.CollectingInfo;
        return FlowReply.Say(prefix + await CartSummaryAsync(state) + "\n" + AskMissing(state, null));
    }

    private async Task<FlowReply> NextInfoStepAsync(ChatState state, ParsedCustomerInfo info)
    {
        if (info.Errors.Count == 0 && state.HasAllInfo)
        {
            state.Stage = ChatStage.Confirming;
            return FlowReply.Say(await ReadBackAsync(state));
        }
        state.Stage = ChatStage.CollectingInfo;
        return FlowReply.Say(AskMissing(state, info));
    }

    /// <summary>Hỏi tất cả mục còn thiếu trong một tin; mục nào sai thì nói rõ để khách gửi lại.</summary>
    private static string AskMissing(ChatState s, ParsedCustomerInfo? last)
    {
        var sb = new StringBuilder();
        if (last != null)
        {
            var got = new List<string>();
            if (last.Name != null) got.Add("tên");
            if (last.Phone != null) got.Add("số điện thoại");
            if (last.Address != null) got.Add("địa chỉ");
            if (got.Count > 0) sb.Append($"Mình ghi nhận {string.Join(", ", got)} rồi nha. ");
            foreach (var err in last.Errors.Values) sb.Append(err + ", bạn gửi lại giúp mình. ");
        }

        var missing = new List<string>();
        if (string.IsNullOrWhiteSpace(s.Name)) missing.Add("Họ tên:");
        if (string.IsNullOrWhiteSpace(s.Phone)) missing.Add("SĐT:");
        if (string.IsNullOrWhiteSpace(s.Address)) missing.Add("Địa chỉ (số nhà, đường, phường/xã, tỉnh/thành):");
        if (missing.Count == 0) return sb.ToString().Trim();

        if (missing.Count >= 2)
            sb.Append("Bạn gửi giúp mình thông tin nhận hàng theo mẫu này nha:\n" + string.Join("\n", missing));
        else if (missing[0].StartsWith("Họ"))
            sb.Append("Cho mình xin họ tên người nhận nha.");
        else if (missing[0].StartsWith("SĐT"))
            sb.Append("Cho mình xin số điện thoại người nhận nha.");
        else
            sb.Append("Cho mình xin địa chỉ nhận hàng (số nhà, đường, phường/xã, tỉnh/thành) nha.");
        return sb.ToString().Trim();
    }

    /// <summary>Đọc lại đơn: món, tạm tính (giá từ DB), người nhận, địa chỉ, cách thanh toán.</summary>
    private async Task<string> ReadBackAsync(ChatState s)
    {
        var sb = new StringBuilder("Mình đọc lại đơn nha:\n");
        sb.Append(await CartLinesAsync(s));
        sb.Append($"\nNgười nhận: {s.Name} - {s.Phone}\nĐịa chỉ: {s.Address}");
        if (!string.IsNullOrWhiteSpace(s.Email)) sb.Append($"\nEmail: {s.Email}");
        sb.Append("\nThanh toán khi nhận hàng (COD), phí ship cửa hàng báo khi gọi xác nhận.");
        sb.Append("\nBạn xem giúp mình, đúng thì mình lên đơn luôn nha, cần sửa gì cứ nói mình.");
        return sb.ToString();
    }

    private async Task<FlowReply> ReadBackOrEmptyAsync(ChatState state, string lead)
    {
        if (state.Cart.Count == 0)
        {
            state.ClearCheckout();
            return FlowReply.Say(lead + " Giỏ trong chat đang trống rồi, bạn cần tìm gì cứ nhắn mình nha.");
        }
        if (!state.HasAllInfo)
        {
            state.Stage = ChatStage.CollectingInfo;
            return FlowReply.Say($"{lead}\n{await CartSummaryAsync(state)}\n{AskMissing(state, null)}");
        }
        state.Stage = ChatStage.Confirming;
        return FlowReply.Say(lead + "\n" + await ReadBackAsync(state));
    }

    private async Task<FlowReply> PlaceOrderAsync(string userId, ChatState state)
    {
        var key = CartKey(state.Cart);

        // Đã tạo đơn y hệt trong 30 phút gần đây -> trả lại đơn cũ, không tạo trùng
        if (state.LastOrderId is int lastId && state.LastOrderKey == key
            && state.LastOrderAt is DateTime at && DateTime.Now - at < DuplicateWindow)
        {
            var exists = await _db.Orders.AsNoTracking()
                .AnyAsync(o => o.Id == lastId && o.Status != OrderStatus.Cancelled);
            if (exists)
            {
                state.ClearCheckout();
                return new FlowReply($"Đơn #{lastId} với các món này mình đã lên rồi nha bạn, không cần đặt lại đâu. " +
                                     "Bạn xem đơn ở mục \"Đơn hàng của tôi\" nha.", Array.Empty<int>(), lastId);
            }
        }

        var info = new CheckoutInfo
        {
            Name = state.Name!, Phone = state.Phone!, Address = state.Address!, Email = state.Email,
            Notes = "Đặt qua khung chat", Source = OrderSources.Chat
        };
        var (result, orderId) = await _orders.PlaceOrderAsync(userId, info, state.Cart.ToList());
        if (!result.Succeeded)
        {
            state.Stage = ChatStage.CartOpen;
            return FlowReply.Say($"Tiếc quá, mình chưa lên đơn được: {result.Message} Bạn đổi số lượng hoặc chọn món khác giúp mình nha.");
        }

        var total = await _db.Orders.AsNoTracking().Where(o => o.Id == orderId).Select(o => o.TotalAmount).FirstAsync();
        state.LastOrderId = orderId;
        state.LastOrderKey = key;
        state.LastOrderAt = DateTime.Now;
        state.ClearCheckout(); // giữ tên, SĐT, địa chỉ cho lần mua sau

        return new FlowReply(
            $"Mình lên đơn #{orderId} rồi nha! Tổng tiền hàng {ChatText.Money(total)}, thanh toán khi nhận hàng. " +
            $"Cửa hàng sẽ gọi số {info.Phone} để xác nhận và báo phí ship. " +
            "Bạn theo dõi đơn ở mục \"Đơn hàng của tôi\", hoặc hỏi mình \"đơn của mình tới đâu rồi\" cũng được nha.",
            Array.Empty<int>(), orderId);
    }

    // ===================== Giỏ trong chat =====================

    private sealed record AddResult(string? Note, string? Error);

    private async Task<AddResult> AddToCartAsync(ChatState state, int productId, int qty, bool addMore)
    {
        var p = await _db.Products.AsNoTracking().FirstOrDefaultAsync(x => x.Id == productId && x.IsActive);
        if (p == null) return new(null, "Món này hiện không còn bán nữa bạn ơi, bạn chọn món khác giúp mình nha.");
        if (p.Stock <= 0) return new(null, $"{p.Name} đang tạm hết hàng rồi bạn ơi. Bạn xem thử món khác, hoặc nhắn \"gặp nhân viên\" để đặt trước nha.");

        var line = state.Cart.FirstOrDefault(l => l.ProductId == productId);
        var wanted = Math.Min((addMore && line != null ? line.Quantity : 0) + qty, MaxQuantity);
        string? note = null;
        if (wanted > p.Stock)
        {
            note = $"{p.Name} chỉ còn {p.Stock} cái nên mình để {p.Stock} cái nha.";
            wanted = p.Stock;
        }
        if (line == null) state.Cart.Add(new CartLine { ProductId = productId, Quantity = wanted });
        else line.Quantity = wanted;

        return new(note ?? $"Mình thêm {qty} × {p.Name} vào đơn rồi nha.", null);
    }

    /// <summary>Bỏ món / đổi số lượng. Trả về câu báo lại nếu có sửa, null nếu tin này không phải sửa giỏ.</summary>
    private async Task<string?> TryEditCartAsync(ChatState state, string q, IReadOnlyList<int> mentioned)
    {
        if (state.Cart.Count == 0) return null;
        var remove = ChatText.HasAny(q, "xoa", "khong lay", "bo bot", "bo di", "bo ra", "bo cai", "bo mon", "bo mau", "bo san pham", "bo luon", "khong mua");
        var setQty = SetQuantityRegex().Match(q);
        if (!remove && !setQty.Success) return null;

        // Món nào: theo số thứ tự trong giỏ, theo tên khách gõ, hoặc giỏ chỉ có 1 món
        var cartIds = state.Cart.Select(l => l.ProductId).ToList();
        var target = ResolveProducts(q, cartIds, mentioned.Where(cartIds.Contains).ToList(), allowSingleFocus: true);
        if (target.Count != 1)
        {
            var list = await CartLinesAsync(state, numbered: true);
            return "Bạn muốn sửa món nào nè?\n" + list.TrimEnd() + "\nBạn nói số thứ tự giúp mình nha, vd \"bỏ món 2\".";
        }

        var line = state.Cart.First(l => l.ProductId == target[0]);
        var name = await _db.Products.Where(p => p.Id == line.ProductId).Select(p => p.Name).FirstAsync();
        if (remove)
        {
            state.Cart.Remove(line);
            return $"Mình bỏ {name} khỏi đơn rồi nha.";
        }

        var qty = int.Parse(setQty.Groups[2].Value);
        if (qty <= 0)
        {
            state.Cart.Remove(line);
            return $"Mình bỏ {name} khỏi đơn rồi nha.";
        }
        state.Cart.Remove(line);
        var added = await AddToCartAsync(state, target[0], qty, addMore: false);
        return added.Error ?? (added.Note!.StartsWith("Mình thêm") ? $"Mình đổi {name} thành {qty} cái rồi nha." : added.Note);
    }

    private async Task<string> CartSummaryAsync(ChatState s) => "Đơn của bạn:\n" + await CartLinesAsync(s);

    private async Task<string> CartLinesAsync(ChatState s, bool numbered = false)
    {
        var ids = s.Cart.Select(l => l.ProductId).ToList();
        var products = await _db.Products.AsNoTracking().Where(p => ids.Contains(p.Id)).ToDictionaryAsync(p => p.Id);
        var sb = new StringBuilder();
        decimal total = 0;
        var i = 1;
        foreach (var line in s.Cart)
        {
            if (!products.TryGetValue(line.ProductId, out var p)) continue;
            var amount = p.Price * line.Quantity;
            total += amount;
            sb.Append(numbered ? $"{i++}. " : "• ")
              .Append($"{line.Quantity} × {p.Name} ({p.PartNumber}): {ChatText.Money(amount)}\n");
        }
        if (!numbered) sb.Append($"Tạm tính: {ChatText.Money(total)}");
        return sb.ToString();
    }

    private async Task<FlowReply> AskWhichAsync(ChatState state, List<int> candidates)
    {
        var ids = candidates.Take(5).ToList();
        state.Focus = ids;
        var names = await _db.Products.AsNoTracking().Where(p => ids.Contains(p.Id)).ToDictionaryAsync(p => p.Id, p => p.Name);
        var list = string.Join("\n", ids.Select((id, i) => $"{i + 1}. {names.GetValueOrDefault(id)}"));
        return new FlowReply($"Bạn lấy mẫu nào nè?\n{list}\nBạn nói số thứ tự giúp mình nha, vd \"lấy cái 2\".", ids);
    }

    // ===================== Tra cứu đơn, ảnh =====================

    private async Task<FlowReply> LookupOrdersAsync(string userId, string q)
    {
        var orders = await _orders.GetByUserAsync(userId);
        if (orders.Count == 0)
            return FlowReply.Say("Bạn chưa có đơn nào hết nè. Muốn đặt thì bạn nhắn tên phụ tùng, mình tìm và lên đơn ngay trong chat cho bạn nha.");

        var idMatch = OrderIdRegex().Match(q);
        if (idMatch.Success && int.TryParse(idMatch.Groups[1].Value, out var id))
        {
            var order = orders.FirstOrDefault(o => o.Id == id);
            if (order == null) return FlowReply.Say($"Mình không thấy đơn #{id} trong tài khoản của bạn. Bạn kiểm tra lại mã đơn giúp mình nha.");
            return new FlowReply(DescribeOrder(order, detailed: true), Array.Empty<int>(), order.Id);
        }

        var sb = new StringBuilder(orders.Count == 1 ? "Đơn của bạn nè:\n" : "Các đơn gần đây của bạn nè:\n");
        foreach (var o in orders.Take(3)) sb.Append("• ").Append(DescribeOrder(o, detailed: false)).Append('\n');
        if (ChatText.HasAny(q, "huy"))
            sb.Append("Đơn còn \"Chờ xác nhận\" thì bạn tự hủy được ở mục \"Đơn hàng của tôi\" nha.");
        else
            sb.Append("Muốn xem chi tiết đơn nào thì bạn hỏi mình kèm mã đơn, vd \"đơn #" + orders[0].Id + "\" nha.");
        return new FlowReply(sb.ToString(), Array.Empty<int>(), orders[0].Id);
    }

    private static string DescribeOrder(Order o, bool detailed)
    {
        var status = StatusLabel(o.Status);
        var head = $"#{o.Id} đặt ngày {o.OrderDate:dd/MM}: {ChatText.Money(o.TotalAmount)}, {status}";
        if (!detailed) return head;

        var sb = new StringBuilder($"Đơn {head}.\n");
        foreach (var d in o.OrderDetails)
            sb.Append($"• {d.Quantity} × {d.Product?.Name}\n");
        sb.Append(o.Status switch
        {
            OrderStatus.Pending => "Cửa hàng sẽ sớm gọi xác nhận đơn cho bạn nha.",
            OrderStatus.Processing => "Cửa hàng đang chuẩn bị hàng, xong là giao cho bên vận chuyển liền.",
            OrderStatus.Shipped => "Đơn đang trên đường giao tới bạn nha.",
            OrderStatus.Delivered => "Đơn đã giao xong. Cảm ơn bạn đã mua hàng!",
            _ => "Đơn này đã hủy rồi nha."
        });
        return sb.ToString();
    }

    public static string StatusLabel(OrderStatus status) => status switch
    {
        OrderStatus.Pending => "chờ xác nhận",
        OrderStatus.Processing => "đang chuẩn bị",
        OrderStatus.Shipped => "đang giao",
        OrderStatus.Delivered => "đã giao",
        OrderStatus.Cancelled => "đã hủy",
        _ => status.ToString()
    };

    private async Task<FlowReply> PhotosAsync(ChatState state, string q, IReadOnlyList<int> mentioned)
    {
        var target = ResolveProducts(q, state.Focus, mentioned, allowSingleFocus: true);
        if (target.Count == 0) target = state.Focus.Take(3).ToList();
        if (target.Count == 0)
            return FlowReply.Say("Bạn muốn xem ảnh món nào nè? Bạn gõ tên hoặc mã phụ tùng giúp mình nha.");

        var ids = target.Take(3).ToList();
        var withImage = await _db.Products.AsNoTracking()
            .Where(p => ids.Contains(p.Id) && p.ImageUrl != null && p.ImageUrl != "")
            .Select(p => p.Id).ToListAsync();
        if (withImage.Count == 0)
            return new FlowReply("Món này chưa có ảnh trên web bạn ơi. Bạn cần ảnh thật thì nhắn \"gặp nhân viên\", nhân viên chụp gửi bạn nha.", ids);

        var text = withImage.Count == 1 ? "Ảnh sản phẩm nè bạn, bấm vào thẻ để xem rõ hơn nha." : "Ảnh các mẫu nè bạn, bấm vào thẻ để xem rõ hơn nha.";
        return new FlowReply(text, withImage);
    }

    // ===================== Hiểu ý khách =====================

    /// <summary>
    /// Khách đang nói tới sản phẩm nào: số thứ tự ("cái thứ 2"), "cái này", tên/mã khách gõ, hoặc món duy nhất đang bàn.
    /// </summary>
    private static List<int> ResolveProducts(string q, List<int> focus, IReadOnlyList<int> mentioned, bool allowSingleFocus = true)
    {
        var ord = OrdinalRegex().Match(q);
        if (ord.Success && focus.Count > 0)
        {
            var n = ord.Groups[1].Value switch
            {
                "dau" or "dau tien" or "1" or "mot" => 1,
                "2" or "hai" => 2, "3" or "ba" => 3, "4" or "bon" => 4, "5" or "nam" => 5,
                "cuoi" => focus.Count,
                var s => int.TryParse(s, out var x) ? x : 0
            };
            if (n >= 1 && n <= focus.Count) return new() { focus[n - 1] };
        }

        if (mentioned.Count == 1) return new() { mentioned[0] };
        var thisOne = ChatText.HasAny(q, "cai nay", "mon nay", "mau nay", "san pham nay", "loai nay", "con nay", "cai do", "mon do", "mau do");
        if (mentioned.Count > 1)
        {
            // Ưu tiên món đang bàn nếu nằm trong kết quả tìm
            var inFocus = mentioned.Where(focus.Contains).ToList();
            return inFocus.Count == 1 ? inFocus : mentioned.Take(5).ToList();
        }
        if (focus.Count == 1 && (allowSingleFocus || thisOne)) return new() { focus[0] };
        if (focus.Count > 1 && thisOne) return focus.Take(5).ToList();
        return new();
    }

    /// <summary>Số lượng khách muốn: "lấy 2 cái", "3 bộ", "mua hai cái".</summary>
    private static int? ParseQuantity(string q)
    {
        var withoutOrdinal = OrdinalRegex().Replace(q, " ");
        var m = QuantityRegex().Match(withoutOrdinal);
        if (!m.Success) return null;
        var v = m.Groups["n"].Value switch
        {
            "mot" => 1, "hai" => 2, "ba" => 3, "bon" => 4, "nam" => 5, "sau" => 6,
            var s => int.TryParse(s, out var x) ? x : 1
        };
        return v is >= 1 and <= MaxQuantity ? v : null;
    }

    private static string CartKey(IEnumerable<CartLine> cart) =>
        string.Join(",", cart.OrderBy(l => l.ProductId).Select(l => $"{l.ProductId}:{l.Quantity}"));

    private static bool IsHowTo(string q) =>
        ChatText.HasAny(q, "cach", "the nao", "nhu nao", "lam sao", "huong dan", "o dau", "bao gio", "khi nao", "duoc khong");

    public static bool IsBuyIntent(string q)
    {
        if (IsHowTo(q)) return false;
        return ChatText.HasAny(q, "lay", "chot", "len don", "dat hang", "dat mua", "dat luon", "mua luon", "lay luon", "order",
                   "them vao gio", "cho minh dat", "dat cai", "mua cai", "mua mon", "mua mau")
               || BuyNumberRegex().IsMatch(q);
    }

    public static bool IsCheckoutIntent(string q) =>
        !IsHowTo(q) && ChatText.HasAny(q, "chot", "chot don", "len don", "dat hang", "dat luon", "mua luon", "thanh toan", "xac nhan dat", "dat don");

    private static bool IsOrderLookup(string q)
    {
        if (IsCheckoutIntent(q) || ChatText.HasAny(q, "cach dat", "dat don")) return false;
        return ChatText.HasAny(q, "don hang cua", "don cua minh", "don cua toi", "don cua em", "kiem tra don", "tinh trang don",
                   "don toi", "don minh", "don em", "don den dau", "don toi dau", "don sao roi", "theo doi don", "tra cuu don",
                   "don da dat", "don hang da dat", "huy don", "giao toi dau", "hang toi dau", "don hang toi dau", "don hang sao roi",
                   "xem don", "don gan day")
               || OrderIdRegex().IsMatch(q);
    }

    private static bool IsPhotoRequest(string q) =>
        !ChatText.HasAny(q, "hinh nhu", "tim bang anh") && ChatText.HasAny(q, "xin anh", "xem anh", "gui anh", "co anh", "anh that", "anh san pham", "anh mau", "anh cai",
            "anh thuc te", "them anh", "hinh", "hinh anh", "xem hinh", "gui hinh", "cho xem anh", "anh di", "anh nao");

    private static readonly string[] YesWords =
    {
        "ok", "u", "co", "dung", "dung roi", "chuan", "chuan roi", "dong y", "duoc", "duoc roi", "vang", "da", "yes", "y",
        "chot", "chot don", "len don", "dat di", "xac nhan", "on", "on roi", "dung vay", "chinh xac", "phai", "lam di", "giao di"
    };

    private static readonly string[] Fillers =
    {
        "a", "nha", "nhe", "di", "luon", "roi", "shop", "ban", "minh", "em", "oi", "giup", "cho", "vay", "the", "ok", "nhe",
        "ad", "admin", "voi", "lun", "nhen", "ha", "ne", "do", "het", "thong tin", "len", "don", "dat", "hang"
    };

    private static bool IsYes(string q) => ChatText.IsOnly(q, YesWords, Fillers);

    private static bool IsNo(string q) => ChatText.IsOnly(q, new[] { "khong", "khong phai", "sai", "sai roi", "chua dung", "chua" }, Fillers);

    private static bool IsNoMore(string q) =>
        ChatText.HasAny(q, "du roi", "vay thoi", "the thoi", "nhieu do thoi", "khong can them", "khong them", "het roi")
        || IsNo(q);

    private static bool IsCancel(string q) =>
        (ChatText.HasAny(q, "huy", "huy don", "khong mua nua", "khong dat nua", "khong lay nua", "bo qua", "de sau", "thoi khong", "thoi khoi")
         || q == "thoi")
        && !ChatText.HasAny(q, "huy don cu", "don truoc");

    private static bool IsChangeRequest(string q) =>
        ChatText.HasAny(q, "doi", "sua", "thay doi", "nham", "khac", "cap nhat", "ghi lai", "sai");

    private static string? FieldMentioned(string q)
    {
        if (ChatText.HasAny(q, "dia chi", "noi nhan", "cho nhan")) return "address";
        if (ChatText.HasAny(q, "sdt", "so dien thoai", "dien thoai", "so dt", "so phone")) return "phone";
        if (ChatText.HasAny(q, "ten", "nguoi nhan")) return "name";
        if (ChatText.HasAny(q, "email", "mail")) return "email";
        return null;
    }

    private static void ClearField(ChatState s, string field)
    {
        switch (field)
        {
            case "name": s.Name = null; break;
            case "phone": s.Phone = null; break;
            case "address": s.Address = null; break;
            case "email": s.Email = null; break;
        }
    }

    private static bool IsQuestion(string q, string raw) =>
        raw.Contains('?') || ChatText.HasAny(q, "khong", "bao nhieu", "gi", "sao", "the nao", "nao", "may", "co", "bao lau", "ship");

    private static void Apply(ChatState s, ParsedCustomerInfo info)
    {
        // Tên đoán (vd khách gõ "LA" khi đang được hỏi địa chỉ) không ghi đè tên đã có -> coi là địa chỉ chưa đủ
        if (info.NameGuessed && !string.IsNullOrWhiteSpace(s.Name))
        {
            info.Name = null;
            info.NameGuessed = false;
            if (info.Phone == null && info.Address == null && info.Email == null && string.IsNullOrWhiteSpace(s.Address))
                info.Errors["address"] = "Địa chỉ cần có số nhà, tên đường, phường/xã và tỉnh/thành";
        }
        if (info.Name != null) s.Name = info.Name;
        if (info.Phone != null) s.Phone = info.Phone;
        if (info.Address != null) s.Address = info.Address;
        if (info.Email != null) s.Email = info.Email;
    }

    // "cái thứ 2", "mẫu 2", "món đầu tiên", "số 3", "cái cuối" (không nhận "2 cái" - đó là số lượng)
    [GeneratedRegex(@"\b(?:cai|mau|mon|loai|san pham|so)\s+(?:thu\s+)?(dau tien|dau|cuoi|\d|mot|hai|ba|bon|nam)\b")]
    private static partial Regex OrdinalRegex();

    // "2 cái", "lấy 3", "mua hai bộ"
    [GeneratedRegex(@"(?:(?<n>\d{1,3}|mot|hai|ba|bon|nam|sau)\s*(?:cai|bo|chai|hop|cap|lon|can|chiec|cuc|mon|thung|lit|san pham|goi|cuon|tam)\b)|(?:(?:lay|mua|dat|them)\s+(?:them\s+)?(?<n>\d{1,3})(?!\d))")]
    private static partial Regex QuantityRegex();

    // "mua 2", "đặt 3 cái"
    [GeneratedRegex(@"\b(?:mua|dat)\s+(?:them\s+)?\d{1,3}\b")]
    private static partial Regex BuyNumberRegex();

    // "đổi thành 3", "số lượng 2", "chỉ lấy 1", "giảm xuống 1"
    [GeneratedRegex(@"\b(thanh|so luong|chi lay|xuong|len|con lai)\s+(\d{1,3})\b")]
    private static partial Regex SetQuantityRegex();

    // "đơn #12", "đơn số 12", "mã đơn 12", "#12"
    [GeneratedRegex(@"(?:don(?: hang)?(?: so)?|ma don)\s*(\d{1,9})\b")]
    private static partial Regex OrderIdRegex();
}

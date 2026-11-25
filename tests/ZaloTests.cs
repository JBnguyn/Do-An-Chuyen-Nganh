using AutoPartsManagement.Data.Models;
using AutoPartsManagement.Services.Common;
using AutoPartsManagement.Services.Implementations;
using AutoPartsManagement.Services.Models;

namespace AutoPartsManagement.Tests;

public class ZaloTests
{
    private const string Secret = "bi-mat-cua-shop-123";

    private const string TextEvent = """
        {"event_name":"message.text.received","message":{"message_id":"2d758cb5e222177a4e35","date":1750316131602,
         "message_type":"CHAT_TEXT","from":{"id":"6ede9afa66b88fe6d6a9","display_name":"Ted","is_bot":false},
         "chat":{"id":"6ede9afa66b88fe6d6a9","chat_type":"PRIVATE"},"text":"má phanh vios bn tiền"}}
        """;

    [Fact(DisplayName = "Zalo: secret token đúng thì nhận")]
    public void Secret_Valid()
    {
        Assert.True(ZaloWebhook.VerifySecret(Secret, Secret));
    }

    [Fact(DisplayName = "Zalo: secret sai, thiếu, hoặc chưa cấu hình / quá ngắn thì từ chối")]
    public void Secret_Invalid()
    {
        Assert.False(ZaloWebhook.VerifySecret(null, Secret));
        Assert.False(ZaloWebhook.VerifySecret("", Secret));
        Assert.False(ZaloWebhook.VerifySecret("sai-roi-12345", Secret));
        Assert.False(ZaloWebhook.VerifySecret("", ""));
        Assert.False(ZaloWebhook.VerifySecret("ngan", "ngan")); // dưới 8 ký tự Zalo không chấp nhận
    }

    [Fact(DisplayName = "Zalo: đọc tin chữ của khách (chat.id, tên, nội dung)")]
    public void Parse_Text()
    {
        var e = ZaloWebhook.Parse(TextEvent);

        Assert.NotNull(e);
        Assert.Equal("message.text.received", e.EventName);
        Assert.Equal("6ede9afa66b88fe6d6a9", e.ChatId);
        Assert.Equal("Ted", e.DisplayName);
        Assert.Equal("má phanh vios bn tiền", e.Text);
        Assert.Equal("2d758cb5e222177a4e35", e.MessageId);
        Assert.Null(e.ImageUrl);
    }

    [Fact(DisplayName = "Zalo: đọc tin ảnh lấy photo_url và chú thích")]
    public void Parse_Image()
    {
        var body = """
            {"event_name":"message.image.received","message":{"message_id":"m-2","date":1,"message_type":"CHAT_PHOTO",
             "from":{"id":"42","display_name":"An","is_bot":false},"chat":{"id":"42","chat_type":"PRIVATE"},
             "photo_url":"https://example.com/photo.jpg","caption":"cái này"}}
            """;

        var e = ZaloWebhook.Parse(body);

        Assert.NotNull(e);
        Assert.Equal("https://example.com/photo.jpg", e.ImageUrl);
        Assert.Equal("cái này", e.Text);
    }

    [Fact(DisplayName = "Zalo: kết quả getUpdates (bọc trong ok/result) cũng đọc được")]
    public void Parse_GetUpdatesWrapper()
    {
        var e = ZaloWebhook.Parse("""{"ok":true,"result":""" + TextEvent + "}");

        Assert.NotNull(e);
        Assert.Equal("6ede9afa66b88fe6d6a9", e.ChatId);
    }

    [Theory(DisplayName = "Zalo: bỏ qua tin trong nhóm, tin của bot, sự kiện lạ, JSON hỏng")]
    [InlineData("""{"event_name":"message.text.received","message":{"message_id":"g","from":{"id":"1","is_bot":false},"chat":{"id":"g1","chat_type":"GROUP"},"text":"hi"}}""")]
    [InlineData("""{"event_name":"message.text.received","message":{"message_id":"b","from":{"id":"1","is_bot":true},"chat":{"id":"1","chat_type":"PRIVATE"},"text":"hi"}}""")]
    [InlineData("""{"event_name":"message.text.received","message":{"message_id":"x","text":"thiếu chat"}}""")]
    [InlineData("""{"event_name":"something.else"}""")]
    [InlineData("không phải json")]
    public void Parse_Ignored(string body)
    {
        Assert.Null(ZaloWebhook.Parse(body));
    }

    [Fact(DisplayName = "Zalo: sticker vẫn nhận nhưng không có chữ / ảnh")]
    public void Parse_Sticker()
    {
        var e = ZaloWebhook.Parse("""{"event_name":"message.sticker.received","message":{"message_id":"s","from":{"id":"42"},"chat":{"id":"42","chat_type":"PRIVATE"},"sticker":"abc","sticker_url":"https://x/s.png"}}""");

        Assert.NotNull(e);
        Assert.Null(e.Text);
        Assert.Null(e.ImageUrl);
    }

    [Fact(DisplayName = "Zalo: mã khách zalo:{id} đổi qua lại được")]
    public void Ids_RoundTrip()
    {
        Assert.Equal("zalo:42", ZaloIds.ToUserId("42"));
        Assert.Equal("42", ZaloIds.FromUserId("zalo:42"));
        Assert.Null(ZaloIds.FromUserId("b6f1c2d0-aspnet-user"));
        Assert.Null(ZaloIds.FromUserId("zalo:"));
        Assert.Null(ZaloIds.FromUserId(null));
    }

    [Fact(DisplayName = "Zalo: tin có sản phẩm thành danh sách đánh số, kèm giá, tồn kho, không kèm link")]
    public void Format_WithProducts()
    {
        var products = new List<ChatProduct>
        {
            new(1, "Má phanh trước", "BRK-01", 500_000m, 5, null),
            new(2, "Dầu động cơ", "OIL-01", 300_000m, 0, null)
        };

        var text = ZaloText.Format("Mình tìm được **2** sản phẩm:", products);

        Assert.StartsWith("Mình tìm được 2 sản phẩm:", text);
        Assert.Contains("1. Má phanh trước (BRK-01)", text);
        Assert.Contains("500.000đ · còn 5", text);
        Assert.Contains("2. Dầu động cơ (OIL-01)", text);
        Assert.Contains("hết hàng", text);
        Assert.DoesNotContain("http", text);
    }

    [Fact(DisplayName = "Zalo: tin dài bị cắt còn 2000 ký tự")]
    public void Format_NoLink_Truncate()
    {
        var text = ZaloText.Format("xin chào", new List<ChatProduct> { new(1, "A", "A1", 1m, 1, null) });
        Assert.DoesNotContain("http", text);

        var longText = ZaloText.Format(new string('a', 3000), Array.Empty<ChatProduct>());
        Assert.Equal(ZaloText.MaxLength, longText.Length);
    }

    [Fact(DisplayName = "Zalo ảnh: sản phẩm có ảnh gửi thành ảnh, còn lại liệt kê bằng chữ, số thứ tự giữ nguyên")]
    public void Plan_PhotosAndText()
    {
        var products = new List<ChatProduct>
        {
            new(1, "Má phanh", "BRK-01", 500_000m, 5, "/uploads/products/brk.jpg"),
            new(2, "Lọc gió", "AIR-01", 150_000m, 3, null),
            new(3, "Bugi", "SPK-01", 90_000m, 0, "https://cdn.test/spk.png")
        };

        var plan = ZaloText.Plan("Mình tìm được mấy món này:", products);

        Assert.Equal(2, plan.Photos.Count);
        Assert.Equal("/uploads/products/brk.jpg", plan.Photos[0].LocalPath); // ảnh của web: tải file lên Zalo
        Assert.Null(plan.Photos[0].Url);
        Assert.StartsWith("1. Má phanh (BRK-01)", plan.Photos[0].Caption);
        Assert.Equal("https://cdn.test/spk.png", plan.Photos[1].Url);         // ảnh web khác: đưa link
        Assert.Null(plan.Photos[1].LocalPath);
        Assert.StartsWith("3. Bugi", plan.Photos[1].Caption);
        Assert.Contains("hết hàng", plan.Photos[1].Caption);

        Assert.StartsWith("Mình tìm được mấy món này:", plan.Text);
        Assert.Contains("2. Lọc gió (AIR-01)", plan.Text);
        Assert.DoesNotContain("Má phanh", plan.Text);
    }

    [Fact(DisplayName = "Zalo ảnh: tối đa 4 ảnh, phần dư liệt kê bằng chữ")]
    public void Plan_MaxPhotos()
    {
        var products = Enumerable.Range(1, 6)
            .Select(i => new ChatProduct(i, $"SP {i}", $"P{i}", 1000m, 1, $"/uploads/p{i}.jpg"))
            .ToList();

        var plan = ZaloText.Plan("", products);

        Assert.Equal(ZaloText.MaxPhotos, plan.Photos.Count);
        Assert.Contains("5. SP 5", plan.Text);
        Assert.Contains("6. SP 6", plan.Text);
    }

    [Theory(DisplayName = "Zalo ảnh: chỉ lấy link Zalo tải được")]
    [InlineData("/uploads/a.jpg", "https://shop.test", "https://shop.test/uploads/a.jpg")]
    [InlineData("https://cdn.test/a.webp", null, "https://cdn.test/a.webp")]
    [InlineData("/uploads/a.jpg", null, null)]          // không có địa chỉ công khai
    [InlineData("http://cdn.test/a.jpg", "https://shop.test", null)] // không phải https
    [InlineData("/uploads/a.gif", "https://shop.test", null)]  // Zalo không nhận GIF
    [InlineData("//evil.test/a.jpg", "https://shop.test", null)]
    [InlineData(null, "https://shop.test", null)]
    public void PhotoUrl_Rules(string? image, string? baseUrl, string? expected)
    {
        Assert.Equal(expected, ZaloText.PhotoUrl(image, baseUrl));
    }

    [Theory(DisplayName = "Zalo ảnh: chỉ tải lên file ảnh JPG/PNG/WEBP trong /uploads")]
    [InlineData("/uploads/products/a.png", "/uploads/products/a.png")]
    [InlineData("/uploads/products/a.JPG?v=2", "/uploads/products/a.JPG")]
    [InlineData("/uploads/products/a.gif", null)]
    [InlineData("/uploads/../appsettings.json", null)]
    [InlineData("/css/site.png", null)]
    [InlineData("https://cdn.test/a.png", null)]
    [InlineData(null, null)]
    public void LocalImagePath_Rules(string? image, string? expected)
    {
        Assert.Equal(expected, ZaloText.LocalImagePath(image));
    }

    [Fact(DisplayName = "Zalo ảnh: ảnh upload gửi bằng file, không cần địa chỉ công khai")]
    public void Plan_LocalWithoutBaseUrl()
    {
        var plan = ZaloText.Plan("x", new List<ChatProduct> { new(1, "A", "A1", 1m, 1, "/uploads/a.webp") });

        Assert.Equal("/uploads/a.webp", Assert.Single(plan.Photos).LocalPath);
    }

    [Theory(DisplayName = "Zalo: link nút Chat qua Zalo chỉ nhận link https của Zalo")]
    [InlineData("https://zalo.me/123456789", true)]
    [InlineData("https://bot.zaloplatforms.com/abc", true)]
    [InlineData("  https://zalo.me/abc  ", true)]
    [InlineData("http://zalo.me/abc", false)]
    [InlineData("https://zalo.me.evil.test/abc", false)]
    [InlineData("https://evilzalo.me/abc", false)]
    [InlineData("javascript:alert(1)", false)]
    [InlineData("", false)]
    [InlineData(null, false)]
    public void ChatLink_Rules(string? link, bool ok)
    {
        Assert.Equal(ok, ZaloIds.IsValidChatLink(link));
    }

    private static ZaloIncoming Msg(string? text, string? image = null, string id = "x") =>
        new("message.text.received", "42", "An", text, image, id);

    [Fact(DisplayName = "Zalo gom tin: các tin chữ liên tiếp gộp thành một lượt")]
    public void Batch_MergesTexts()
    {
        var merged = ZaloBatch.Merge(new[] { Msg("má phanh", id: "1"), Msg("vios", id: "2"), Msg("bn tiền", id: "3") });

        var turn = Assert.Single(merged);
        Assert.Equal("má phanh\nvios\nbn tiền", turn.Text);
        Assert.Equal("3", turn.MessageId);
    }

    [Fact(DisplayName = "Zalo gom tin: ảnh là lượt riêng, giữ đúng thứ tự")]
    public void Batch_ImagesSeparate()
    {
        var merged = ZaloBatch.Merge(new[]
        {
            Msg("cho hỏi"), Msg("cái này", "https://x/1.jpg"), Msg("còn không"), Msg("giá sao")
        });

        Assert.Equal(3, merged.Count);
        Assert.Equal("cho hỏi", merged[0].Text);
        Assert.Equal("https://x/1.jpg", merged[1].ImageUrl);
        Assert.Equal("còn không\ngiá sao", merged[2].Text);
    }

    [Fact(DisplayName = "Zalo gom tin: sticker bị bỏ nếu có chữ, toàn sticker thì giữ một tin")]
    public void Batch_Stickers()
    {
        Assert.Equal("hello", Assert.Single(ZaloBatch.Merge(new[] { Msg(null), Msg("hello") })).Text);
        Assert.Null(Assert.Single(ZaloBatch.Merge(new[] { Msg(null, id: "a"), Msg(null, id: "b") })).Text);
    }

    [Fact(DisplayName = "Zalo gom tin: chờ 2,5 giây sau tin cuối nhưng không quá 8 giây từ tin đầu")]
    public void Batch_DueAt()
    {
        var t0 = new DateTime(2026, 1, 1, 8, 0, 0);

        Assert.Equal(t0.AddSeconds(3.5), ZaloBatch.DueAt(t0, t0.AddSeconds(1)));
        Assert.Equal(t0.AddSeconds(8), ZaloBatch.DueAt(t0, t0.AddSeconds(7)));
    }

    [Fact(DisplayName = "Zalo: chỉ gửi tin của bot và nhân viên")]
    public void ShouldSend_OnlyBotAndStaff()
    {
        Assert.True(ZaloText.ShouldSend(ChatSender.Bot));
        Assert.True(ZaloText.ShouldSend(ChatSender.Staff));
        Assert.False(ZaloText.ShouldSend(ChatSender.Customer));
        Assert.False(ZaloText.ShouldSend(ChatSender.System));
    }

    [Fact(DisplayName = "Zalo: hội thoại tạo từ Zalo được ghi kênh Zalo, đổi tên được")]
    public async Task Conversation_ChannelAndRename()
    {
        var t = new TestDb();
        var service = new ConversationService(t.NewContext());

        var conv = await service.GetOrCreateAsync(ZaloIds.ToUserId("42"), "Zalo · 42", ChatChannel.Zalo);
        await service.RenameCustomerAsync(conv.Id, "Zalo · Nguyễn An");
        var again = await new ConversationService(t.NewContext()).GetOrCreateAsync(ZaloIds.ToUserId("42"), null);

        Assert.Equal(conv.Id, again.Id);
        Assert.Equal(ChatChannel.Zalo, again.Channel);
        Assert.Equal("Zalo · Nguyễn An", again.CustomerName);

        var web = await service.GetOrCreateAsync("web-user", "a@b.c");
        Assert.Equal(ChatChannel.Web, web.Channel);
    }
}

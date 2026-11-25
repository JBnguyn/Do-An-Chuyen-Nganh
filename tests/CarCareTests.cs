using AutoPartsManagement.Data.Models;
using AutoPartsManagement.Services.Common;
using AutoPartsManagement.Services.Implementations;
using AutoPartsManagement.Services.Models;

namespace AutoPartsManagement.Tests;

/// <summary>Bot đoán bệnh xe theo triệu chứng (ý tưởng 4).</summary>
public class CarDiagnosisTests
{
    private static DiagnosisResult? Diagnose(string text) => CarDiagnosis.Diagnose(ChatText.Normalize(text));

    [Theory(DisplayName = "Chẩn đoán: tả triệu chứng thì ra đúng bệnh")]
    [InlineData("phanh kêu ken két mỗi lần đạp", "phanh-keu")]
    [InlineData("đạp phanh bị lún sâu, phanh không ăn", "phanh-lun")]
    [InlineData("xe khó nổ vào buổi sáng", "kho-no")]
    [InlineData("máy nóng quá, kim nhiệt lên cao", "qua-nhiet")]
    [InlineData("đèn báo dầu bật sáng", "den-dau")]
    [InlineData("chạy nhanh trên 80 thì xe rung vô lăng", "rung-toc-do")]
    [InlineData("đi qua ổ gà nghe lộp cộp", "keu-o-ga")]
    [InlineData("điều hòa không mát", "dieu-hoa")]
    [InlineData("dạo này xe hao xăng quá", "hao-xang")]
    [InlineData("đèn đầu bị yếu", "den-yeu")]          // "đèn đầu" không bị nhầm thành "đèn dầu"
    [InlineData("đánh lái hết cỡ nghe kêu tạch tạch", "keu-danh-lai")]
    public void Diagnose_Symptoms(string text, string expectedKey)
    {
        Assert.Equal(expectedKey, Diagnose(text)?.Symptom?.Key);
    }

    [Theory(DisplayName = "Chẩn đoán: hỏi mua hàng thì không chẩn đoán")]
    [InlineData("má phanh sau vios giá bao nhiêu")]
    [InlineData("cho mình xem bugi denso")]
    [InlineData("lấy 2 hộp dầu động cơ")]
    [InlineData("chào shop")]
    [InlineData("")]
    public void Diagnose_NotSymptom(string text)
    {
        Assert.Null(Diagnose(text));
    }

    [Fact(DisplayName = "Chẩn đoán: tả chung chung thì hỏi lại, khách trả lời thì ra bệnh")]
    public void Clarify_ThenAnswer()
    {
        var first = Diagnose("xe mình có tiếng kêu lạ");
        Assert.NotNull(first?.Ask);
        Assert.Null(first!.Symptom);

        var ask = first.Ask!;
        Assert.Equal("keu-o-ga", CarDiagnosis.Answer(ask, ChatText.Normalize("lúc qua ổ gà"))?.Key);
        Assert.Equal("phanh-keu", CarDiagnosis.Answer(ask, ChatText.Normalize("khi đạp phanh"))?.Key);
        Assert.Equal("keu-danh-lai", CarDiagnosis.Answer(ask, ChatText.Normalize("lúc đánh lái"))?.Key);
        Assert.Null(CarDiagnosis.Answer(ask, ChatText.Normalize("cảm ơn shop")));
    }

    [Fact(DisplayName = "Chẩn đoán: nguy hiểm thì khuyên dừng xe và mời gặp nhân viên")]
    public void Describe_Danger()
    {
        var s = CarDiagnosis.Find("phanh-lun")!;

        var text = CarDiagnosis.Describe(s, emoji: false, vehicleName: "Toyota Vios 2019");

        Assert.StartsWith("NGUY HIỂM", text);
        Assert.Contains("Toyota Vios 2019", text);
        Assert.Contains("1. Thiếu dầu phanh", text);
        Assert.Contains("gặp nhân viên", text);
        Assert.Contains("tham khảo", text);
        Assert.DoesNotContain("🔴", text);
        Assert.StartsWith("🔴", CarDiagnosis.Describe(s, emoji: true));
    }

    [Fact(DisplayName = "Chẩn đoán: bảng triệu chứng hợp lệ (mã không trùng, câu hỏi lại trỏ đúng)")]
    public void Table_IsConsistent()
    {
        Assert.Equal(CarDiagnosis.Symptoms.Count, CarDiagnosis.Symptoms.Select(s => s.Key).Distinct().Count());
        foreach (var s in CarDiagnosis.Symptoms)
        {
            Assert.NotEmpty(s.Triggers);
            Assert.NotEmpty(s.Causes);
            Assert.NotEmpty(s.PartKeywords);
        }
        foreach (var c in CarDiagnosis.Clarifications)
        foreach (var (_, key) in c.Options)
            Assert.NotNull(CarDiagnosis.Find(key));
    }
}

/// <summary>Bot Zalo tự nhắc bảo dưỡng (ý tưởng 1).</summary>
public class ZaloCareTests
{
    [Theory(DisplayName = "Nhắc bảo dưỡng: đọc số km khách nhắn")]
    [InlineData("xe chạy 52000 km rồi", 52000)]
    [InlineData("52.000km", 52000)]
    [InlineData("52 000 km", 52000)]
    [InlineData("52,000 km", 52000)]
    [InlineData("52,5k km", 52500)]
    [InlineData("được 52 nghìn km", 52000)]
    [InlineData("45000 cây số", 45000)]
    public void ParseKm(string text, int expected)
    {
        Assert.Equal(expected, MaintenanceReminderText.ParseKm(text));
    }

    [Theory(DisplayName = "Nhắc bảo dưỡng: không nhầm giá tiền / số lượng thành số km")]
    [InlineData("giá 52000 hả")]
    [InlineData("lấy 2 cái")]
    [InlineData("xe đời 2019")]
    [InlineData("")]
    public void ParseKm_NotKm(string text)
    {
        Assert.Null(MaintenanceReminderText.ParseKm(text));
    }

    [Theory(DisplayName = "Nhắc bảo dưỡng: hiểu câu báo đã thay")]
    [InlineData("thay rồi nha", true)]
    [InlineData("mình đã thay xong", true)]
    [InlineData("làm rồi em", true)]
    [InlineData("thay dầu bao nhiêu tiền", false)]
    public void IsDoneReply(string text, bool expected)
    {
        Assert.Equal(expected, MaintenanceReminderText.IsDoneReply(ChatText.Normalize(text)));
    }

    [Theory(DisplayName = "Nhắc bảo dưỡng: đọc mã liên kết 6 số")]
    [InlineData("123456", "123456")]
    [InlineData("mã 123 456", "123456")]
    [InlineData("0912345678", null)]
    [InlineData("12345", null)]
    [InlineData("má phanh vios giá bao nhiêu vậy shop ơi 123456", null)]
    public void ReadLinkCode(string text, string? expected)
    {
        Assert.Equal(expected, ZaloCare.ReadLinkCode(text));
    }

    [Fact(DisplayName = "Nhắc bảo dưỡng: chỉ nhắc khi còn khoảng 1 tuần, mỗi lần tới hạn nhắc 1 lần, thay xong thì lần sau nhắc tiếp")]
    public void ShouldRemind_Rules()
    {
        var now = new DateTime(2026, 12, 1, 9, 0, 0);
        var none = Array.Empty<DateTime>();

        Assert.False(ZaloCare.ShouldRemind(none, null, now.AddDays(20), now));   // còn xa -> chưa nhắc
        Assert.True(ZaloCare.ShouldRemind(none, null, now.AddDays(7), now));     // còn 7 ngày -> nhắc
        Assert.True(ZaloCare.ShouldRemind(none, null, now.AddDays(-3), now));    // quá hạn mà chưa nhắc -> nhắc 1 lần
        Assert.False(ZaloCare.ShouldRemind(none, null, null, now));              // không tính được ngày tới hạn

        // Đã nhắc cho lần tới hạn này rồi -> không nhắc nữa (không nhắn mỗi ngày)
        Assert.False(ZaloCare.ShouldRemind(new[] { now.AddDays(-1) }, null, now.AddDays(6), now));
        Assert.False(ZaloCare.ShouldRemind(new[] { now.AddDays(-30) }, null, now.AddDays(-10), now));
        // Lần nhắc trước là của lần tới hạn cũ (trước lần thay gần nhất) -> lần tới hạn mới nhắc tiếp
        Assert.True(ZaloCare.ShouldRemind(new[] { now.AddDays(-200) }, now.AddDays(-150), now.AddDays(5), now));
    }

    [Fact(DisplayName = "Nhắc bảo dưỡng: ước tính ngày tới hạn theo số km xe chạy mỗi ngày")]
    public void EstimateDueDate()
    {
        var today = new DateTime(2026, 12, 1);
        // Xe chạy 50.000 -> 53.000 km trong 100 ngày = 30 km/ngày; còn 300 km nữa tới mốc 53.300 -> 10 ngày
        var v = new UserVehicle { CurrentKm = 53_000, KmUpdatedAt = today };
        var s = new MaintenanceStatus { LastKm = 50_000, LastDate = today.AddDays(-100), NextKm = 53_300, RemainingKm = 300 };

        Assert.Equal(30, ZaloCare.KmPerDay(v, s), 3);
        Assert.Equal(today.AddDays(10), ZaloCare.EstimateDueDate(v, s));

        // Chưa đủ dữ liệu -> mặc định 40 km/ngày: còn 400 km -> 10 ngày
        var fresh = new MaintenanceStatus { NextKm = 53_400, RemainingKm = 400 };
        Assert.Equal(today.AddDays(10), ZaloCare.EstimateDueDate(v, fresh));

        // Hạng mục theo tháng tới hạn sớm hơn theo km -> lấy ngày sớm hơn
        var byMonth = new MaintenanceStatus { NextKm = 60_000, RemainingKm = 7_000, NextDate = today.AddDays(5) };
        Assert.Equal(today.AddDays(5), ZaloCare.EstimateDueDate(v, byMonth));

        // Đã quá mốc km -> tới hạn từ ngày cập nhật km
        var overdue = new MaintenanceStatus { NextKm = 52_000, RemainingKm = -1_000 };
        Assert.Equal(today, ZaloCare.EstimateDueDate(v, overdue));
    }

    [Fact(DisplayName = "Nhắc bảo dưỡng: mỗi xe tối đa 1 tin mỗi tuần")]
    public void VehicleQuiet()
    {
        var now = new DateTime(2026, 12, 1, 9, 0, 0);
        Assert.True(ZaloCare.VehicleRecentlyReminded(new[] { now.AddDays(-2) }, now));
        Assert.False(ZaloCare.VehicleRecentlyReminded(new[] { now.AddDays(-8) }, now));
        Assert.False(ZaloCare.VehicleRecentlyReminded(Array.Empty<DateTime>(), now));
    }

    [Fact(DisplayName = "Nhắc bảo dưỡng: chỉ gửi trong khung 9:00 - 20:00")]
    public void SendWindow()
    {
        Assert.False(ZaloCare.InSendWindow(new DateTime(2026, 12, 1, 8, 59, 0)));
        Assert.True(ZaloCare.InSendWindow(new DateTime(2026, 12, 1, 9, 0, 0)));
        Assert.False(ZaloCare.InSendWindow(new DateTime(2026, 12, 1, 20, 0, 0)));
    }

    private static async Task<(TestDb Db, int VehicleId)> SetupOverdueAsync()
    {
        var t = new TestDb();
        using var db = t.NewContext();
        var v = new UserVehicle { UserId = "u1", Make = "Toyota", CarModel = "Vios", Year = 2019, CurrentKm = 52_000 };
        v.Records.Add(new MaintenanceRecord { ItemKey = "dau-may", LastKm = 40_000, LastDate = DateTime.Today.AddMonths(-2) });
        db.UserVehicles.Add(v);
        await db.SaveChangesAsync();
        await new ZaloCareService(t.NewContext(), new MaintenanceService(t.NewContext())).LinkAsync("u1", "chat-1", "An");
        return (t, v.Id);
    }

    [Fact(DisplayName = "Nhắc bảo dưỡng: xe quá hạn thay dầu thì được nhắc, kèm phụ tùng gợi ý")]
    public async Task Plan_FindsOverdue()
    {
        var (t, vehicleId) = await SetupOverdueAsync();
        var care = new ZaloCareService(t.NewContext(), new MaintenanceService(t.NewContext()));

        var plans = await care.PlanRemindersAsync(DateTime.Now);

        var plan = Assert.Single(plans);
        Assert.Equal("chat-1", plan.Link.ChatId);
        Assert.Equal(vehicleId, plan.Vehicle.Id);
        Assert.Equal("dau-may", plan.Items[0].Status.Item.Key);
        Assert.Contains(plan.Suggestions, p => p.Id == TestDb.OilVios); // dầu ghi đúng "Vios" được gợi ý

        var text = MaintenanceReminderText.Build(plan.Vehicle, plan.Items, plan.Suggestions.Count > 0, DateTime.Now);
        Assert.Contains("Toyota Vios 2019", text);
        Assert.Contains("Thay dầu động cơ", text);
        Assert.Contains("đã tới hạn", text);
        Assert.Contains("thay rồi", text);
        Assert.Contains("lấy cái thứ 1", text);
    }

    [Fact(DisplayName = "Nhắc bảo dưỡng: còn xa thì chưa nhắc, còn khoảng 1 tuần thì nhắc, kèm ngày dự kiến")]
    public async Task Plan_OneWeekBefore()
    {
        var t = new TestDb();
        using (var db = t.NewContext())
        {
            // Thay dầu ở 45.000 km cách đây 100 ngày, nay 49.500 km -> 45 km/ngày; mốc 50.000 còn 500 km -> ~12 ngày
            var v = new UserVehicle { UserId = "u1", Make = "Toyota", CarModel = "Vios", CurrentKm = 49_500, KmUpdatedAt = DateTime.Now };
            v.Records.Add(new MaintenanceRecord { ItemKey = "dau-may", LastKm = 45_000, LastDate = DateTime.Today.AddDays(-100) });
            db.UserVehicles.Add(v);
            await db.SaveChangesAsync();
        }
        var care = new ZaloCareService(t.NewContext(), new MaintenanceService(t.NewContext()));
        await care.LinkAsync("u1", "chat-1", "An");

        Assert.Empty(await care.PlanRemindersAsync(DateTime.Now));                 // còn ~12 ngày -> chưa nhắc
        var plan = Assert.Single(await care.PlanRemindersAsync(DateTime.Now.AddDays(6))); // còn ~6 ngày -> nhắc
        Assert.Equal("dau-may", plan.Items[0].Status.Item.Key);

        var text = MaintenanceReminderText.Build(plan.Vehicle, plan.Items, true, DateTime.Now.AddDays(6));
        Assert.Contains("ngày nữa là xe Toyota Vios tới lịch bảo dưỡng", text);
        Assert.Contains("dự kiến khoảng ngày", text);
    }

    [Fact(DisplayName = "Nhắc bảo dưỡng: mỗi lần tới hạn chỉ nhắc một lần (không nhắn mỗi ngày), bỏ qua được để demo")]
    public async Task Plan_OncePerDue()
    {
        var (t, vehicleId) = await SetupOverdueAsync();
        var care = new ZaloCareService(t.NewContext(), new MaintenanceService(t.NewContext()));
        var plan = (await care.PlanRemindersAsync(DateTime.Now)).Single();

        await care.RecordReminderAsync(vehicleId, plan.Items.Select(i => i.Status.Item.Key), "chat-1", sent: true, error: null);

        var again = new ZaloCareService(t.NewContext(), new MaintenanceService(t.NewContext()));
        Assert.Empty(await again.PlanRemindersAsync(DateTime.Now));               // hôm sau không nhắn lại
        Assert.Empty(await again.PlanRemindersAsync(DateTime.Now.AddDays(10)));   // khách chưa thay cũng không nhắn dồn
        Assert.Single(await again.PlanRemindersAsync(DateTime.Now, ignoreCooldown: true));
    }

    [Fact(DisplayName = "Liên kết Zalo: một tài khoản một Zalo, liên kết lại thì thay cái cũ")]
    public async Task Link_ReplacesOld()
    {
        var t = new TestDb();
        var care = new ZaloCareService(t.NewContext(), new MaintenanceService(t.NewContext()));

        await care.LinkAsync("u1", "chat-1", "An");
        await care.LinkAsync("u1", "chat-2", "An mới");
        await care.LinkAsync("u2", "chat-2", "Bình");   // Zalo chat-2 chuyển sang tài khoản u2

        Assert.Null(await care.GetLinkByUserAsync("u1"));
        Assert.Equal("u2", (await care.GetLinkByChatAsync("chat-2"))?.UserId);
        Assert.Equal(1, await care.CountLinksAsync());

        await care.UnlinkAsync("u2");
        Assert.Equal(0, await care.CountLinksAsync());
    }
}

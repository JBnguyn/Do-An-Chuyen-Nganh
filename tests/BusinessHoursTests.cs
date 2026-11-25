using AutoPartsManagement.Data.Models;
using AutoPartsManagement.Services.Common;
using AutoPartsManagement.Services.Implementations;

namespace AutoPartsManagement.Tests;

public class BusinessHoursTests
{
    // 01/12/2025 là Thứ 2
    private static DateTime Mon(int h, int m = 0) => new(2025, 12, 1, h, m, 0);

    private static BotSetting Shop(string open = "08:00", string close = "17:30", string days = "1,2,3,4,5,6") => new()
    {
        OpenTime = TimeOnly.Parse(open),
        CloseTime = TimeOnly.Parse(close),
        WorkDays = days,
        WorkingHours = BusinessHours.Describe(TimeOnly.Parse(open), TimeOnly.Parse(close), days)
    };

    [Theory(DisplayName = "Giờ làm việc: trong / ngoài giờ")]
    [InlineData(8, 0, true)]
    [InlineData(12, 0, true)]
    [InlineData(17, 29, true)]
    [InlineData(17, 30, false)]
    [InlineData(7, 59, false)]
    [InlineData(22, 0, false)]
    public void IsOpen_Weekday(int h, int m, bool expected)
    {
        Assert.Equal(expected, BusinessHours.IsOpen(Shop(), Mon(h, m)));
    }

    [Fact(DisplayName = "Giờ làm việc: Chủ nhật nghỉ")]
    public void IsOpen_Sunday()
    {
        Assert.False(BusinessHours.IsOpen(Shop(), Mon(10).AddDays(6)));
    }

    [Fact(DisplayName = "Giờ làm việc: ca qua đêm 20:00 - 02:00")]
    public void IsOpen_Overnight()
    {
        var s = Shop("20:00", "02:00", "1");
        Assert.True(BusinessHours.IsOpen(s, Mon(21)));
        Assert.True(BusinessHours.IsOpen(s, Mon(1).AddDays(1)));   // 1h sáng Thứ 3 vẫn thuộc ca Thứ 2
        Assert.False(BusinessHours.IsOpen(s, Mon(1)));             // 1h sáng Thứ 2 thuộc ca Chủ nhật (nghỉ)
        Assert.False(BusinessHours.IsOpen(s, Mon(12)));
    }

    [Fact(DisplayName = "Giờ làm việc: mở lại lúc nào")]
    public void NextOpen()
    {
        var s = Shop();
        Assert.Equal(Mon(8), BusinessHours.NextOpen(s, Mon(6)));                  // sáng sớm -> 8h hôm nay
        Assert.Equal(Mon(8).AddDays(1), BusinessHours.NextOpen(s, Mon(19)));      // tối Thứ 2 -> 8h Thứ 3
        Assert.Equal(Mon(8).AddDays(7), BusinessHours.NextOpen(s, Mon(19).AddDays(5))); // tối Thứ 7 -> 8h Thứ 2 tuần sau
        Assert.Null(BusinessHours.NextOpen(Shop(days: ""), Mon(19)));
    }

    [Theory(DisplayName = "Giờ làm việc: câu chữ gộp ngày liền nhau")]
    [InlineData("1,2,3,4,5,6", "8:00 - 17:30, Thứ 2 - Thứ 7")]
    [InlineData("0,1,2,3,4,5,6", "8:00 - 17:30, tất cả các ngày")]
    [InlineData("1,3,5", "8:00 - 17:30, Thứ 2, Thứ 4, Thứ 6")]
    [InlineData("1,2,3,6,0", "8:00 - 17:30, Thứ 2 - Thứ 4, Thứ 7, Chủ nhật")]
    public void Describe(string days, string expected)
    {
        Assert.Equal(expected, BusinessHours.Describe(new TimeOnly(8, 0), new TimeOnly(17, 30), days));
    }

    [Fact(DisplayName = "Giờ làm việc: nói giờ mở cửa lại kiểu người")]
    public void NextOpenText()
    {
        Assert.Equal("8:00 sáng nay", BusinessHours.NextOpenText(Mon(8), Mon(6)));
        Assert.Equal("8:00 sáng mai", BusinessHours.NextOpenText(Mon(8).AddDays(1), Mon(19)));
        Assert.Equal("8:00 sáng Thứ 2 (08/12)", BusinessHours.NextOpenText(Mon(8).AddDays(7), Mon(19).AddDays(5)));
        Assert.Equal("13:30 trưa mai", BusinessHours.NextOpenText(Mon(13, 30).AddDays(1), Mon(19)));
    }

    [Fact(DisplayName = "Giờ làm việc: câu báo ngoài giờ thay đúng chỗ trống")]
    public void AfterHoursText()
    {
        var s = Shop();
        s.AfterHoursMessage = "Hết giờ rồi ({gio_lam_viec}), mở lại {mo_cua_lai}.";

        Assert.Equal("Hết giờ rồi (8:00 - 17:30, Thứ 2 - Thứ 7), mở lại 8:00 sáng mai.", BusinessHours.AfterHoursText(s, Mon(19)));

        s.AfterHoursMessage = null; // để trống -> câu mặc định
        Assert.Contains("hết giờ làm việc của nhân viên", BusinessHours.AfterHoursText(s, Mon(19)));
        Assert.Contains("8:00 sáng mai", BusinessHours.AfterHoursText(s, Mon(19)));
    }

    [Fact(DisplayName = "Giờ làm việc: đọc / ghi danh sách ngày, bỏ giá trị hỏng")]
    public void ParseAndFormatDays()
    {
        var days = BusinessHours.ParseDays("6, 0,abc,9,1");
        Assert.Equal(new[] { DayOfWeek.Sunday, DayOfWeek.Monday, DayOfWeek.Saturday }.ToHashSet(), days);
        Assert.Equal("1,6,0", BusinessHours.FormatDays(days)); // thứ tự Thứ 2 -> Chủ nhật
    }

    [Fact(DisplayName = "Cấu hình bot: lưu giờ làm việc thì tự ghép câu chữ")]
    public async Task Save_ComposesWorkingHours()
    {
        var t = new TestDb();
        var input = new BotSetting
        {
            BotName = "Bot", BotPronoun = "mình", CustomerPronoun = "bạn",
            OpenTime = new TimeOnly(7, 30), CloseTime = new TimeOnly(18, 0), WorkDays = "0,1,2,3,4,5,6",
            AfterHoursNotice = false, AfterHoursMessage = "  "
        };

        await new BotSettingService(t.NewContext()).SaveAsync(input);

        var s = await new BotSettingService(t.NewContext()).GetAsync();
        Assert.Equal("7:30 - 18:00, tất cả các ngày", s.WorkingHours);
        Assert.False(s.AfterHoursNotice);
        Assert.Equal(BotSetting.DefaultAfterHoursMessage, s.AfterHoursMessage);
    }

    [Fact(DisplayName = "Ngoài giờ cần nhân viên: ghi vào Hộp thư nhưng bot vẫn trả lời")]
    public async Task RequestStaffLater_KeepsBotMode()
    {
        var t = new TestDb();
        var service = new ConversationService(t.NewContext());
        var conv = await service.GetOrCreateAsync("u1", "Khách A");

        await service.RequestStaffLaterAsync(conv.Id, "Khách muốn gặp nhân viên");
        await service.RequestStaffLaterAsync(conv.Id, "Khách muốn gặp nhân viên");

        var after = await new ConversationService(t.NewContext()).GetAsync(conv.Id);
        Assert.Equal(ChatMode.Bot, after!.Mode);
        Assert.True(after.NeedsAttention);
        Assert.Contains("ngoài giờ", after.HandoffReason);
        using var db = t.NewContext();
        Assert.Single(db.Notifications); // báo Admin một lần
    }
}

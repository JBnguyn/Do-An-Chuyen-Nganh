using AutoPartsManagement.Data.Models;
using AutoPartsManagement.Services.Common;
using AutoPartsManagement.Services.Implementations;
using Microsoft.AspNetCore.Identity;

namespace AutoPartsManagement.Tests;

/// <summary>Admin liên kết Zalo thay khách ở Hộp thư (khách không phải tự nhắn mã).</summary>
public class ZaloAdminLinkTests
{
    private static async Task<TestDb> SeedAsync()
    {
        var t = new TestDb();
        using var db = t.NewContext();
        db.Users.AddRange(
            new IdentityUser { Id = "u1", UserName = "an", Email = "an@mail.vn" },
            new IdentityUser { Id = "u2", UserName = "binh", PhoneNumber = "0911222333" },
            new IdentityUser { Id = "admin", UserName = "admin" });
        db.Roles.Add(new IdentityRole { Id = "r-admin", Name = "Admin", NormalizedName = "ADMIN" });
        db.UserRoles.Add(new IdentityUserRole<string> { UserId = "admin", RoleId = "r-admin" });
        db.Customers.Add(new Customer { Name = "Nguyễn An", Phone = "0900000001", UserId = "u1" });
        db.UserVehicles.Add(new UserVehicle { UserId = "u1", Make = "Toyota", CarModel = "Vios", CurrentKm = 50_000 });
        await db.SaveChangesAsync();
        return t;
    }

    private static ZaloCareService Care(TestDb t) => new(t.NewContext(), new MaintenanceService(t.NewContext()));

    [Fact(DisplayName = "Admin liên kết Zalo: nối chat với tài khoản khách")]
    public async Task AdminLink_Links()
    {
        var t = await SeedAsync();

        var result = await Care(t).AdminLinkAsync("u1", "chat-1", "An Nguyễn");

        Assert.True(result.Succeeded);
        var link = await Care(t).GetLinkByChatAsync("chat-1");
        Assert.Equal("u1", link?.UserId);
        Assert.Equal("An Nguyễn", link?.ZaloName);
    }

    [Fact(DisplayName = "Admin liên kết Zalo: không cho nối với tài khoản Admin hay tài khoản không có")]
    public async Task AdminLink_RejectsAdminAndUnknown()
    {
        var t = await SeedAsync();

        Assert.False((await Care(t).AdminLinkAsync("admin", "chat-1", null)).Succeeded);
        Assert.False((await Care(t).AdminLinkAsync("khong-co", "chat-1", null)).Succeeded);
        Assert.False((await Care(t).AdminLinkAsync("u1", "", null)).Succeeded);
        Assert.Null(await Care(t).GetLinkByChatAsync("chat-1"));
    }

    [Fact(DisplayName = "Admin liên kết Zalo: liên kết mới thay liên kết cũ của cả tài khoản và Zalo")]
    public async Task AdminLink_ReplacesOldLinks()
    {
        var t = await SeedAsync();
        await Care(t).AdminLinkAsync("u1", "chat-old", null);

        await Care(t).AdminLinkAsync("u1", "chat-new", null);   // tài khoản đổi sang Zalo khác
        await Care(t).AdminLinkAsync("u2", "chat-new", null);   // Zalo đó chuyển sang tài khoản khác

        Assert.Null(await Care(t).GetLinkByChatAsync("chat-old"));
        Assert.Null(await Care(t).GetLinkByUserAsync("u1"));
        Assert.Equal("u2", (await Care(t).GetLinkByChatAsync("chat-new"))?.UserId);
        Assert.Equal(1, await Care(t).CountLinksAsync());
    }

    [Fact(DisplayName = "Admin hủy liên kết Zalo")]
    public async Task UnlinkChat()
    {
        var t = await SeedAsync();
        await Care(t).AdminLinkAsync("u1", "chat-1", null);

        Assert.True((await Care(t).UnlinkChatAsync("chat-1")).Succeeded);
        Assert.Null(await Care(t).GetLinkByChatAsync("chat-1"));
        Assert.False((await Care(t).UnlinkChatAsync("chat-1")).Succeeded);   // không còn gì để hủy
    }

    [Theory(DisplayName = "Tìm tài khoản để liên kết: theo tên đăng nhập, email, SĐT, tên nhận hàng; không hiện Admin")]
    [InlineData(null, new[] { "an", "binh" })]
    [InlineData("an@mail", new[] { "an" })]
    [InlineData("0911", new[] { "binh" })]
    [InlineData("Nguyễn An", new[] { "an" })]
    [InlineData("0900000001", new[] { "an" })]
    [InlineData("admin", new string[0])]
    public async Task SearchAccounts(string? term, string[] expected)
    {
        var t = await SeedAsync();

        var found = await Care(t).SearchAccountsAsync(term);

        Assert.Equal(expected, found.Select(a => a.UserName).ToArray());
    }

    [Fact(DisplayName = "Tìm tài khoản để liên kết: kèm số xe và Zalo đang nối")]
    public async Task SearchAccounts_Details()
    {
        var t = await SeedAsync();
        await Care(t).AdminLinkAsync("u1", "chat-1", "An Zalo");

        var an = (await Care(t).SearchAccountsAsync("an")).Single(a => a.UserId == "u1");

        Assert.Equal(1, an.Vehicles);
        Assert.Equal("Nguyễn An", an.CustomerName);
        Assert.Equal("An Zalo", an.LinkedZaloName);
    }

    [Fact(DisplayName = "Tin báo đã liên kết: nhân viên liên kết thay thì nói rõ, kèm tên xe")]
    public void LinkedMessage()
    {
        var vios = new UserVehicle { Make = "Toyota", CarModel = "Vios" };

        var byStaff = ZaloCare.LinkedMessage(new[] { vios }, byStaff: true);
        Assert.StartsWith("Cửa hàng đã liên kết", byStaff);
        Assert.Contains("Toyota Vios", byStaff);

        Assert.Contains("Xe của tôi", ZaloCare.LinkedMessage(Array.Empty<UserVehicle>(), byStaff: false));
    }
}

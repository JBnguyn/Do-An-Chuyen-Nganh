using AutoPartsManagement.Data.Models;
using AutoPartsManagement.Data.Models.Enums;
using AutoPartsManagement.Services.Implementations;

namespace AutoPartsManagement.Tests;

public class UserAccountServiceTests
{
    private static async Task<TestDb> SeedAsync()
    {
        var t = new TestDb();
        using var db = t.NewContext();
        var customer = new Customer { Name = "Nguyễn An", Phone = "0900000001", UserId = "u1" };
        customer.Orders.Add(new Order { OrderDate = DateTime.Now, Status = OrderStatus.Delivered, TotalAmount = 500_000m });
        customer.Orders.Add(new Order { OrderDate = DateTime.Now, Status = OrderStatus.Cancelled, TotalAmount = 300_000m });
        db.Customers.Add(customer);

        var vehicle = new UserVehicle { UserId = "u1", Make = "Toyota", CarModel = "Vios", CurrentKm = 50_000 };
        vehicle.Records.Add(new MaintenanceRecord { ItemKey = "dau-may", LastKm = 45_000 });
        db.UserVehicles.Add(vehicle);
        db.ChatConversations.Add(new ChatConversation { UserId = "u1", CustomerName = "u1" });
        db.ZaloAccountLinks.Add(new ZaloAccountLink { UserId = "u1", ChatId = "chat-1" });

        db.UserVehicles.Add(new UserVehicle { UserId = "u2", Make = "Kia", CarModel = "Morning", CurrentKm = 10_000 });
        await db.SaveChangesAsync();
        return t;
    }

    [Fact(DisplayName = "Quản lý tài khoản: thống kê đơn, tiền đã mua (bỏ đơn hủy), xe, Zalo")]
    public async Task Activity()
    {
        var t = await SeedAsync();

        var a = await new UserAccountService(t.NewContext()).GetActivityAsync(new[] { "u1", "u2", "u3" });

        Assert.Equal(2, a["u1"].Orders);
        Assert.Equal(500_000m, a["u1"].TotalSpent);
        Assert.Equal(1, a["u1"].Vehicles);
        Assert.True(a["u1"].ZaloLinked);
        Assert.Equal("Nguyễn An", a["u1"].CustomerName);
        Assert.Equal(1, a["u2"].Vehicles);
        Assert.False(a["u2"].ZaloLinked);
        Assert.Equal(0, a["u3"].Orders);
    }

    [Fact(DisplayName = "Quản lý tài khoản: xóa tài khoản thì xóa xe, hội thoại, liên kết Zalo nhưng giữ đơn hàng")]
    public async Task DeleteData_KeepsOrders()
    {
        var t = await SeedAsync();

        var summary = await new UserAccountService(t.NewContext()).DeleteUserDataAsync("u1");

        Assert.Equal(2, summary.OrdersKept);
        Assert.Equal(1, summary.VehiclesDeleted);
        Assert.Equal(1, summary.ConversationsDeleted);
        Assert.True(summary.ZaloUnlinked);

        using var db = t.NewContext();
        Assert.Equal(2, db.Orders.Count());                                  // đơn hàng còn nguyên
        Assert.Null(db.Customers.Single().UserId);                           // chỉ bỏ gắn với tài khoản
        Assert.Equal("u2", db.UserVehicles.Single().UserId);                 // xe của người khác không bị đụng
        Assert.Empty(db.ChatConversations);
        Assert.Empty(db.ZaloAccountLinks);
    }
}

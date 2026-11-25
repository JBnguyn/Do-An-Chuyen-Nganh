using System.ComponentModel.DataAnnotations;
using AutoPartsManagement.Data.Models.Enums;

namespace AutoPartsManagement.Data.Models;

/// <summary>
/// Đơn hàng bán
/// </summary>
public class Order
{
    public int Id { get; set; }

    [Required(ErrorMessage = "Vui lòng chọn khách hàng")]
    public int CustomerId { get; set; }

    [Required]
    public DateTime OrderDate { get; set; } = DateTime.Now;

    [Required(ErrorMessage = "Tổng tiền là bắt buộc")]
    public decimal TotalAmount { get; set; }

    public OrderStatus Status { get; set; } = OrderStatus.Pending;

    [StringLength(500)]
    public string? Notes { get; set; }

    public DateTime CreatedAt { get; set; } = DateTime.Now;

    /// <summary>Nơi khách đặt: "web" (trang Đặt hàng) hoặc "chat" (đặt trong khung chat), xem <see cref="OrderSources"/>.</summary>
    [StringLength(20)]
    public string Source { get; set; } = OrderSources.Web;

    // Navigation properties
    public virtual Customer? Customer { get; set; }
    public virtual ICollection<OrderDetail> OrderDetails { get; set; } = new List<OrderDetail>();
}

public static class OrderSources
{
    public const string Web = "web";
    public const string Chat = "chat";
}

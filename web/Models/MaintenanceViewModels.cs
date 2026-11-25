using AutoPartsManagement.Data.Models;
using AutoPartsManagement.Services.Models;

namespace AutoPartsManagement.Web.Models;

public class MaintenanceIndexViewModel
{
    public List<UserVehicle> Vehicles { get; set; } = new();
    public VehicleMaintenanceSummary? Summary { get; set; }

    /// <summary>Form thêm xe mới.</summary>
    public UserVehicle NewVehicle { get; set; } = new();

    // ===== Nhắc bảo dưỡng qua Zalo =====
    /// <summary>Cửa hàng đã kết nối bot Zalo (chưa thì ẩn phần liên kết).</summary>
    public bool ZaloBotConnected { get; set; }
    public ZaloAccountLink? ZaloLink { get; set; }
    /// <summary>Link mở chat với bot (nút "Mở Zalo").</summary>
    public string? ZaloChatLink { get; set; }
    /// <summary>Mã liên kết vừa tạo (hiện một lần sau khi bấm "Lấy mã").</summary>
    public string? LinkCode { get; set; }
    public DateTime? LinkCodeExpires { get; set; }
}

using System.ComponentModel.DataAnnotations;

namespace AutoPartsManagement.Data.Models;

/// <summary>
/// Một lần bot Zalo tự nhắn nhắc khách bảo dưỡng một hạng mục của xe.
/// Dùng để không nhắc trùng (cách nhau ít nhất vài ngày, tối đa vài lần) và để Admin xem lịch sử.
/// </summary>
public class MaintenanceReminder
{
    public int Id { get; set; }

    public int UserVehicleId { get; set; }

    /// <summary>Hạng mục bảo dưỡng (xem MaintenanceSchedule), vd "dau-may".</summary>
    [Required, StringLength(50)]
    public string ItemKey { get; set; } = string.Empty;

    /// <summary>chat_id Zalo đã nhận tin.</summary>
    [Required, StringLength(100)]
    public string ChatId { get; set; } = string.Empty;

    /// <summary>Gửi được sang Zalo không (false = Zalo báo lỗi, xem Error).</summary>
    public bool Sent { get; set; }

    [StringLength(500)]
    public string? Error { get; set; }

    public DateTime SentAt { get; set; } = DateTime.Now;

    public virtual UserVehicle? UserVehicle { get; set; }
}

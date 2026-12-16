namespace BlueMoonApartementManagementConsole.Models.Enums;

/// <summary>Trạng thái một ô trên lưới bãi gửi xe (PBI-039). Lưu dạng chuỗi trong DB, có check constraint.</summary>
public enum ParkingSlotStatus
{
    /// <summary>Ô không dùng để gửi xe (lối đi, cột...).</summary>
    Trong,

    /// <summary>Chỗ gửi xe, chưa gán cho hộ nào.</summary>
    ChoGuiXe,

    /// <summary>Chỗ gửi xe đã gán cho một hộ.</summary>
    DaGanHo
}

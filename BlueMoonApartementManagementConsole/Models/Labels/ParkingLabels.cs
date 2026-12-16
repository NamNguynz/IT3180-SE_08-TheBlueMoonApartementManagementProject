namespace BlueMoonApartementManagementConsole.Models;

/// <summary>
/// Nhãn tiếng Việt của trạng thái ô gửi xe, dùng cho chú thích lưới và thông báo.
/// Thêm giá trị mới vào ParkingSlotStatus thì thêm nhãn ở đây; test ParkingLabelsTests báo lỗi nếu quên.
/// </summary>
public static class ParkingLabels
{
    public static IReadOnlyList<(ParkingSlotStatus Status, string Label)> All { get; } =
    [
        (ParkingSlotStatus.Trong, "Ô trống"),
        (ParkingSlotStatus.ChoGuiXe, "Chỗ gửi xe"),
        (ParkingSlotStatus.DaGanHo, "Đã gán hộ")
    ];

    /// <summary>Trả nhãn tiếng Việt, fallback sang tên enum nếu có giá trị mới chưa kịp thêm nhãn.</summary>
    public static string LabelOf(ParkingSlotStatus status) =>
        All.FirstOrDefault(x => x.Status == status).Label ?? status.ToString();
}

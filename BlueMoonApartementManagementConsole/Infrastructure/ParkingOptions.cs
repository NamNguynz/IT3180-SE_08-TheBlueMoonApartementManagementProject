namespace BlueMoonApartementManagementConsole.Infrastructure;

/// <summary>
/// Cấu hình gửi xe. Đổi bằng biến môi trường/biến cấu hình Parking__MaxSlotsPerResident
/// (appsettings: "Parking": { "MaxSlotsPerResident": 3 }).
/// </summary>
public sealed class ParkingOptions
{
    public const string SectionName = "Parking";

    /// <summary>Số chỗ đỗ tối đa một nhân khẩu được tự đăng ký. Mặc định 3.</summary>
    public int MaxSlotsPerResident { get; set; } = 3;
}

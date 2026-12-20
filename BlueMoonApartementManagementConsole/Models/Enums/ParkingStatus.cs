namespace BlueMoonApartementManagementConsole.Models.Enums;

/// <summary>Kết quả thao tác của module gửi xe (PBI-039); controller đổi sang mã HTTP.</summary>
public enum ParkingStatus
{
    Success,
    NotFound,
    Conflict,
    Invalid,

    /// <summary>Hộ đã đủ số xe được gửi theo quy tắc (n − 1).</summary>
    LimitExceeded
}

namespace BlueMoonApartementManagementConsole.Infrastructure.Validation;

/// <summary>Quy tắc số xe được gửi của một hộ (PBI-039, G6-1, G6-10, G6-11, G6-16).</summary>
public static class ParkingRules
{
    /// <summary>
    /// Mỗi hộ tối đa (n − 1) xe, n là số nhân khẩu đang cư trú (mọi người trừ "đã chuyển đi", tính cả tạm trú, tạm vắng).
    /// Tính mọi loại xe đang gửi, kể cả xe đạp. Hộ 0 hoặc 1 người không gửi được xe.
    /// </summary>
    public static int VehicleLimit(int memberCount) => Math.Max(0, memberCount - 1);
}

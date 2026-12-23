using BlueMoonApartementManagementConsole.Models.DTOs;

namespace BlueMoonApartementManagementConsole.Services;

/// <summary>
/// Cư dân tự chọn chỗ gửi xe (PBI-039): xem lưới chỗ, đăng ký xe vào chỗ trống và tự hủy.
/// Mỗi nhân khẩu tối đa một số chỗ (mặc định 3, cấu hình Parking:MaxSlotsPerResident);
/// phí vẫn ghi cho hộ nơi nhân khẩu ở, không phải theo căn hộ sở hữu.
/// </summary>
public interface IResidentParkingService
{
    /// <summary>Dữ liệu trang gửi xe của tài khoản đang đăng nhập; null nếu chưa liên kết nhân khẩu.</summary>
    Task<ResidentParkingResponse?> GetMyParkingAsync(int userId, CancellationToken ct = default);

    Task<ParkingOperationResult<ResidentParkingVehicleResponse>> RegisterAsync(
        int userId, string actorName, RegisterResidentVehicleRequest request, CancellationToken ct = default);

    Task<ParkingOperationResult<ResidentParkingVehicleResponse>> CancelAsync(
        int userId, string actorName, int vehicleId, CancellationToken ct = default);
}

using BlueMoonApartementManagementConsole.Models.DTOs;

namespace BlueMoonApartementManagementConsole.Services;

/// <summary>Cổng cư dân xem dịch vụ của hộ mình (G6-5): xe đang gửi, phí gửi xe, chỉ số điện nước. Chỉ đọc.</summary>
public interface IResidentServicesService
{
    /// <summary>Null khi tài khoản chưa liên kết với hộ nào.</summary>
    Task<ResidentServicesResponse?> GetMyServicesAsync(int userId, CancellationToken ct = default);
}

using BlueMoonApartementManagementConsole.Models.DTOs;
using BlueMoonApartementManagementConsole.Repositories;

namespace BlueMoonApartementManagementConsole.Services;

/// <summary>
/// Dịch vụ của chính hộ gắn với tài khoản đang đăng nhập (G6-5). Chỉ đọc kho của module Gửi xe, Điện nước (RX1);
/// không nhận mã hộ từ ngoài nên cư dân không xem được hộ khác. Thao tác đọc nên không ghi nhật ký.
/// </summary>
public sealed class ResidentServicesService(
    IResidentPortalRepository portal,
    IParkingRepository parking,
    IUtilityRepository utilities) : IResidentServicesService
{
    public async Task<ResidentServicesResponse?> GetMyServicesAsync(int userId, CancellationToken ct = default)
    {
        var householdId = await portal.GetHouseholdIdByUserIdAsync(userId, ct);
        if (householdId is null)
            return null;

        var vehicles = await parking.GetVehiclesAsync(householdId.Value, null, ct);
        var receivables = await portal.GetReceivablesByHouseholdAsync(householdId.Value, ct);
        var usages = await utilities.GetUsagesOfHouseholdAsync(householdId.Value, ct);
        return ResidentServiceView.Build(vehicles, receivables, usages);
    }
}

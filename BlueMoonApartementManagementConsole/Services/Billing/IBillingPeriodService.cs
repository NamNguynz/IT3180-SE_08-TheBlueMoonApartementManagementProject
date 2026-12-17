using BlueMoonApartementManagementConsole.Models;
using BlueMoonApartementManagementConsole.Models.DTOs;
using BlueMoonApartementManagementConsole.Models.Entities;
using BlueMoonApartementManagementConsole.Repositories;

namespace BlueMoonApartementManagementConsole.Services;

public interface IBillingPeriodService
{
    Task<IReadOnlyList<BillingPeriodSummaryResponse>> GetAllAsync(CancellationToken ct = default);
    Task<BillingPeriodResponse?> GetByIdAsync(int id, CancellationToken ct = default);
    Task<FeeItemOperationResult<BillingPeriodResponse>> CreateAsync(
        int actorId, string actorName, CreateBillingPeriodRequest request, CancellationToken ct = default);

    /// <summary>
    /// Bổ sung hộ nhập chỉ số muộn vào các khoản điện, nước của kỳ thu hộ đã lập (G6-15): chỉ hộ chưa có dòng,
    /// dùng giá đã chụp của khoản; không còn hộ nào để bổ sung thì từ chối.
    /// </summary>
    Task<FeeItemOperationResult<BillingPeriodResponse>> SupplementAsync(
        int actorId, string actorName, int id, CancellationToken ct = default);

    /// <summary>Các hộ để chọn trong pop-up của khoản thu chỉ định hộ, xếp theo mã căn.</summary>
    Task<IReadOnlyList<HouseholdOptionResponse>> GetHouseholdOptionsAsync(CancellationToken ct = default);

    /// <summary>
    /// Tính thử số phải thu của một hộ cho một khoản thu vào một ngày (mặc định hôm nay), không lưu gì (PBI-015).
    /// Cùng các bước kiểm, công thức, chế độ đơn giá và cơ sở tính với bảng kê.
    /// </summary>
    Task<FeeItemOperationResult<FeeCalculationResponse>> CalculateAsync(
        int feeItemId, int householdId, DateOnly? date, RateMode mode, CancellationToken ct = default);
}

using System.Linq.Expressions;
using BlueMoonApartementManagementConsole.Data;
using BlueMoonApartementManagementConsole.Models.Entities;
using Microsoft.EntityFrameworkCore;

namespace BlueMoonApartementManagementConsole.Repositories;

public interface IBillingPeriodRepository
{
    Task<List<BillingPeriodSummaryRow>> GetSummariesAsync(CancellationToken ct = default);

    /// <summary>Kỳ thu của một tháng, dùng để bổ sung khoản thu thay vì lập kỳ trùng tháng.</summary>
    Task<BillingPeriodEntity?> GetByMonthAsync(int year, int month, CancellationToken ct = default);

    /// <summary>Kỳ thu kèm khoản thu, đơn giá đã dùng và các dòng phải thu (có hộ, căn hộ).</summary>
    Task<BillingPeriodEntity?> GetDetailAsync(int id, CancellationToken ct = default);

    Task<List<FeeItemEntity>> GetFeeItemsAsync(IReadOnlyCollection<int> ids, CancellationToken ct = default);
    Task<List<BilledFeeItemRow>> GetBilledItemsAsync(IReadOnlyCollection<int> feeItemIds, CancellationToken ct = default);
    Task<List<HouseholdBillingBasis>> GetHouseholdBasesAsync(CancellationToken ct = default);
    Task<HouseholdBillingBasis?> GetHouseholdBasisAsync(int householdId, CancellationToken ct = default);

    /// <summary>Hộ kèm Id và mã căn hộ, cho ô chọn hộ và căn hộ.</summary>
    Task<List<HouseholdOptionRow>> GetHouseholdOptionsAsync(CancellationToken ct = default);

    /// <summary>Số xe đang gửi theo (hộ, loại xe) của các loại xe đã cho; lọc theo một hộ nếu có. Chỉ đọc.</summary>
    Task<List<VehicleCountRow>> GetVehicleCountsAsync(
        IReadOnlyCollection<int> vehicleTypeIds, int? householdId = null, CancellationToken ct = default);

    /// <summary>Loại xe đang có xe gửi nhưng chưa có khoản thu, để báo phần chưa tính được phí. Chỉ đọc.</summary>
    Task<List<UnpricedVehicleTypeRow>> GetVehicleTypesWithoutFeeItemAsync(CancellationToken ct = default);
    Task AddAsync(BillingPeriodEntity period, CancellationToken ct = default);
    Task SaveChangesAsync(CancellationToken ct = default);
}

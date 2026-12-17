using System.Linq.Expressions;
using BlueMoonApartementManagementConsole.Data;
using BlueMoonApartementManagementConsole.Models.Entities;
using Microsoft.EntityFrameworkCore;

namespace BlueMoonApartementManagementConsole.Repositories;

/// <summary>Số liệu tổng của một kỳ thu, tính trong CSDL để danh sách kỳ không phải tải từng dòng phải thu.</summary>
public sealed record BillingPeriodSummaryRow(
    int Id, int Year, int Month, BillingPeriodKind Kind, DateOnly ChargeDate, DateOnly DueDate,
    int ItemCount, int HouseholdCount, decimal TotalAmount, string CreatedBy, DateTimeOffset CreatedAt);

/// <summary>Khoản thu đã nằm trong một kỳ nào đó, dùng để chặn thu trùng theo chu kỳ.</summary>
public sealed record BilledFeeItemRow(int FeeItemId, int BillingPeriodId, int Year, int Month);

/// <summary>
/// Cơ sở tính của một hộ tại thời điểm tính phí: diện tích căn hộ và số nhân khẩu chưa chuyển đi.
/// Số hộ khẩu, mã căn chỉ để hiển thị và báo lỗi. Loại căn dùng để chọn đơn giá theo loại căn hộ,
/// Id căn hộ để tra giá riêng của căn (khoản thu hộ).
/// </summary>
public sealed record HouseholdBillingBasis(
    int HouseholdId, string HouseholdNumber, string ApartmentCode,
    ApartmentType ApartmentType, decimal Area, int ResidentCount, int ApartmentId);

/// <summary>Một hộ và căn hộ của hộ đó, để chọn hộ hoặc căn hộ ở giao diện.</summary>
public sealed record HouseholdOptionRow(int HouseholdId, string HouseholdNumber, int ApartmentId, string ApartmentCode);

/// <summary>Số xe đang gửi của một hộ thuộc một loại xe.</summary>
public sealed record VehicleCountRow(int HouseholdId, int VehicleTypeId, int Count);

/// <summary>Lượng dùng điện hoặc nước của một hộ trong một tháng tiêu thụ (chỉ số mới − chỉ số cũ).</summary>
public sealed record MeterUsageRow(int HouseholdId, int ServiceProviderId, decimal Consumption);

/// <summary>Loại xe có xe đang gửi mà chưa có khoản thu gửi xe.</summary>
public sealed record UnpricedVehicleTypeRow(int VehicleTypeId, string Name, int ActiveVehicles);


public sealed class BillingPeriodRepository(AppDbContext db) : IBillingPeriodRepository
{
    public Task<List<BillingPeriodSummaryRow>> GetSummariesAsync(CancellationToken ct = default) =>
        db.BillingPeriods.AsNoTracking()
            .OrderByDescending(p => p.Year)
            .ThenByDescending(p => p.Month)
            .ThenByDescending(p => p.Id)
            .Select(p => new BillingPeriodSummaryRow(
                p.Id, p.Year, p.Month, p.Kind, p.ChargeDate, p.DueDate,
                p.Items.Count,
                // Hộ chỉ có dòng 0 đ (kỳ lập trước khi bỏ các dòng này) không tính là hộ phải nộp
                p.Items.SelectMany(i => i.Receivables).Where(r => r.Amount > 0).Select(r => r.HouseholdId).Distinct().Count(),
                p.Items.SelectMany(i => i.Receivables).Sum(r => (decimal?)r.Amount) ?? 0,
                p.CreatedBy.Username,
                p.CreatedAt))
            .ToListAsync(ct);

    public Task<BillingPeriodEntity?> GetByMonthAsync(int year, int month, BillingPeriodKind kind, CancellationToken ct = default) =>
        db.BillingPeriods.FirstOrDefaultAsync(p => p.Year == year && p.Month == month && p.Kind == kind, ct);

    public Task<BillingPeriodEntity?> GetForSupplementAsync(int id, CancellationToken ct = default) =>
        db.BillingPeriods
            .Include(p => p.Items).ThenInclude(i => i.FeeItem).ThenInclude(f => f.ApartmentRates)
            .Include(p => p.Items).ThenInclude(i => i.FeeRate)
            .Include(p => p.Items).ThenInclude(i => i.TypeRates)
            .Include(p => p.Items).ThenInclude(i => i.Tiers)
            .Include(p => p.Items).ThenInclude(i => i.Receivables)
            .AsSplitQuery()
            .FirstOrDefaultAsync(p => p.Id == id, ct);

    // Bảng chỉ số thuộc module Utilities, ở đây chỉ đọc (RX1)
    public Task<List<MeterUsageRow>> GetMeterUsagesAsync(
        IReadOnlyCollection<int> providerIds, int year, int month, CancellationToken ct = default) =>
        db.UtilityUsages.AsNoTracking()
            .Where(u => providerIds.Contains(u.ServiceProviderId) && u.Year == year && u.Month == month)
            .Select(u => new MeterUsageRow(u.HouseholdId, u.ServiceProviderId, u.CurrentReading - u.PreviousReading))
            .ToListAsync(ct);

    public Task<BillingPeriodEntity?> GetDetailAsync(int id, CancellationToken ct = default) =>
        db.BillingPeriods.AsNoTracking()
            .Include(p => p.CreatedBy)
            .Include(p => p.Items).ThenInclude(i => i.FeeItem).ThenInclude(f => f.ServiceProvider)
            .Include(p => p.Items).ThenInclude(i => i.FeeRate)
            .Include(p => p.Items).ThenInclude(i => i.TypeRates)
            .Include(p => p.Items).ThenInclude(i => i.Tiers)
            .Include(p => p.Items).ThenInclude(i => i.Receivables).ThenInclude(r => r.Household).ThenInclude(h => h.Apartment).ThenInclude(a => a.Building)
            .AsSplitQuery() // tránh nhân bản dòng khi Include nhiều nhánh
            .FirstOrDefaultAsync(p => p.Id == id, ct);

    public Task<List<FeeItemEntity>> GetFeeItemsAsync(IReadOnlyCollection<int> ids, CancellationToken ct = default) =>
        db.FeeItems.AsNoTracking()
            .Include(f => f.Rates)
            .Include(f => f.TypeRates)
            .Include(f => f.TierRates)
            .Include(f => f.ApartmentRates)
            .Where(f => ids.Contains(f.Id))
            .ToListAsync(ct);

    public Task<List<BilledFeeItemRow>> GetBilledItemsAsync(IReadOnlyCollection<int> feeItemIds, CancellationToken ct = default) =>
        db.BillingPeriodItems.AsNoTracking()
            .Where(i => feeItemIds.Contains(i.FeeItemId))
            .Select(i => new BilledFeeItemRow(i.FeeItemId, i.BillingPeriodId, i.BillingPeriod.Year, i.BillingPeriod.Month))
            .ToListAsync(ct);

    // Một định nghĩa cơ sở tính cho cả bảng kê và API tính thử (PBI-015), để hai nơi không lệch nhau
    private static readonly Expression<Func<HouseholdEntity, HouseholdBillingBasis>> ToBillingBasis = h =>
        new HouseholdBillingBasis(
            h.Id,
            h.HouseholdNumber,
            h.Apartment.Code,
            h.Apartment.Type,
            h.Apartment.Area,
            h.Residents.Count(r => r.ResidenceStatus != ResidenceStatus.DaChuyenDi),
            h.ApartmentId);

    public Task<List<HouseholdBillingBasis>> GetHouseholdBasesAsync(CancellationToken ct = default) =>
        db.Households.AsNoTracking()
            .OrderBy(h => h.Id)
            .Select(ToBillingBasis)
            .ToListAsync(ct);

    public Task<List<HouseholdOptionRow>> GetHouseholdOptionsAsync(CancellationToken ct = default) =>
        db.Households.AsNoTracking()
            .OrderBy(h => h.Id)
            .Select(h => new HouseholdOptionRow(h.Id, h.HouseholdNumber, h.ApartmentId, h.Apartment.Code))
            .ToListAsync(ct);

    public Task<HouseholdBillingBasis?> GetHouseholdBasisAsync(int householdId, CancellationToken ct = default) =>
        db.Households.AsNoTracking()
            .Where(h => h.Id == householdId)
            .Select(ToBillingBasis)
            .FirstOrDefaultAsync(ct);

    // Bảng phương tiện thuộc module Parking, ở đây chỉ đọc (RX1)
    public Task<List<VehicleCountRow>> GetVehicleCountsAsync(
        IReadOnlyCollection<int> vehicleTypeIds, int? householdId = null, CancellationToken ct = default) =>
        db.Vehicles.AsNoTracking()
            .Where(v => v.IsActive && vehicleTypeIds.Contains(v.VehicleTypeId)
                        && (householdId == null || v.HouseholdId == householdId))
            .GroupBy(v => new { v.HouseholdId, v.VehicleTypeId })
            .Select(g => new VehicleCountRow(g.Key.HouseholdId, g.Key.VehicleTypeId, g.Count()))
            .ToListAsync(ct);

    public Task<List<UnpricedVehicleTypeRow>> GetVehicleTypesWithoutFeeItemAsync(CancellationToken ct = default) =>
        db.VehicleTypes.AsNoTracking()
            .Where(t => !db.FeeItems.Any(f => f.VehicleTypeId == t.Id)
                        && db.Vehicles.Any(v => v.VehicleTypeId == t.Id && v.IsActive))
            .OrderBy(t => t.Id)
            .Select(t => new UnpricedVehicleTypeRow(
                t.Id, t.Name, db.Vehicles.Count(v => v.VehicleTypeId == t.Id && v.IsActive)))
            .ToListAsync(ct);

    public async Task AddAsync(BillingPeriodEntity period, CancellationToken ct = default) =>
        await db.BillingPeriods.AddAsync(period, ct);

    public Task SaveChangesAsync(CancellationToken ct = default) => db.SaveChangesAsync(ct);
}

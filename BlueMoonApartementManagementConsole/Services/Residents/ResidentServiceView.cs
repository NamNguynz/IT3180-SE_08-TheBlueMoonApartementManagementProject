using BlueMoonApartementManagementConsole.Models.DTOs;
using BlueMoonApartementManagementConsole.Models.Entities;

namespace BlueMoonApartementManagementConsole.Services;

/// <summary>
/// Ghép dữ liệu dịch vụ của một hộ thành bản trả về cho cư dân (G6-5). Hàm thuần: không đọc DB, nên kiểm thử không cần dữ liệu thật.
/// Phí gửi xe lấy từ dòng phải thu có cơ sở tính phương tiện; chỉ số tháng M ghép với dòng phải thu của kỳ thu hộ tháng M + 1
/// cùng nhà cung cấp (G6-15).
/// </summary>
public static class ResidentServiceView
{
    /// <summary>Số kỳ gửi xe và số tháng chỉ số gần nhất hiện cho cư dân.</summary>
    public const int RecentCount = 12;

    public static ResidentServicesResponse Build(
        IEnumerable<VehicleEntity> vehicles,
        IReadOnlyCollection<ReceivableEntity> receivables,
        IEnumerable<UtilityUsageEntity> usages)
    {
        var vehicleRows = vehicles
            .Where(v => v.IsActive)
            .OrderBy(v => v.Id)
            .Select(v => new ResidentVehicleResponse(v.VehicleType.Name, v.Plate, v.Slot?.Code, v.CreatedAt))
            .ToList();

        return new(vehicleRows, ParkingFees(receivables), Usages(usages, receivables));
    }

    private static List<ResidentParkingFeeResponse> ParkingFees(IReadOnlyCollection<ReceivableEntity> receivables)
    {
        var parking = receivables
            .Where(r => r.BillingPeriodItem.FeeItem.CalculationBasis == CalculationBasis.PhuongTien && r.Amount > 0)
            .ToList();

        var recentPeriods = parking
            .Select(r => r.BillingPeriodItem.BillingPeriod)
            .DistinctBy(p => p.Id)
            .OrderByDescending(p => p.Year).ThenByDescending(p => p.Month).ThenByDescending(p => p.Id)
            .Take(RecentCount)
            .Select(p => p.Id)
            .ToList();

        return parking
            .Where(r => recentPeriods.Contains(r.BillingPeriodItem.BillingPeriodId))
            .OrderByDescending(r => r.BillingPeriodItem.BillingPeriod.Year)
            .ThenByDescending(r => r.BillingPeriodItem.BillingPeriod.Month)
            .ThenByDescending(r => r.BillingPeriodItem.BillingPeriodId)
            .ThenBy(r => r.BillingPeriodItem.FeeItem.Code)
            .Select(r =>
            {
                var period = r.BillingPeriodItem.BillingPeriod;
                var fee = r.BillingPeriodItem.FeeItem;
                return new ResidentParkingFeeResponse(
                    period.Id, period.Year, period.Month, period.Kind, fee.Code, fee.Name, r.Quantity, r.Rate, r.Amount);
            })
            .ToList();
    }

    private static List<ResidentUsageResponse> Usages(
        IEnumerable<UtilityUsageEntity> usages, IReadOnlyCollection<ReceivableEntity> receivables)
    {
        var all = usages.ToList();
        var recentMonths = all
            .Select(u => (u.Year, u.Month))
            .Distinct()
            .OrderByDescending(m => m.Year).ThenByDescending(m => m.Month)
            .Take(RecentCount)
            .ToHashSet();

        // Kỳ thu hộ theo (năm, tháng của kỳ, nhà cung cấp) → các dòng phải thu của hộ trong kỳ đó
        var utilityLines = receivables
            .Where(r => r.BillingPeriodItem.BillingPeriod.Kind == BillingPeriodKind.ThuHo
                        && r.BillingPeriodItem.FeeItem.ServiceProviderId is not null)
            .ToLookup(r => (
                r.BillingPeriodItem.BillingPeriod.Year,
                r.BillingPeriodItem.BillingPeriod.Month,
                ProviderId: r.BillingPeriodItem.FeeItem.ServiceProviderId!.Value));

        return all
            .Where(u => recentMonths.Contains((u.Year, u.Month)))
            .OrderByDescending(u => u.Year).ThenByDescending(u => u.Month).ThenBy(u => u.ServiceProvider.Name)
            .Select(u =>
            {
                var (periodYear, periodMonth) = u.Month == 12 ? (u.Year + 1, 1) : (u.Year, u.Month + 1);
                var lines = utilityLines[(periodYear, periodMonth, u.ServiceProviderId)].ToList();
                var billed = lines.Count > 0;
                var first = billed ? lines[0] : null;
                return new ResidentUsageResponse(
                    u.ServiceProvider.Name, u.ServiceProvider.ServiceType, u.ServiceProvider.Unit, u.Year, u.Month,
                    u.PreviousReading, u.CurrentReading, u.Consumption,
                    first?.BillingPeriodItem.BillingPeriodId, billed ? periodYear : null, billed ? periodMonth : null,
                    first?.Rate, billed ? lines.Sum(l => l.Amount) : null, first?.RateSource);
            })
            .ToList();
    }
}

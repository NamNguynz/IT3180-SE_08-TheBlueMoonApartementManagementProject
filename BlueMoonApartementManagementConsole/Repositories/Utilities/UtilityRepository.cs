using BlueMoonApartementManagementConsole.Data;
using BlueMoonApartementManagementConsole.Models.Entities;
using Microsoft.EntityFrameworkCore;

namespace BlueMoonApartementManagementConsole.Repositories;

public sealed class UtilityRepository(AppDbContext db) : IUtilityRepository
{
    public async Task<IReadOnlyList<ServiceProviderEntity>> GetProvidersAsync(CancellationToken ct = default) =>
        await db.ServiceProviders.AsNoTracking()
            .OrderBy(p => p.ServiceType)
            .ThenBy(p => p.Name)
            .ToListAsync(ct);

    public Task<ServiceProviderEntity?> FindProviderAsync(int id, CancellationToken ct = default) =>
        db.ServiceProviders.AsNoTracking().FirstOrDefaultAsync(p => p.Id == id, ct);

    public Task<ServiceProviderEntity?> GetProviderAsync(int id, CancellationToken ct = default) =>
        db.ServiceProviders.FirstOrDefaultAsync(p => p.Id == id, ct);

    public Task<bool> ProviderNameExistsAsync(
        UtilityServiceType type, string name, int? exceptId, CancellationToken ct = default)
    {
        var lowered = name.ToLower();
        return db.ServiceProviders.AnyAsync(
            p => p.ServiceType == type && p.Name.ToLower() == lowered && (exceptId == null || p.Id != exceptId), ct);
    }

    public async Task AddProviderAsync(ServiceProviderEntity provider, CancellationToken ct = default) =>
        await db.ServiceProviders.AddAsync(provider, ct);

    // ===== Chỉ số công tơ =====

    // Bảng hộ và phải thu thuộc module khác, ở đây chỉ đọc (RX1)
    public async Task<IReadOnlyList<UtilityHouseholdRow>> GetHouseholdsAsync(CancellationToken ct = default) =>
        await db.Households.AsNoTracking()
            .OrderBy(h => h.Id)
            .Select(h => new UtilityHouseholdRow(h.Id, h.HouseholdNumber, h.Apartment.Code))
            .ToListAsync(ct);

    public async Task<IReadOnlyList<UtilityUsageEntity>> GetUsagesOfHouseholdAsync(
        int householdId, CancellationToken ct = default) =>
        await db.UtilityUsages.AsNoTracking()
            .Include(u => u.ServiceProvider)
            .Where(u => u.HouseholdId == householdId)
            .OrderByDescending(u => u.Year)
            .ThenByDescending(u => u.Month)
            .ThenBy(u => u.ServiceProvider.Name)
            .ToListAsync(ct);

    public async Task<IReadOnlyList<UtilityUsageEntity>> GetUsagesOfMonthAsync(
        int providerId, int year, int month, CancellationToken ct = default) =>
        await db.UtilityUsages.AsNoTracking()
            .Where(u => u.ServiceProviderId == providerId && u.Year == year && u.Month == month)
            .ToListAsync(ct);

    public async Task<IReadOnlyList<UtilityUsageRef>> GetLatestBeforeAsync(
        int providerId, int year, int month, CancellationToken ct = default)
    {
        var key = year * 12 + month;
        var earlier = db.UtilityUsages.AsNoTracking()
            .Where(u => u.ServiceProviderId == providerId && u.Year * 12 + u.Month < key);
        // Mỗi (hộ, nhà cung cấp, tháng) chỉ có một dòng nên tháng lớn nhất của hộ là một dòng duy nhất
        return await earlier
            .Where(u => u.Year * 12 + u.Month ==
                        earlier.Where(x => x.HouseholdId == u.HouseholdId).Max(x => x.Year * 12 + x.Month))
            .Select(u => new UtilityUsageRef(u.HouseholdId, u.Year, u.Month, u.CurrentReading))
            .ToListAsync(ct);
    }

    public async Task<IReadOnlySet<int>> GetHouseholdsWithLaterUsageAsync(
        int providerId, int year, int month, CancellationToken ct = default)
    {
        var key = year * 12 + month;
        return (await db.UtilityUsages.AsNoTracking()
                .Where(u => u.ServiceProviderId == providerId && u.Year * 12 + u.Month > key)
                .Select(u => u.HouseholdId)
                .Distinct()
                .ToListAsync(ct))
            .ToHashSet();
    }

    public async Task<IReadOnlySet<int>> GetBilledHouseholdIdsAsync(
        int providerId, int year, int month, CancellationToken ct = default)
    {
        // Chỉ số tháng N vào kỳ thu hộ tháng N+1 (G6-15)
        var (periodYear, periodMonth) = month == 12 ? (year + 1, 1) : (year, month + 1);
        return (await db.Receivables.AsNoTracking()
                .Where(r => r.BillingPeriodItem.FeeItem.ServiceProviderId == providerId
                            && r.BillingPeriodItem.BillingPeriod.Year == periodYear
                            && r.BillingPeriodItem.BillingPeriod.Month == periodMonth)
                .Select(r => r.HouseholdId)
                .Distinct()
                .ToListAsync(ct))
            .ToHashSet();
    }

    public Task<UtilityUsageEntity?> GetUsageAsync(int id, CancellationToken ct = default) =>
        db.UtilityUsages.FirstOrDefaultAsync(u => u.Id == id, ct);

    public async Task AddUsagesAsync(IEnumerable<UtilityUsageEntity> usages, CancellationToken ct = default) =>
        await db.UtilityUsages.AddRangeAsync(usages, ct);

    public Task SaveChangesAsync(CancellationToken ct = default) => db.SaveChangesAsync(ct);
}

using BlueMoonApartementManagementConsole.BackEnd.Infrastructures.Persistences.DBContexts;
using BlueMoonApartementManagementConsole.BackEnd.Models.DTOs;
using BlueMoonApartementManagementConsole.BackEnd.Models.Enities;
using Microsoft.EntityFrameworkCore;

namespace BlueMoonApartementManagementConsole.BackEnd.Repositories;

/// <summary>Số liệu tổng quan hiển thị ở layout và trang chủ.</summary>
public interface IDashboardRepository
{
    Task<int> CountBuildingsAsync(CancellationToken ct = default);
    Task<int> CountApartmentsAsync(CancellationToken ct = default);
    Task<int> CountOccupiedApartmentsAsync(CancellationToken ct = default);
    Task<int> CountActiveResidentsAsync(CancellationToken ct = default);
    Task<int> CountHouseholdsAsync(CancellationToken ct = default);

    Task<List<BillingPeriodSummary>> GetBillingPeriodsAsync(CancellationToken ct = default);
    Task<Dictionary<int, decimal>> GetDueTotalsByPeriodAsync(CancellationToken ct = default);
    Task<Dictionary<int, decimal>> GetPaidTotalsByPeriodAsync(CancellationToken ct = default);
    Task<List<HouseholdAmount>> GetDueRowsAsync(int billingPeriodId, CancellationToken ct = default);
    Task<List<HouseholdAmount>> GetPaymentRowsAsync(int billingPeriodId, CancellationToken ct = default);

    Task<List<AuditLog>> GetRecentAuditLogsAsync(int take, CancellationToken ct = default);
    Task<Dictionary<int, UserRole>> GetPrimaryRolesAsync(
        IReadOnlyCollection<int> userIds, CancellationToken ct = default);
}

public sealed class DashboardRepository(AppDbContext db) : IDashboardRepository
{
    public Task<int> CountBuildingsAsync(CancellationToken ct = default) =>
        db.Buildings.CountAsync(ct);

    public Task<int> CountApartmentsAsync(CancellationToken ct = default) =>
        db.Apartments.CountAsync(ct);

    public Task<int> CountOccupiedApartmentsAsync(CancellationToken ct = default) =>
        db.Households.Select(h => h.ApartmentId).Distinct().CountAsync(ct);

    public Task<int> CountActiveResidentsAsync(CancellationToken ct = default) =>
        db.Residents.CountAsync(r => r.ResidenceStatus != ResidenceStatus.DaChuyenDi, ct);

    public Task<int> CountHouseholdsAsync(CancellationToken ct = default) =>
        db.Households.CountAsync(ct);

    public Task<List<BillingPeriodSummary>> GetBillingPeriodsAsync(CancellationToken ct = default) =>
        db.BillingPeriods.AsNoTracking()
            .Select(p => new BillingPeriodSummary(p.Id, p.Year, p.Month))
            .ToListAsync(ct);

    public Task<Dictionary<int, decimal>> GetDueTotalsByPeriodAsync(CancellationToken ct = default) =>
        db.Receivables.AsNoTracking()
            .GroupBy(r => r.BillingPeriodItem.BillingPeriodId)
            .Select(g => new { Id = g.Key, Total = g.Sum(x => x.Amount) })
            .ToDictionaryAsync(x => x.Id, x => x.Total, ct);

    public Task<Dictionary<int, decimal>> GetPaidTotalsByPeriodAsync(CancellationToken ct = default) =>
        db.Payments.AsNoTracking()
            .GroupBy(p => p.BillingPeriodId)
            .Select(g => new { Id = g.Key, Total = g.Sum(x => x.Amount) })
            .ToDictionaryAsync(x => x.Id, x => x.Total, ct);

    public Task<List<HouseholdAmount>> GetDueRowsAsync(int billingPeriodId, CancellationToken ct = default) =>
        db.Receivables.AsNoTracking()
            .Where(r => r.BillingPeriodItem.BillingPeriodId == billingPeriodId)
            .Select(r => new HouseholdAmount(r.HouseholdId, r.Amount))
            .ToListAsync(ct);

    public Task<List<HouseholdAmount>> GetPaymentRowsAsync(int billingPeriodId, CancellationToken ct = default) =>
        db.Payments.AsNoTracking()
            .Where(p => p.BillingPeriodId == billingPeriodId)
            .Select(p => new HouseholdAmount(p.HouseholdId, p.Amount))
            .ToListAsync(ct);

    public Task<List<AuditLog>> GetRecentAuditLogsAsync(int take, CancellationToken ct = default) =>
        db.AuditLogs.AsNoTracking()
            .OrderByDescending(l => l.OccurredAt)
            .Take(take)
            .ToListAsync(ct);

    public Task<Dictionary<int, UserRole>> GetPrimaryRolesAsync(
        IReadOnlyCollection<int> userIds, CancellationToken ct = default)
    {
        var ids = userIds.ToList();
        return db.Users.AsNoTracking()
            .Where(u => ids.Contains(u.Id))
            .Select(u => new { u.Id, u.Role })
            .ToDictionaryAsync(x => x.Id, x => x.Role, ct);
    }
}

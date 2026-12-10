using BlueMoonApartementManagementConsole.Data;
using BlueMoonApartementManagementConsole.Models.DTOs;
using BlueMoonApartementManagementConsole.Models.Entities;
using Microsoft.EntityFrameworkCore;

namespace BlueMoonApartementManagementConsole.Repositories;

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

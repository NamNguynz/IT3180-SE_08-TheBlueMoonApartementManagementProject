using BlueMoonApartementManagementConsole.BackEnd.Models;
using BlueMoonApartementManagementConsole.BackEnd.Models.DTOs;
using BlueMoonApartementManagementConsole.BackEnd.Models.Enities;
using BlueMoonApartementManagementConsole.BackEnd.Repositories;

namespace BlueMoonApartementManagementConsole.BackEnd.Services;

public sealed record OverviewStatsResponse(int BuildingCount, int ApartmentCount);

public interface IDashboardService
{
    Task<OverviewStatsResponse> GetOverviewAsync(CancellationToken ct = default);
    Task<DashboardResponse> GetHomeAsync(CancellationToken ct = default);
}

public sealed class DashboardService(IDashboardRepository dashboard, TimeProvider clock) : IDashboardService
{
    public async Task<OverviewStatsResponse> GetOverviewAsync(CancellationToken ct = default) =>
        new(await dashboard.CountBuildingsAsync(ct), await dashboard.CountApartmentsAsync(ct));

    /// <summary>Số liệu trang chủ: hồ sơ, thu phí 6 tháng gần nhất và hoạt động gần đây.</summary>
    public async Task<DashboardResponse> GetHomeAsync(CancellationToken ct = default)
    {
        var totalApartments = await dashboard.CountApartmentsAsync(ct);
        var occupiedApartments = await dashboard.CountOccupiedApartmentsAsync(ct);
        var residentCount = await dashboard.CountActiveResidentsAsync(ct);
        var householdCount = await dashboard.CountHouseholdsAsync(ct);
        var occupancyRate = totalApartments > 0
            ? (int)Math.Round(occupiedApartments * 100m / totalApartments)
            : 0;

        var finance = await BuildFinanceAsync(ct);
        var activities = await BuildRecentActivitiesAsync(ct);

        return new DashboardResponse(
            totalApartments, occupiedApartments, occupancyRate, residentCount, householdCount,
            finance.PlanAmount, finance.CollectedAmount, finance.RemainingAmount, finance.PlanRate,
            finance.PaidHouseholds, finance.TotalHouseholds, finance.ActivePeriodLabel,
            finance.Chart, activities);
    }

    private sealed record FinanceSnapshot(
        decimal PlanAmount, decimal CollectedAmount, decimal RemainingAmount,
        int PlanRate, int PaidHouseholds, int TotalHouseholds, string ActivePeriodLabel,
        DashboardChartResponse Chart);

    private async Task<FinanceSnapshot> BuildFinanceAsync(CancellationToken ct)
    {
        var now = clock.GetLocalNow();
        var periods = await dashboard.GetBillingPeriodsAsync(ct);
        var periodLookup = periods
            .GroupBy(p => p.Year * 12 + p.Month)
            .ToDictionary(g => g.Key, g => g.OrderByDescending(p => p.Id).First());

        var dueByPeriod = await dashboard.GetDueTotalsByPeriodAsync(ct);
        var paidByPeriod = await dashboard.GetPaidTotalsByPeriodAsync(ct);

        var currentKey = now.Year * 12 + now.Month;
        if (!periodLookup.TryGetValue(currentKey, out var activePeriod))
        {
            activePeriod = periods
                .OrderByDescending(p => p.Year * 12 + p.Month)
                .ThenByDescending(p => p.Id)
                .FirstOrDefault();
        }

        var planAmount = 0m;
        var collectedAmount = 0m;
        var remainingAmount = 0m;
        var planRate = 0;
        var paidHouseholds = 0;
        var totalHouseholds = 0;
        var activePeriodLabel = string.Empty;

        if (activePeriod is not null)
        {
            var dueRows = await dashboard.GetDueRowsAsync(activePeriod.Id, ct);
            var paymentRows = await dashboard.GetPaymentRowsAsync(activePeriod.Id, ct);

            planAmount = dueRows.Sum(r => r.Amount);
            collectedAmount = paymentRows.Sum(p => p.Amount);
            remainingAmount = Math.Max(planAmount - collectedAmount, 0);
            planRate = planAmount > 0
                ? (int)Math.Clamp(Math.Round(collectedAmount / planAmount * 100m), 0m, 100m)
                : 0;

            var dueByHousehold = dueRows
                .GroupBy(r => r.HouseholdId)
                .ToDictionary(g => g.Key, g => g.Sum(x => x.Amount));
            var paidByHousehold = paymentRows
                .GroupBy(p => p.HouseholdId)
                .ToDictionary(g => g.Key, g => g.Sum(x => x.Amount));

            totalHouseholds = dueByHousehold.Count;
            paidHouseholds = dueByHousehold.Count(kv =>
                paidByHousehold.GetValueOrDefault(kv.Key) >= kv.Value);
            activePeriodLabel = $"{activePeriod.Month}/{activePeriod.Year}";
        }

        var labels = new List<string>();
        var paid = new List<decimal>();
        var unpaid = new List<decimal>();

        for (var i = 5; i >= 0; i--)
        {
            var month = new DateTime(now.Year, now.Month, 1).AddMonths(-i);
            labels.Add($"T{month.Month}");

            var key = month.Year * 12 + month.Month;
            var due = periodLookup.TryGetValue(key, out var period)
                ? dueByPeriod.GetValueOrDefault(period.Id)
                : 0m;
            var collected = periodLookup.TryGetValue(key, out var paidPeriod)
                ? paidByPeriod.GetValueOrDefault(paidPeriod.Id)
                : 0m;

            paid.Add(Math.Round(collected / 1_000_000m, 1));
            unpaid.Add(Math.Round(Math.Max(due - collected, 0) / 1_000_000m, 1));
        }

        return new FinanceSnapshot(planAmount, collectedAmount, remainingAmount, planRate,
            paidHouseholds, totalHouseholds, activePeriodLabel,
            new DashboardChartResponse(labels, paid, unpaid));
    }

    private async Task<IReadOnlyList<DashboardActivityResponse>> BuildRecentActivitiesAsync(CancellationToken ct)
    {
        var logs = await dashboard.GetRecentAuditLogsAsync(3, ct);
        if (logs.Count == 0)
            return [];

        var userIds = logs.Where(l => l.UserId.HasValue).Select(l => l.UserId!.Value).Distinct().ToList();
        var roles = await dashboard.GetPrimaryRolesAsync(userIds, ct);
        var labels = AuditActionLabels.All.ToDictionary(x => x.Action, x => x.Label);

        return logs.Select(log =>
        {
            var title = labels.TryGetValue(log.Action, out var label) ? label : log.Action.ToString();
            var roleLabel = log.UserId.HasValue && roles.TryGetValue(log.UserId.Value, out var role)
                ? UserRoleLabels.Label(role)
                : (string.IsNullOrWhiteSpace(log.Username) ? "Hệ thống" : log.Username);

            return new DashboardActivityResponse(
                title,
                $"{log.OccurredAt.ToLocalTime():HH:mm · dd/MM} · {roleLabel}",
                IconFor(log.Action));
        }).ToList();
    }

    private static string IconFor(AuditAction action) => action switch
    {
        AuditAction.RecordPayment => "/images/svg/dollar.svg",
        AuditAction.CreateBillingPeriod => "/images/svg/calendar.svg",
        AuditAction.RecordResidentChange => "/images/svg/people.svg",
        AuditAction.ApproveAccount or AuditAction.CreateAccount
            or AuditAction.GrantRole or AuditAction.RevokeRole => "/images/svg/person.svg",
        AuditAction.CreateApartmentProfile or AuditAction.UpdateApartmentProfile
            or AuditAction.UpdateApartmentStatus => "/images/svg/home.svg",
        AuditAction.CreateFeeItem or AuditAction.ChangeRate => "/images/svg/tag.svg",
        AuditAction.ExportReport => "/images/svg/bar-chart.svg",
        _ => "/images/svg/pulse.svg"
    };
}

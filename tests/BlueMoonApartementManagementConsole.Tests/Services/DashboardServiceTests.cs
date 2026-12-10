using BlueMoonApartementManagementConsole.BackEnd.Models;
using BlueMoonApartementManagementConsole.BackEnd.Models.DTOs;
using BlueMoonApartementManagementConsole.BackEnd.Models.Enities;
using BlueMoonApartementManagementConsole.BackEnd.Repositories;
using BlueMoonApartementManagementConsole.BackEnd.Services;
using Microsoft.Extensions.Time.Testing;

namespace BlueMoonApartementManagementConsole.Tests.Services;

/// <summary>Tổng hợp số liệu trang chủ: đếm hồ sơ, thu phí 6 tháng, chủ hộ/kế hoạch và hoạt động gần đây.</summary>
public class DashboardServiceTests
{
    private readonly FakeDashboardRepository _repo = new();
    private readonly FakeTimeProvider _clock = new(new DateTimeOffset(2026, 12, 10, 8, 0, 0, TimeSpan.Zero));

    private DashboardService Service => new(_repo, _clock);

    [Fact]
    public async Task GetOverview_ReturnsBuildingAndApartmentCounts()
    {
        _repo.Buildings = 19;
        _repo.Apartments = 168;

        var result = await Service.GetOverviewAsync();

        Assert.Equal(19, result.BuildingCount);
        Assert.Equal(168, result.ApartmentCount);
    }

    [Fact]
    public async Task GetHome_AggregatesApartmentsFinanceAndActivities()
    {
        _repo.Apartments = 10;
        _repo.OccupiedApartments = 6;
        _repo.ActiveResidents = 12;
        _repo.Households = 8;
        _repo.Periods = [new(1, 2026, 12), new(2, 2026, 11)];
        _repo.DueByPeriod = new() { [1] = 5_000_000m, [2] = 4_000_000m };
        _repo.PaidByPeriod = new() { [1] = 3_000_000m, [2] = 1_000_000m };
        _repo.DueRows = [new(1, 1_000_000m), new(2, 2_000_000m), new(3, 2_000_000m)];
        _repo.PaymentRows = [new(1, 1_000_000m), new(2, 2_000_000m)];
        _repo.Logs =
        [
            new AuditLog
            {
                OccurredAt = new DateTimeOffset(2026, 12, 10, 7, 30, 0, TimeSpan.Zero),
                UserId = 7,
                Username = "ketoan",
                Action = AuditAction.RecordPayment
            }
        ];
        _repo.Roles = new() { [7] = UserRole.KE_TOAN };

        var result = await Service.GetHomeAsync();

        Assert.Equal(10, result.TotalApartments);
        Assert.Equal(6, result.OccupiedApartments);
        Assert.Equal(60, result.OccupancyRate);
        Assert.Equal(12, result.ResidentCount);
        Assert.Equal(8, result.HouseholdCount);

        Assert.Equal(5_000_000m, result.PlanAmount);
        Assert.Equal(3_000_000m, result.CollectedAmount);
        Assert.Equal(2_000_000m, result.RemainingAmount);
        Assert.Equal(60, result.PlanRate);
        Assert.Equal(2, result.PaidHouseholds);
        Assert.Equal(3, result.TotalHouseholds);
        Assert.Equal("12/2026", result.ActivePeriodLabel);

        // 6 tháng gần nhất: T7..T12/2026; tháng 11 và 12 có dữ liệu
        Assert.Equal(["T7", "T8", "T9", "T10", "T11", "T12"], result.Chart.Labels);
        Assert.Equal(3.0m, result.Chart.Paid[^1]);
        Assert.Equal(2.0m, result.Chart.Unpaid[^1]);
        Assert.Equal(1.0m, result.Chart.Paid[^2]);
        Assert.Equal(3.0m, result.Chart.Unpaid[^2]);

        var activity = Assert.Single(result.RecentActivities);
        Assert.Equal(AuditActionLabels.All.First(x => x.Action == AuditAction.RecordPayment).Label, activity.Title);
        Assert.EndsWith("Kế Toán", activity.Meta);
        Assert.Equal("/images/svg/dollar.svg", activity.Icon);
    }

    private sealed class FakeDashboardRepository : IDashboardRepository
    {
        public int Buildings { get; set; }
        public int Apartments { get; set; }
        public int OccupiedApartments { get; set; }
        public int ActiveResidents { get; set; }
        public int Households { get; set; }
        public List<BillingPeriodSummary> Periods { get; set; } = [];
        public Dictionary<int, decimal> DueByPeriod { get; set; } = [];
        public Dictionary<int, decimal> PaidByPeriod { get; set; } = [];
        public List<HouseholdAmount> DueRows { get; set; } = [];
        public List<HouseholdAmount> PaymentRows { get; set; } = [];
        public List<AuditLog> Logs { get; set; } = [];
        public Dictionary<int, UserRole> Roles { get; set; } = [];

        public Task<int> CountBuildingsAsync(CancellationToken ct = default) => Task.FromResult(Buildings);
        public Task<int> CountApartmentsAsync(CancellationToken ct = default) => Task.FromResult(Apartments);
        public Task<int> CountOccupiedApartmentsAsync(CancellationToken ct = default) => Task.FromResult(OccupiedApartments);
        public Task<int> CountActiveResidentsAsync(CancellationToken ct = default) => Task.FromResult(ActiveResidents);
        public Task<int> CountHouseholdsAsync(CancellationToken ct = default) => Task.FromResult(Households);

        public Task<List<BillingPeriodSummary>> GetBillingPeriodsAsync(CancellationToken ct = default) =>
            Task.FromResult(Periods);

        public Task<Dictionary<int, decimal>> GetDueTotalsByPeriodAsync(CancellationToken ct = default) =>
            Task.FromResult(DueByPeriod);

        public Task<Dictionary<int, decimal>> GetPaidTotalsByPeriodAsync(CancellationToken ct = default) =>
            Task.FromResult(PaidByPeriod);

        public Task<List<HouseholdAmount>> GetDueRowsAsync(int billingPeriodId, CancellationToken ct = default) =>
            Task.FromResult(DueRows);

        public Task<List<HouseholdAmount>> GetPaymentRowsAsync(int billingPeriodId, CancellationToken ct = default) =>
            Task.FromResult(PaymentRows);

        public Task<List<AuditLog>> GetRecentAuditLogsAsync(int take, CancellationToken ct = default) =>
            Task.FromResult(Logs.Take(take).ToList());

        public Task<Dictionary<int, UserRole>> GetPrimaryRolesAsync(
            IReadOnlyCollection<int> userIds, CancellationToken ct = default) =>
            Task.FromResult(Roles.Where(kv => userIds.Contains(kv.Key)).ToDictionary(kv => kv.Key, kv => kv.Value));
    }
}

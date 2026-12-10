using BlueMoonApartementManagementConsole.BackEnd.Repositories;

namespace BlueMoonApartementManagementConsole.BackEnd.Services;

public sealed record OverviewStatsResponse(int BuildingCount, int ApartmentCount);

public interface IDashboardService
{
    Task<OverviewStatsResponse> GetOverviewAsync(CancellationToken ct = default);
}

public sealed class DashboardService(IDashboardRepository dashboard) : IDashboardService
{
    public async Task<OverviewStatsResponse> GetOverviewAsync(CancellationToken ct = default) =>
        new(await dashboard.CountBuildingsAsync(ct), await dashboard.CountApartmentsAsync(ct));
}

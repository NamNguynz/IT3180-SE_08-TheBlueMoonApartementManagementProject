using BlueMoonApartementManagementConsole.BackEnd.Repositories;
using BlueMoonApartementManagementConsole.BackEnd.Services;

namespace BlueMoonApartementManagementConsole.Tests.Services;

public class DashboardServiceTests
{
    [Fact]
    public async Task GetOverview_ReturnsBuildingAndApartmentCounts()
    {
        var service = new DashboardService(new FakeDashboardRepository(buildings: 19, apartments: 168));

        var result = await service.GetOverviewAsync();

        Assert.Equal(19, result.BuildingCount);
        Assert.Equal(168, result.ApartmentCount);
    }

    private sealed class FakeDashboardRepository(int buildings, int apartments) : IDashboardRepository
    {
        public Task<int> CountBuildingsAsync(CancellationToken ct = default) => Task.FromResult(buildings);
        public Task<int> CountApartmentsAsync(CancellationToken ct = default) => Task.FromResult(apartments);
    }
}

using BlueMoonApartementManagementConsole.Models;
using BlueMoonApartementManagementConsole.Models.DTOs;
using BlueMoonApartementManagementConsole.Models.Entities;
using BlueMoonApartementManagementConsole.Repositories;

namespace BlueMoonApartementManagementConsole.Services;

public interface IDashboardService
{
    Task<OverviewStatsResponse> GetOverviewAsync(CancellationToken ct = default);
    Task<DashboardResponse> GetHomeAsync(CancellationToken ct = default);
}

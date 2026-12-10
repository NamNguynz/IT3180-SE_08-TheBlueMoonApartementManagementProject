using BlueMoonApartementManagementConsole.BackEnd.Infrastructures.Persistences.DBContexts;
using Microsoft.EntityFrameworkCore;

namespace BlueMoonApartementManagementConsole.BackEnd.Repositories;

/// <summary>Số liệu tổng quan hiển thị ở layout và trang chủ.</summary>
public interface IDashboardRepository
{
    Task<int> CountBuildingsAsync(CancellationToken ct = default);
    Task<int> CountApartmentsAsync(CancellationToken ct = default);
}

public sealed class DashboardRepository(AppDbContext db) : IDashboardRepository
{
    public Task<int> CountBuildingsAsync(CancellationToken ct = default) =>
        db.Buildings.CountAsync(ct);

    public Task<int> CountApartmentsAsync(CancellationToken ct = default) =>
        db.Apartments.CountAsync(ct);
}

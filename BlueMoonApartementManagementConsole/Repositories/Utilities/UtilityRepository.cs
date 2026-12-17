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

    public Task SaveChangesAsync(CancellationToken ct = default) => db.SaveChangesAsync(ct);
}

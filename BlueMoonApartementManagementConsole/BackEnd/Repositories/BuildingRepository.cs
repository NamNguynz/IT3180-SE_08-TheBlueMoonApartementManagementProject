using BlueMoonApartementManagementConsole.BackEnd.Infrastructures.Persistences.DBContexts;
using BlueMoonApartementManagementConsole.BackEnd.Models.Enities;
using Microsoft.EntityFrameworkCore;

namespace BlueMoonApartementManagementConsole.BackEnd.Repositories;

public interface IBuildingRepository
{
    Task<IReadOnlyList<BuildingEntity>> GetAllAsync(CancellationToken ct = default);
    Task<bool> NameExistsAsync(string name, CancellationToken ct = default);
    Task AddAsync(BuildingEntity entity, CancellationToken ct = default);
    Task SaveChangesAsync(CancellationToken ct = default);
}

public sealed class BuildingRepository(AppDbContext db) : IBuildingRepository
{
    public async Task<IReadOnlyList<BuildingEntity>> GetAllAsync(CancellationToken ct = default) =>
        await db.Buildings.AsNoTracking().OrderBy(b => b.Name).ToListAsync(ct);

    // So khớp không phân biệt hoa thường; unique index của DB thì phân biệt hoa thường.
    public Task<bool> NameExistsAsync(string name, CancellationToken ct = default)
    {
        var key = name.ToLower();
        return db.Buildings.AnyAsync(b => b.Name.ToLower() == key, ct);
    }

    public async Task AddAsync(BuildingEntity entity, CancellationToken ct = default) =>
        await db.Buildings.AddAsync(entity, ct);

    public Task SaveChangesAsync(CancellationToken ct = default) => db.SaveChangesAsync(ct);
}

using BlueMoonApartementManagementConsole.Data;
using BlueMoonApartementManagementConsole.Models.Entities;
using Microsoft.EntityFrameworkCore;

namespace BlueMoonApartementManagementConsole.Repositories;


public sealed class FeeItemRepository(AppDbContext db) : IFeeItemRepository
{
    public Task<List<FeeItemEntity>> GetAllAsync(CancellationToken ct = default) =>
        db.FeeItems.AsNoTracking()
            .Include(f => f.Rates)
            .Include(f => f.TypeRates)
            .Include(f => f.TierRates)
            .Include(f => f.ApartmentRates).ThenInclude(r => r.Apartment)
            .Include(f => f.VehicleType)
            .Include(f => f.ServiceProvider)
            .Include(f => f.Building)
            .AsSplitQuery() // tránh nhân bản dòng khi Include nhiều nhánh
            .OrderBy(f => f.FeeType)
            .ThenBy(f => f.Code)
            .ToListAsync(ct);

    public Task<FeeItemEntity?> GetByIdAsync(int id, bool tracking, CancellationToken ct = default)
    {
        IQueryable<FeeItemEntity> query = db.FeeItems
            .Include(f => f.Rates).Include(f => f.TypeRates).Include(f => f.TierRates)
            .Include(f => f.ApartmentRates).ThenInclude(r => r.Apartment)
            .Include(f => f.VehicleType).Include(f => f.ServiceProvider)
            .Include(f => f.Building)
            .AsSplitQuery();
        if (!tracking)
            query = query.AsNoTracking();
        return query.FirstOrDefaultAsync(f => f.Id == id, ct);
    }

    public Task<bool> CodeExistsAsync(string code, int? exceptId = null, CancellationToken ct = default) =>
        db.FeeItems.AnyAsync(f => f.Code == code && (!exceptId.HasValue || f.Id != exceptId.Value), ct);

    public Task<bool> VehicleTypeHasFeeItemAsync(int vehicleTypeId, CancellationToken ct = default) =>
        db.FeeItems.AnyAsync(f => f.VehicleTypeId == vehicleTypeId, ct);

    public Task<bool> ServiceProviderHasFeeItemAsync(int serviceProviderId, CancellationToken ct = default) =>
        db.FeeItems.AnyAsync(f => f.ServiceProviderId == serviceProviderId, ct);

    public async Task AddAsync(FeeItemEntity entity, CancellationToken ct = default)
    {
        await db.FeeItems.AddAsync(entity, ct);
    }

    public Task SaveChangesAsync(CancellationToken ct = default) => db.SaveChangesAsync(ct);
}

using BlueMoonApartementManagementConsole.Data;
using BlueMoonApartementManagementConsole.Models.Entities;
using Microsoft.EntityFrameworkCore;

namespace BlueMoonApartementManagementConsole.Repositories;

public interface IFeeItemRepository
{
    Task<List<FeeItemEntity>> GetAllAsync(CancellationToken ct = default);
    Task<FeeItemEntity?> GetByIdAsync(int id, bool tracking, CancellationToken ct = default);
    Task<bool> CodeExistsAsync(string code, int? exceptId = null, CancellationToken ct = default);
    Task<bool> VehicleTypeHasFeeItemAsync(int vehicleTypeId, CancellationToken ct = default);
    Task<bool> ServiceProviderHasFeeItemAsync(int serviceProviderId, CancellationToken ct = default);
    Task AddAsync(FeeItemEntity entity, CancellationToken ct = default);
    Task SaveChangesAsync(CancellationToken ct = default);
}

using BlueMoonApartementManagementConsole.Data;
using BlueMoonApartementManagementConsole.Models.Entities;
using Microsoft.EntityFrameworkCore;

namespace BlueMoonApartementManagementConsole.Repositories;

public interface IResidentChangeRepository
{
    /// <summary>Lịch sử biến động của một hộ, mới nhất trước.</summary>
    Task<List<ResidentChangeEntity>> GetByHouseholdAsync(int householdId, CancellationToken ct = default);
    Task AddAsync(ResidentChangeEntity change, CancellationToken ct = default);
    Task SaveChangesAsync(CancellationToken ct = default);
}

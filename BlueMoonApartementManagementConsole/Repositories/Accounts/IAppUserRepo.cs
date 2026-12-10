using BlueMoonApartementManagementConsole.Models.Entities;

namespace BlueMoonApartementManagementConsole.Repositories;

public interface IAppUserRepo
{
    Task<AppUserEntity?> GetByIdAsync(int id, CancellationToken ct = default);
    Task<bool> UsernameExistsAsync(string username, CancellationToken ct = default);
    Task<AppUserEntity?> GetByUsernameAsync(string username, CancellationToken ct = default);
    Task<List<AppUserEntity>> GetPendingAsync(CancellationToken ct = default);
    Task AddAsync(AppUserEntity user, CancellationToken ct = default);
    Task SaveChangesAsync(CancellationToken ct = default);
    Task<List<AppUserEntity>> GetAllAsync(CancellationToken ct = default);
}

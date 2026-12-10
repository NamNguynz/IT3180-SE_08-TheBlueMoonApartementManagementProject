using BlueMoonApartementManagementConsole.Models.DTOs;
using BlueMoonApartementManagementConsole.Models.Entities;

namespace BlueMoonApartementManagementConsole.Services;

public interface IAuthService
{
    Task<LoginResult> LoginAsync(LoginRequest request, CancellationToken ct = default);
    Task<RegisterResult> RegisterAsync(RegisterRequest request, CancellationToken ct = default);
    Task<IReadOnlyList<AppUserEntity>> GetPendingAsync(CancellationToken ct = default);
    Task<ApproveStatus> ApproveAsync(int approverId, int userId, CancellationToken ct = default);

    string HashPassword(AppUserEntity user, string password);
}

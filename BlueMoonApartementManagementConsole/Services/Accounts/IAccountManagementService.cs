using System.Security.Cryptography;
using BlueMoonApartementManagementConsole.Models.DTOs;
using BlueMoonApartementManagementConsole.Models.Entities;
using BlueMoonApartementManagementConsole.Repositories;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Options;

namespace BlueMoonApartementManagementConsole.Services;

public interface IAccountManagementService
{
    Task<IReadOnlyList<AccountDto>> GetAccountsAsync(int actorId, CancellationToken ct = default);
    /// <summary>Hồ sơ nhân khẩu chưa gắn tài khoản, cho ô chọn khi tạo tài khoản.</summary>
    Task<IReadOnlyList<UnlinkedResidentResponse>> GetUnlinkedResidentsAsync(CancellationToken ct = default);
    Task<ManageResult> CreateAsync(int actorId, CreateAccountRequest request, CancellationToken ct = default);
    Task<ManageResult> GrantRoleAsync(int actorId, int targetId, UserRole role, CancellationToken ct = default);
    Task<ManageResult> RevokeRoleAsync(int actorId, int targetId, UserRole role, CancellationToken ct = default);
    Task<ManageResult> AddResidentRoleAsync(int userId, CancellationToken ct = default);
    Task<SwitchRoleResult> SwitchRoleAsync(int userId, UserRole role, CancellationToken ct = default);
    Task<ManageResult> SetActiveAsync(int actorId, int targetId, bool active, CancellationToken ct = default);
    Task<ManageResult> UnlockAsync(int actorId, int targetId, CancellationToken ct = default);
    Task<ManageResult> ResetPasswordAsync(int actorId, int targetId, CancellationToken ct = default);
    Task<ManageResult> ChangeOwnPasswordAsync(int userId, ChangePasswordRequest request, CancellationToken ct = default);
    Task<ProfileInfoResponse?> GetOwnInfoAsync(int userId, CancellationToken ct = default);
}

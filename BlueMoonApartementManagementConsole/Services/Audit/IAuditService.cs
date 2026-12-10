using BlueMoonApartementManagementConsole.Models.DTOs;
using BlueMoonApartementManagementConsole.Models.Entities;
using BlueMoonApartementManagementConsole.Repositories;
using Microsoft.AspNetCore.Identity;

namespace BlueMoonApartementManagementConsole.Services;

public interface IAuditService
{
    Task LogAsync(AuditAction action, string username, int? userId = null, string? target = null, string? detail = null, CancellationToken ct = default);

    Task<PagedResult<AuditLogDto>> QueryAsync(AuditQuery query, CancellationToken ct = default);
}

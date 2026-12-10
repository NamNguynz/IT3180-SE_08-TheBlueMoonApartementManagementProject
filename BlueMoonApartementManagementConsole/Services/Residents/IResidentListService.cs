using BlueMoonApartementManagementConsole.Models.DTOs;
using BlueMoonApartementManagementConsole.Repositories;

namespace BlueMoonApartementManagementConsole.Services;

public interface IResidentListService
{
    Task<PagedResult<ResidentListRow>> QueryAsync(ResidentListQuery query, CancellationToken ct = default);
}

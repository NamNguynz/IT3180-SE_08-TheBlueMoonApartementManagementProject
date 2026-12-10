using BlueMoonApartementManagementConsole.Models.DTOs;
using BlueMoonApartementManagementConsole.Models.Entities;
using BlueMoonApartementManagementConsole.Repositories;
using Npgsql;

namespace BlueMoonApartementManagementConsole.Services;

public interface IBuildingService
{
    Task<IReadOnlyList<BuildingResponse>> GetAllAsync(CancellationToken ct = default);
    Task<ProfileOperationResult<BuildingResponse>> CreateAsync(
        int actorId, string actorName, CreateBuildingRequest request, CancellationToken ct = default);
}

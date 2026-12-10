using BlueMoonApartementManagementConsole.BackEnd.Models.DTOs;
using BlueMoonApartementManagementConsole.BackEnd.Models.Enities;
using BlueMoonApartementManagementConsole.BackEnd.Repositories;
using Npgsql;

namespace BlueMoonApartementManagementConsole.BackEnd.Services;

public interface IBuildingService
{
    Task<IReadOnlyList<BuildingResponse>> GetAllAsync(CancellationToken ct = default);
    Task<ProfileOperationResult<BuildingResponse>> CreateAsync(
        int actorId, string actorName, CreateBuildingRequest request, CancellationToken ct = default);
}

public sealed class BuildingService(
    IBuildingRepository buildings, IAuditService audit, TimeProvider clock) : IBuildingService
{
    public async Task<IReadOnlyList<BuildingResponse>> GetAllAsync(CancellationToken ct = default) =>
        (await buildings.GetAllAsync(ct))
            .Select(b => new BuildingResponse(b.Id, b.Name))
            .ToList();

    public async Task<ProfileOperationResult<BuildingResponse>> CreateAsync(
        int actorId, string actorName, CreateBuildingRequest request, CancellationToken ct = default)
    {
        var name = request.Name.Trim();
        if (name.Length == 0)
            return new(ProfileStatus.Invalid, Message: "Tên tòa nhà không được để trống.");

        if (await buildings.NameExistsAsync(name, ct))
            return new(ProfileStatus.Conflict, Message: "Tên tòa nhà đã tồn tại.");

        var entity = new BuildingEntity { Name = name, CreatedAt = clock.GetUtcNow() };
        await buildings.AddAsync(entity, ct);
        try
        {
            await buildings.SaveChangesAsync(ct);
        }
        catch (Exception exception) when (IsUniqueViolation(exception))
        {
            return new(ProfileStatus.Conflict, Message: "Tên tòa nhà đã tồn tại.");
        }

        await audit.LogAsync(AuditAction.CreateBuilding, actorName, actorId,
            entity.Id.ToString(), $"Tạo tòa nhà {entity.Name}", ct);

        return new(ProfileStatus.Success, new BuildingResponse(entity.Id, entity.Name));
    }

    private static bool IsUniqueViolation(Exception exception)
    {
        for (Exception? current = exception; current is not null; current = current.InnerException)
        {
            if (current is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation })
                return true;
        }
        return false;
    }
}

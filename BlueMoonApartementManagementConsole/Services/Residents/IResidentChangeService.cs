using BlueMoonApartementManagementConsole.Models;
using BlueMoonApartementManagementConsole.Models.DTOs;
using BlueMoonApartementManagementConsole.Models.Entities;
using BlueMoonApartementManagementConsole.Repositories;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace BlueMoonApartementManagementConsole.Services;

public interface IResidentChangeService
{
    Task<HouseholdResidencyResponse?> GetHouseholdResidencyAsync(int householdId, CancellationToken ct = default);
    Task<ProfileOperationResult<HouseholdResidencyResponse>> RecordAsync(
        int actorId, string actorName, int householdId, RecordResidentChangeRequest request, CancellationToken ct = default);
}

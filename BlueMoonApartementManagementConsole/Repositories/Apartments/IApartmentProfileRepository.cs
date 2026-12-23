using BlueMoonApartementManagementConsole.Data;
using BlueMoonApartementManagementConsole.Infrastructure.Security;
using BlueMoonApartementManagementConsole.Models.DTOs;
using BlueMoonApartementManagementConsole.Models.Entities;
using Microsoft.EntityFrameworkCore;

namespace BlueMoonApartementManagementConsole.Repositories;

public interface IApartmentProfileRepository
{
    Task<List<ApartmentEntity>> GetApartmentsAsync(CancellationToken ct = default);
    Task<PagedResult<ApartmentListRow>> QueryApartmentsAsync(ApartmentListQuery query, CancellationToken ct = default);
    Task<ApartmentEntity?> GetApartmentByIdAsync(int id, bool tracking, CancellationToken ct = default);
    Task<BuildingEntity?> GetBuildingAsync(int id, CancellationToken ct = default);
    Task<HouseholdEntity?> GetHouseholdByApartmentIdAsync(int apartmentId, CancellationToken ct = default);
    Task<bool> HasActiveResidentsAsync(int apartmentId, CancellationToken ct = default);
    Task<HouseholdEntity?> GetHouseholdByIdAsync(int id, CancellationToken ct = default);
    Task<bool> ApartmentCodeExistsAsync(string code, int? exceptId = null, CancellationToken ct = default);
    Task<bool> HouseholdNumberExistsAsync(string number, int? exceptId = null, CancellationToken ct = default);
    Task<bool> ResidentIdentityExistsAsync(string identityNumber, int? exceptId = null, CancellationToken ct = default);
    Task AddApartmentAsync(ApartmentEntity apartment, CancellationToken ct = default);
    Task AddHouseholdAsync(HouseholdEntity household, CancellationToken ct = default);
    Task<List<ApartmentOwnershipEntity>> GetOwnershipsAsync(int apartmentId, CancellationToken ct = default);
    Task<ApartmentOwnershipEntity?> GetOwnershipByIdAsync(int apartmentId, int ownershipId, CancellationToken ct = default);
    Task<ResidentEntity?> GetResidentByIdAsync(int residentId, CancellationToken ct = default);
    Task<bool> ActiveOwnershipExistsAsync(int apartmentId, int residentId, CancellationToken ct = default);
    Task AddOwnershipAsync(ApartmentOwnershipEntity ownership, CancellationToken ct = default);
    Task SaveChangesAsync(CancellationToken ct = default);
}

using BlueMoonApartementManagementConsole.Models;
using BlueMoonApartementManagementConsole.Models.DTOs;
using BlueMoonApartementManagementConsole.Models.Entities;
using BlueMoonApartementManagementConsole.Repositories;
using Npgsql;
using Microsoft.EntityFrameworkCore;

namespace BlueMoonApartementManagementConsole.Services;

public interface IApartmentProfileService
{
    Task<IReadOnlyList<ApartmentProfileResponse>> GetApartmentsAsync(CancellationToken ct = default);
    Task<PagedResult<ApartmentListRow>> QueryApartmentsAsync(ApartmentListQuery query, CancellationToken ct = default);
    Task<ApartmentProfileResponse?> GetApartmentByIdAsync(int id, CancellationToken ct = default);
    Task<ProfileOperationResult<ApartmentProfileResponse>> CreateApartmentAsync(
        int actorId, string actorName, CreateApartmentRequest request, CancellationToken ct = default);
    Task<ProfileOperationResult<ApartmentProfileResponse>> UpdateApartmentAsync(
        int actorId, string actorName, int id, UpdateApartmentRequest request, CancellationToken ct = default);
    Task<ProfileOperationResult<ApartmentProfileResponse>> UpdateApartmentStatusAsync(
        int actorId, string actorName, int id, UpdateApartmentStatusRequest request, CancellationToken ct = default);
    Task<HouseholdProfileResponse?> GetHouseholdByIdAsync(int id, CancellationToken ct = default);
    Task<ProfileOperationResult<HouseholdProfileResponse>> CreateHouseholdAsync(
        int actorId, string actorName, int apartmentId, CreateHouseholdRequest request, CancellationToken ct = default);
    Task<ProfileOperationResult<HouseholdProfileResponse>> UpdateHouseholdAsync(
        int actorId, string actorName, int id, UpdateHouseholdRequest request, CancellationToken ct = default);
    Task<IReadOnlyList<ApartmentOwnershipResponse>> GetOwnershipsAsync(int apartmentId, CancellationToken ct = default);
    Task<ProfileOperationResult<ApartmentOwnershipResponse>> AddOwnershipAsync(
        int actorId, string actorName, int apartmentId, CreateApartmentOwnershipRequest request, CancellationToken ct = default);
    Task<ProfileOperationResult<ApartmentOwnershipResponse>> EndOwnershipAsync(
        int actorId, string actorName, int apartmentId, int ownershipId, CancellationToken ct = default);
}

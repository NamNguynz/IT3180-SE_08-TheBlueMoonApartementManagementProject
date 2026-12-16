using BlueMoonApartementManagementConsole.Models.DTOs;

namespace BlueMoonApartementManagementConsole.Services;

/// <summary>Quản lý bãi gửi xe, chỗ đỗ, loại xe và phương tiện của hộ (PBI-039). Mọi thao tác ghi đều có nhật ký.</summary>
public interface IParkingService
{
    // ===== Loại xe =====
    Task<IReadOnlyList<VehicleTypeResponse>> GetVehicleTypesAsync(CancellationToken ct = default);

    Task<ParkingOperationResult<VehicleTypeResponse>> CreateVehicleTypeAsync(
        int actorId, string actorName, CreateVehicleTypeRequest request, CancellationToken ct = default);

    Task<ParkingOperationResult<VehicleTypeResponse>> UpdateVehicleTypeAsync(
        int actorId, string actorName, int id, UpdateVehicleTypeRequest request, CancellationToken ct = default);

    // ===== Bãi và chỗ đỗ =====
    Task<IReadOnlyList<ParkingZoneSummary>> GetZonesAsync(CancellationToken ct = default);

    Task<ParkingZoneDetail?> GetZoneAsync(int id, CancellationToken ct = default);

    Task<ParkingOperationResult<ParkingZoneDetail>> CreateZoneAsync(
        int actorId, string actorName, CreateParkingZoneRequest request, CancellationToken ct = default);

    Task<ParkingOperationResult<IReadOnlyList<ParkingSlotResponse>>> UpdateSlotsAsync(
        int actorId, string actorName, int zoneId, UpdateParkingSlotsRequest request, CancellationToken ct = default);

    Task<ParkingOperationResult<ParkingSlotResponse>> AssignSlotAsync(
        int actorId, string actorName, int slotId, AssignParkingSlotRequest request, CancellationToken ct = default);

    // ===== Hạn mức và chỗ đỗ của hộ =====
    Task<IReadOnlyList<HouseholdParkingQuota>> GetHouseholdQuotasAsync(CancellationToken ct = default);

    Task<IReadOnlyList<HouseholdSlot>> GetHouseholdSlotsAsync(int householdId, CancellationToken ct = default);

    // ===== Phương tiện =====
    Task<IReadOnlyList<VehicleResponse>> GetVehiclesAsync(
        int? householdId, string? plate, CancellationToken ct = default);

    Task<ParkingOperationResult<VehicleResponse>> CreateVehicleAsync(
        int actorId, string actorName, CreateVehicleRequest request, CancellationToken ct = default);

    Task<ParkingOperationResult<VehicleResponse>> UpdateVehicleAsync(
        int actorId, string actorName, int id, UpdateVehicleRequest request, CancellationToken ct = default);

    Task<ParkingOperationResult<VehicleResponse>> StopVehicleAsync(
        int actorId, string actorName, int id, CancellationToken ct = default);
}

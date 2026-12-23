using BlueMoonApartementManagementConsole.Infrastructure;
using BlueMoonApartementManagementConsole.Models.DTOs;
using BlueMoonApartementManagementConsole.Models.Entities;
using BlueMoonApartementManagementConsole.Repositories;
using Microsoft.Extensions.Options;

namespace BlueMoonApartementManagementConsole.Services;

public sealed class ResidentParkingService(
    IParkingRepository repo,
    IAuditService audit,
    INotificationPublisher notifications,
    IOptions<ParkingOptions> options,
    TimeProvider clock) : IResidentParkingService
{
    private int MaxSlots => Math.Max(0, options.Value.MaxSlotsPerResident);

    public async Task<ResidentParkingResponse?> GetMyParkingAsync(int userId, CancellationToken ct = default)
    {
        var resident = await repo.GetResidentOfUserAsync(userId, ct);
        if (resident is null)
            return null;

        var vehicles = await repo.GetActiveVehiclesOfResidentAsync(resident.Id, ct);
        var slots = await repo.GetResidentSlotBoardAsync(ct);
        var types = (await repo.GetVehicleTypesAsync(ct))
            .Where(type => type.IsActive)
            .Select(type => new VehicleTypeResponse(type.Id, type.Name, type.RequiresPlate, type.IsActive))
            .ToList();

        return new ResidentParkingResponse(MaxSlots, vehicles.Count,
            vehicles.Select(Map).ToList(), slots, types);
    }

    public async Task<ParkingOperationResult<ResidentParkingVehicleResponse>> RegisterAsync(
        int userId, string actorName, RegisterResidentVehicleRequest request, CancellationToken ct = default)
    {
        var resident = await repo.GetResidentOfUserAsync(userId, ct);
        if (resident?.Household is null)
            return Fail(ParkingStatus.NotFound, "Tài khoản chưa được liên kết với nhân khẩu nào.");
        if (resident.ResidenceStatus == ResidenceStatus.DaChuyenDi)
            return Fail(ParkingStatus.Conflict, "Nhân khẩu đã chuyển đi, không đăng ký gửi xe được.");

        if (request.VehicleTypeId is not int vehicleTypeId || request.SlotId is not int slotId)
            return Fail(ParkingStatus.Invalid, "Vui lòng chọn loại xe và chỗ đỗ.");

        var type = await repo.GetVehicleTypeAsync(vehicleTypeId, ct);
        if (type is null)
            return Fail(ParkingStatus.Invalid, "Loại xe không tồn tại.");
        if (!type.IsActive)
            return Fail(ParkingStatus.Invalid, $"Loại xe {type.Name} đã ngừng sử dụng.");

        var (plate, plateError) = ParkingService.ResolvePlate(type, request.Plate);
        if (plateError is not null)
            return Fail(ParkingStatus.Invalid, plateError);
        if (plate is not null && await repo.PlateInUseAsync(plate, null, ct))
            return Fail(ParkingStatus.Conflict, "Biển số đã được đăng ký cho xe khác.");

        var slot = await repo.GetSlotAsync(slotId, ct);
        if (slot is null)
            return Fail(ParkingStatus.Invalid, "Chỗ đỗ không tồn tại.");
        if (slot.Status != ParkingSlotStatus.Trong)
            return Fail(ParkingStatus.Conflict, $"Chỗ {slot.Code} không còn trống.");
        if (await repo.SlotInUseAsync(slot.Id, null, ct))
            return Fail(ParkingStatus.Conflict, $"Chỗ {slot.Code} đã có xe khác sử dụng.");

        // Kiểm sớm để báo lỗi rõ; AddResidentVehicleWithinLimitAsync kiểm lại trong giao dịch
        var used = (await repo.GetActiveVehiclesOfResidentAsync(resident.Id, ct)).Count;
        if (used >= MaxSlots)
            return Fail(ParkingStatus.LimitExceeded, LimitMessage(used));

        var vehicle = new VehicleEntity
        {
            HouseholdId = resident.HouseholdId,
            ResidentId = resident.Id,
            VehicleTypeId = type.Id,
            Plate = plate,
            SlotId = slot.Id,
            IsActive = true,
            CreatedAt = clock.GetUtcNow()
        };

        var saved = await repo.AddResidentVehicleWithinLimitAsync(vehicle, MaxSlots, ct);
        if (saved == VehicleSaveResult.LimitExceeded)
            return Fail(ParkingStatus.LimitExceeded, LimitMessage(used));
        if (saved == VehicleSaveResult.Conflict)
            return Fail(ParkingStatus.Conflict,
                "Chỗ đỗ hoặc biển số vừa được người khác dùng. Vui lòng tải lại rồi thử lại.");

        await audit.LogAsync(AuditAction.CreateVehicle, actorName, userId, vehicle.Id.ToString(),
            $"Cư dân tự đăng ký xe {type.Name} cho hộ {resident.Household.HouseholdNumber}, chỗ {slot.Code}", ct);
        await notifications.NotifyManagementBoardAsync(
            "Bãi xe: cư dân đăng ký gửi xe",
            $"{actorName} đã đăng ký xe {type.Name} cho hộ {resident.Household.HouseholdNumber}, chỗ {slot.Code}.",
            userId, ct);

        return new(ParkingStatus.Success, Map(vehicle, type.Name, slot.Code));
    }

    public async Task<ParkingOperationResult<ResidentParkingVehicleResponse>> CancelAsync(
        int userId, string actorName, int vehicleId, CancellationToken ct = default)
    {
        var resident = await repo.GetResidentOfUserAsync(userId, ct);
        if (resident is null)
            return Fail(ParkingStatus.NotFound, "Tài khoản chưa được liên kết với nhân khẩu nào.");

        var vehicle = await repo.GetVehicleAsync(vehicleId, ct);
        // Xe của người khác coi như không tồn tại, không để lộ dữ liệu.
        if (vehicle is null || vehicle.ResidentId != resident.Id)
            return Fail(ParkingStatus.NotFound, "Không tìm thấy xe đang gửi của bạn.");
        if (!vehicle.IsActive)
            return Fail(ParkingStatus.Conflict, "Xe đã ngừng gửi từ trước.");

        var slotCode = vehicle.Slot?.Code;
        vehicle.IsActive = false;
        vehicle.SlotId = null;
        vehicle.Slot = null;
        await repo.SaveChangesAsync(ct);

        await audit.LogAsync(AuditAction.StopVehicle, actorName, userId, vehicle.Id.ToString(),
            $"Cư dân tự hủy gửi xe {vehicle.VehicleType.Name} của hộ {vehicle.Household.HouseholdNumber}", ct);
        await notifications.NotifyManagementBoardAsync(
            "Bãi xe: cư dân hủy gửi xe",
            $"{actorName} đã hủy gửi xe {vehicle.VehicleType.Name} của hộ {vehicle.Household.HouseholdNumber}" +
            (slotCode is null ? "." : $", trả chỗ {slotCode}."),
            userId, ct);

        return new(ParkingStatus.Success, Map(vehicle, vehicle.VehicleType.Name, slotCode));
    }

    private string LimitMessage(int used) =>
        $"Mỗi người chỉ được gửi tối đa {MaxSlots} chỗ; bạn đang dùng {used} chỗ.";

    private static ResidentParkingVehicleResponse Map(VehicleEntity vehicle) =>
        new(vehicle.Id, vehicle.VehicleType.Name, vehicle.Plate, vehicle.Slot?.Code, vehicle.CreatedAt);

    private static ResidentParkingVehicleResponse Map(VehicleEntity vehicle, string typeName, string? slotCode) =>
        new(vehicle.Id, typeName, vehicle.Plate, slotCode, vehicle.CreatedAt);

    private static ParkingOperationResult<ResidentParkingVehicleResponse> Fail(
        ParkingStatus status, string message) => new(status, default, message);
}

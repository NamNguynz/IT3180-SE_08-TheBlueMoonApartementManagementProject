using System.Text.RegularExpressions;
using BlueMoonApartementManagementConsole.Infrastructure.Validation;
using BlueMoonApartementManagementConsole.Models;
using BlueMoonApartementManagementConsole.Models.DTOs;
using BlueMoonApartementManagementConsole.Models.Entities;
using BlueMoonApartementManagementConsole.Repositories;
using Npgsql;

namespace BlueMoonApartementManagementConsole.Services;

public sealed class ParkingService(
    IParkingRepository repo,
    IAuditService audit,
    INotificationPublisher notifications,
    TimeProvider clock) : IParkingService
{
    private static readonly Regex ZoneCodeRegex = new("^[A-Z0-9]{1,10}$", RegexOptions.Compiled);

    // ===== Loại xe =====

    public async Task<IReadOnlyList<VehicleTypeResponse>> GetVehicleTypesAsync(CancellationToken ct = default) =>
        (await repo.GetVehicleTypesAsync(ct)).Select(MapType).ToList();

    public async Task<ParkingOperationResult<VehicleTypeResponse>> CreateVehicleTypeAsync(
        int actorId, string actorName, CreateVehicleTypeRequest request, CancellationToken ct = default)
    {
        if (request.RequiresPlate is not bool requiresPlate)
            return Fail<VehicleTypeResponse>(ParkingStatus.Invalid, "Thiếu thông tin yêu cầu biển số.");

        var name = request.Name.Trim();
        if (name.Length == 0)
            return Fail<VehicleTypeResponse>(ParkingStatus.Invalid, "Tên loại xe không được để trống.");

        if (await repo.VehicleTypeNameExistsAsync(name, null, ct))
            return Fail<VehicleTypeResponse>(ParkingStatus.Conflict, "Tên loại xe đã tồn tại.");

        var entity = new VehicleTypeEntity { Name = name, RequiresPlate = requiresPlate, IsActive = true };
        await repo.AddVehicleTypeAsync(entity, ct);
        try
        {
            await repo.SaveChangesAsync(ct);
        }
        catch (Exception exception) when (IsUniqueViolation(exception))
        {
            return Fail<VehicleTypeResponse>(ParkingStatus.Conflict, "Tên loại xe đã tồn tại.");
        }

        await audit.LogAsync(AuditAction.CreateVehicleType, actorName, actorId,
            entity.Id.ToString(), $"Thêm loại xe {entity.Name}", ct);
        await notifications.NotifyManagementBoardAsync(
            "Bãi xe: loại xe mới",
            $"{actorName} đã thêm loại xe {entity.Name}.",
            actorId, ct);
        return Ok(MapType(entity));
    }

    public async Task<ParkingOperationResult<VehicleTypeResponse>> UpdateVehicleTypeAsync(
        int actorId, string actorName, int id, UpdateVehicleTypeRequest request, CancellationToken ct = default)
    {
        if (request.RequiresPlate is not bool requiresPlate || request.IsActive is not bool isActive)
            return Fail<VehicleTypeResponse>(ParkingStatus.Invalid, "Thiếu thông tin yêu cầu biển số hoặc trạng thái sử dụng.");

        var name = request.Name.Trim();
        if (name.Length == 0)
            return Fail<VehicleTypeResponse>(ParkingStatus.Invalid, "Tên loại xe không được để trống.");

        var entity = await repo.GetVehicleTypeAsync(id, ct);
        if (entity is null)
            return Fail<VehicleTypeResponse>(ParkingStatus.NotFound, "Không tìm thấy loại xe.");

        if (await repo.VehicleTypeNameExistsAsync(name, id, ct))
            return Fail<VehicleTypeResponse>(ParkingStatus.Conflict, "Tên loại xe đã tồn tại.");

        entity.Name = name;
        entity.RequiresPlate = requiresPlate;
        entity.IsActive = isActive;
        try
        {
            await repo.SaveChangesAsync(ct);
        }
        catch (Exception exception) when (IsUniqueViolation(exception))
        {
            return Fail<VehicleTypeResponse>(ParkingStatus.Conflict, "Tên loại xe đã tồn tại.");
        }

        await audit.LogAsync(AuditAction.UpdateVehicleType, actorName, actorId,
            entity.Id.ToString(), $"Cập nhật loại xe {entity.Name}", ct);
        return Ok(MapType(entity));
    }

    // ===== Bãi và chỗ đỗ =====

    public Task<IReadOnlyList<ParkingZoneSummary>> GetZonesAsync(CancellationToken ct = default) =>
        repo.GetZoneSummariesAsync(ct);

    public async Task<ParkingZoneDetail?> GetZoneAsync(int id, CancellationToken ct = default)
    {
        var zone = await repo.GetZoneWithSlotsAsync(id, ct);
        return zone is null ? null : MapZone(zone);
    }

    public async Task<ParkingOperationResult<ParkingZoneDetail>> CreateZoneAsync(
        int actorId, string actorName, CreateParkingZoneRequest request, CancellationToken ct = default)
    {
        var code = request.Code.Trim().ToUpperInvariant();
        if (!ZoneCodeRegex.IsMatch(code))
            return Fail<ParkingZoneDetail>(ParkingStatus.Invalid, "Mã bãi chỉ gồm chữ cái, chữ số, tối đa 10 ký tự.");

        var name = request.Name.Trim();
        if (name.Length == 0)
            return Fail<ParkingZoneDetail>(ParkingStatus.Invalid, "Tên bãi không được để trống.");

        if (request.Rows is < 1 or > 50 || request.Cols is < 1 or > 50)
            return Fail<ParkingZoneDetail>(ParkingStatus.Invalid, "Số hàng và số cột phải từ 1 đến 50.");

        if (await repo.ZoneCodeExistsAsync(code, ct))
            return Fail<ParkingZoneDetail>(ParkingStatus.Conflict, "Mã bãi đã tồn tại.");

        var note = string.IsNullOrWhiteSpace(request.Note) ? null : request.Note.Trim();
        var zone = new ParkingZoneEntity
        {
            Code = code,
            Name = name,
            Rows = request.Rows,
            Cols = request.Cols,
            Note = note,
            CreatedAt = clock.GetUtcNow()
        };
        for (var row = 1; row <= request.Rows; row++)
        {
            for (var col = 1; col <= request.Cols; col++)
            {
                zone.Slots.Add(new ParkingSlotEntity
                {
                    Row = row,
                    Col = col,
                    Code = $"{code}-{row:00}-{col:00}",
                    Status = ParkingSlotStatus.Trong
                });
            }
        }

        await repo.AddZoneAsync(zone, ct);
        try
        {
            await repo.SaveChangesAsync(ct);
        }
        catch (Exception exception) when (IsUniqueViolation(exception))
        {
            return Fail<ParkingZoneDetail>(ParkingStatus.Conflict, "Mã bãi đã tồn tại.");
        }

        await audit.LogAsync(AuditAction.CreateParkingZone, actorName, actorId,
            zone.Id.ToString(), $"Tạo bãi {zone.Code} ({zone.Rows} × {zone.Cols} ô)", ct);
        await notifications.NotifyManagementBoardAsync(
            "Bãi xe: bãi mới",
            $"{actorName} đã tạo bãi {zone.Code} ({zone.Rows} × {zone.Cols} ô).",
            actorId, ct);
        return Ok(MapZone(zone));
    }

    public async Task<ParkingOperationResult<IReadOnlyList<ParkingSlotResponse>>> UpdateSlotsAsync(
        int actorId, string actorName, int zoneId, UpdateParkingSlotsRequest request, CancellationToken ct = default)
    {
        if (request.Status is not ParkingSlotStatus status)
            return Fail<IReadOnlyList<ParkingSlotResponse>>(ParkingStatus.Invalid, "Thiếu trạng thái mới của chỗ đỗ.");

        if (status == ParkingSlotStatus.DaGanHo)
            return Fail<IReadOnlyList<ParkingSlotResponse>>(ParkingStatus.Invalid,
                "Chỉ đổi được giữa ô trống và chỗ gửi xe. Gán chỗ cho hộ dùng chức năng gán hộ.");

        var zone = await repo.GetZoneAsync(zoneId, ct);
        if (zone is null)
            return Fail<IReadOnlyList<ParkingSlotResponse>>(ParkingStatus.NotFound, "Không tìm thấy bãi gửi xe.");

        var ids = (request.SlotIds ?? []).Distinct().ToList();
        if (ids.Count == 0)
            return Fail<IReadOnlyList<ParkingSlotResponse>>(ParkingStatus.Invalid, "Danh sách chỗ đỗ không được để trống.");

        var slots = await repo.GetSlotsAsync(zoneId, ids, ct);
        if (slots.Count != ids.Count)
            return Fail<IReadOnlyList<ParkingSlotResponse>>(ParkingStatus.Invalid, "Có chỗ đỗ không thuộc bãi này.");

        var assigned = slots.FirstOrDefault(s => s.Status == ParkingSlotStatus.DaGanHo);
        if (assigned is not null)
            return Fail<IReadOnlyList<ParkingSlotResponse>>(ParkingStatus.Conflict,
                $"Chỗ {assigned.Code} đã gán cho hộ, hãy bỏ gán trước khi đổi trạng thái.");

        foreach (var slot in slots)
            slot.Status = status;
        await repo.SaveChangesAsync(ct);

        await audit.LogAsync(AuditAction.UpdateParkingSlots, actorName, actorId,
            zone.Id.ToString(), $"Bãi {zone.Code}: {slots.Count} ô chuyển sang \"{ParkingLabels.LabelOf(status)}\"", ct);
        return Ok<IReadOnlyList<ParkingSlotResponse>>(slots.Select(s => MapSlot(s, null)).ToList());
    }

    public async Task<ParkingOperationResult<ParkingSlotResponse>> AssignSlotAsync(
        int actorId, string actorName, int slotId, AssignParkingSlotRequest request, CancellationToken ct = default)
    {
        var slot = await repo.GetSlotAsync(slotId, ct);
        if (slot is null)
            return Fail<ParkingSlotResponse>(ParkingStatus.NotFound, "Không tìm thấy chỗ đỗ.");

        // Bỏ gán
        if (request.HouseholdId is null)
        {
            if (slot.Status != ParkingSlotStatus.DaGanHo)
                return Ok(MapSlot(slot, null));

            if (await repo.SlotInUseAsync(slot.Id, null, ct))
                return Fail<ParkingSlotResponse>(ParkingStatus.Conflict,
                    $"Chỗ {slot.Code} đang có xe sử dụng, hãy ngừng gửi xe hoặc đổi chỗ cho xe trước.");

            var previous = slot.Household?.HouseholdNumber;
            slot.Status = ParkingSlotStatus.ChoGuiXe;
            slot.HouseholdId = null;
            await repo.SaveChangesAsync(ct);

            await audit.LogAsync(AuditAction.AssignParkingSlot, actorName, actorId,
                slot.Id.ToString(), $"Bỏ gán chỗ {slot.Code} khỏi hộ {previous}", ct);
            return Ok(MapSlot(slot, null));
        }

        // Gán cho hộ
        var householdId = request.HouseholdId.Value;
        if (slot.Status == ParkingSlotStatus.Trong)
            return Fail<ParkingSlotResponse>(ParkingStatus.Invalid, $"Ô {slot.Code} chưa được đánh dấu là chỗ gửi xe.");

        var householdNumber = await repo.GetHouseholdNumberAsync(householdId, ct);
        if (householdNumber is null)
            return Fail<ParkingSlotResponse>(ParkingStatus.Invalid, "Hộ gia đình không tồn tại.");

        if (slot.Status == ParkingSlotStatus.DaGanHo && slot.HouseholdId == householdId)
            return Ok(MapSlot(slot, householdNumber));

        if (slot.Status == ParkingSlotStatus.DaGanHo && await repo.SlotInUseAsync(slot.Id, null, ct))
            return Fail<ParkingSlotResponse>(ParkingStatus.Conflict,
                $"Chỗ {slot.Code} đang có xe của hộ khác sử dụng, không đổi hộ được.");

        slot.Status = ParkingSlotStatus.DaGanHo;
        slot.HouseholdId = householdId;
        await repo.SaveChangesAsync(ct);

        await audit.LogAsync(AuditAction.AssignParkingSlot, actorName, actorId,
            slot.Id.ToString(), $"Gán chỗ {slot.Code} cho hộ {householdNumber}", ct);
        return Ok(MapSlot(slot, householdNumber));
    }

    // ===== Phương tiện =====

    public async Task<IReadOnlyList<VehicleResponse>> GetVehiclesAsync(
        int? householdId, string? plate, CancellationToken ct = default) =>
        (await repo.GetVehiclesAsync(householdId, plate, ct))
            .Select(v => MapVehicle(v, v.Household.HouseholdNumber, v.VehicleType.Name, v.Slot?.Code))
            .ToList();

    public async Task<ParkingOperationResult<VehicleResponse>> CreateVehicleAsync(
        int actorId, string actorName, CreateVehicleRequest request, CancellationToken ct = default)
    {
        if (request.HouseholdId is not int householdId || request.VehicleTypeId is not int vehicleTypeId)
            return Fail<VehicleResponse>(ParkingStatus.Invalid, "Thiếu hộ gia đình hoặc loại xe.");

        var quota = await repo.GetHouseholdQuotaAsync(householdId, ct);
        if (quota is null)
            return Fail<VehicleResponse>(ParkingStatus.Invalid, "Hộ gia đình không tồn tại.");
        var householdNumber = quota.HouseholdNumber;

        var type = await repo.GetVehicleTypeAsync(vehicleTypeId, ct);
        if (type is null)
            return Fail<VehicleResponse>(ParkingStatus.Invalid, "Loại xe không tồn tại.");
        if (!type.IsActive)
            return Fail<VehicleResponse>(ParkingStatus.Invalid, $"Loại xe {type.Name} đã ngừng sử dụng.");

        var (plate, plateError) = ResolvePlate(type, request.Plate);
        if (plateError is not null)
            return Fail<VehicleResponse>(ParkingStatus.Invalid, plateError);
        if (plate is not null && await repo.PlateInUseAsync(plate, null, ct))
            return Fail<VehicleResponse>(ParkingStatus.Conflict, "Biển số đã được đăng ký cho xe khác.");

        var slotCheck = await CheckSlotAsync(request.SlotId, householdId, null, ct);
        if (slotCheck.Failure is not null)
            return Fail<VehicleResponse>(slotCheck.Failure.Value, slotCheck.Message!);

        // Kiểm sớm để báo lỗi rõ; AddVehicleWithinLimitAsync kiểm lại trong giao dịch
        if (quota.MemberCount == 0)
            return Fail<VehicleResponse>(ParkingStatus.Invalid,
                $"Hộ {householdNumber} không còn nhân khẩu nào đang cư trú, không đăng ký xe được.");
        if (quota.ActiveVehicles >= quota.Limit)
            return Fail<VehicleResponse>(ParkingStatus.LimitExceeded, LimitMessage(quota));

        var vehicle = new VehicleEntity
        {
            HouseholdId = householdId,
            VehicleTypeId = type.Id,
            Plate = plate,
            SlotId = slotCheck.Slot?.Id,
            IsActive = true,
            CreatedAt = clock.GetUtcNow()
        };
        var saved = await repo.AddVehicleWithinLimitAsync(vehicle, ct);
        if (saved == VehicleSaveResult.LimitExceeded)
        {
            var current = await repo.GetHouseholdQuotaAsync(householdId, ct);
            return Fail<VehicleResponse>(ParkingStatus.LimitExceeded, LimitMessage(current ?? quota));
        }
        if (saved == VehicleSaveResult.Conflict)
            return Fail<VehicleResponse>(ParkingStatus.Conflict,
                "Biển số, chỗ đỗ hoặc số xe của hộ vừa thay đổi. Vui lòng tải lại rồi thử lại.");

        // Nhật ký không ghi biển số (dữ liệu cá nhân, G6-7): chỉ Id xe, loại xe, số hộ khẩu, mã chỗ
        await audit.LogAsync(AuditAction.CreateVehicle, actorName, actorId, vehicle.Id.ToString(),
            $"Đăng ký xe {type.Name} cho hộ {householdNumber}{SlotNote(slotCheck.Slot)}", ct);
        await notifications.NotifyManagementBoardAsync(
            "Bãi xe: xe đăng ký mới",
            $"{actorName} đã đăng ký xe {type.Name} cho hộ {householdNumber}{SlotNote(slotCheck.Slot)}.",
            actorId, ct);
        return Ok(MapVehicle(vehicle, householdNumber, type.Name, slotCheck.Slot?.Code));
    }

    public async Task<ParkingOperationResult<VehicleResponse>> UpdateVehicleAsync(
        int actorId, string actorName, int id, UpdateVehicleRequest request, CancellationToken ct = default)
    {
        if (request.VehicleTypeId is not int vehicleTypeId)
            return Fail<VehicleResponse>(ParkingStatus.Invalid, "Thiếu loại xe.");

        var vehicle = await repo.GetVehicleAsync(id, ct);
        if (vehicle is null)
            return Fail<VehicleResponse>(ParkingStatus.NotFound, "Không tìm thấy phương tiện.");
        if (!vehicle.IsActive)
            return Fail<VehicleResponse>(ParkingStatus.Conflict, "Xe đã ngừng gửi, không sửa được.");

        var type = vehicleTypeId == vehicle.VehicleTypeId
            ? vehicle.VehicleType
            : await repo.GetVehicleTypeAsync(vehicleTypeId, ct);
        if (type is null)
            return Fail<VehicleResponse>(ParkingStatus.Invalid, "Loại xe không tồn tại.");
        if (type.Id != vehicle.VehicleTypeId && !type.IsActive)
            return Fail<VehicleResponse>(ParkingStatus.Invalid, $"Loại xe {type.Name} đã ngừng sử dụng.");

        var (plate, plateError) = ResolvePlate(type, request.Plate);
        if (plateError is not null)
            return Fail<VehicleResponse>(ParkingStatus.Invalid, plateError);
        if (plate is not null && await repo.PlateInUseAsync(plate, vehicle.Id, ct))
            return Fail<VehicleResponse>(ParkingStatus.Conflict, "Biển số đã được đăng ký cho xe khác.");

        var slotCheck = await CheckSlotAsync(request.SlotId, vehicle.HouseholdId, vehicle.Id, ct);
        if (slotCheck.Failure is not null)
            return Fail<VehicleResponse>(slotCheck.Failure.Value, slotCheck.Message!);

        vehicle.VehicleTypeId = type.Id;
        vehicle.VehicleType = type;
        vehicle.Plate = plate;
        vehicle.SlotId = slotCheck.Slot?.Id;
        vehicle.Slot = slotCheck.Slot;
        try
        {
            await repo.SaveChangesAsync(ct);
        }
        catch (Exception exception) when (IsUniqueViolation(exception))
        {
            return Fail<VehicleResponse>(ParkingStatus.Conflict, "Biển số hoặc chỗ đỗ đã được dùng cho xe khác.");
        }

        await audit.LogAsync(AuditAction.UpdateVehicle, actorName, actorId, vehicle.Id.ToString(),
            $"Cập nhật xe {type.Name} của hộ {vehicle.Household.HouseholdNumber}{SlotNote(slotCheck.Slot)}", ct);
        return Ok(MapVehicle(vehicle, vehicle.Household.HouseholdNumber, type.Name, slotCheck.Slot?.Code));
    }

    public async Task<ParkingOperationResult<VehicleResponse>> StopVehicleAsync(
        int actorId, string actorName, int id, CancellationToken ct = default)
    {
        var vehicle = await repo.GetVehicleAsync(id, ct);
        if (vehicle is null)
            return Fail<VehicleResponse>(ParkingStatus.NotFound, "Không tìm thấy phương tiện.");
        if (!vehicle.IsActive)
            return Fail<VehicleResponse>(ParkingStatus.Conflict, "Xe đã ngừng gửi từ trước.");

        vehicle.IsActive = false;
        vehicle.SlotId = null;
        vehicle.Slot = null;
        await repo.SaveChangesAsync(ct);

        await audit.LogAsync(AuditAction.StopVehicle, actorName, actorId, vehicle.Id.ToString(),
            $"Ngừng gửi xe {vehicle.VehicleType.Name} của hộ {vehicle.Household.HouseholdNumber}", ct);
        return Ok(MapVehicle(vehicle, vehicle.Household.HouseholdNumber, vehicle.VehicleType.Name, null));
    }

    public Task<IReadOnlyList<HouseholdParkingQuota>> GetHouseholdQuotasAsync(CancellationToken ct = default) =>
        repo.GetHouseholdQuotasAsync(ct);

    public Task<IReadOnlyList<HouseholdSlot>> GetHouseholdSlotsAsync(int householdId, CancellationToken ct = default) =>
        repo.GetHouseholdSlotsAsync(householdId, ct);

    // ===== Kiểm tra dùng chung =====

    /// <summary>Chuẩn hóa biển số theo loại xe: loại cần biển thì bắt buộc, có nhập thì phải đúng định dạng.</summary>
    internal static (string? Plate, string? Error) ResolvePlate(VehicleTypeEntity type, string? raw)
    {
        var normalized = PlateRules.Normalize(raw);
        if (normalized.Length == 0)
            return type.RequiresPlate ? (null, $"Loại xe {type.Name} bắt buộc có biển số.") : (null, null);

        return PlateRules.IsValid(normalized)
            ? (normalized, null)
            : (null, "Biển số không đúng định dạng (ví dụ 29A12345).");
    }

    private sealed record SlotCheck(ParkingSlotEntity? Slot, ParkingStatus? Failure = null, string? Message = null);

    /// <summary>Chỗ đỗ của xe phải tồn tại, đã gán cho đúng hộ của xe và chưa có xe khác dùng.</summary>
    private async Task<SlotCheck> CheckSlotAsync(
        int? slotId, int householdId, int? exceptVehicleId, CancellationToken ct)
    {
        if (slotId is null)
            return new SlotCheck(null);

        var slot = await repo.GetSlotAsync(slotId.Value, ct);
        if (slot is null)
            return new SlotCheck(null, ParkingStatus.Invalid, "Chỗ đỗ không tồn tại.");
        if (slot.Status != ParkingSlotStatus.DaGanHo || slot.HouseholdId != householdId)
            return new SlotCheck(null, ParkingStatus.Invalid, $"Chỗ {slot.Code} chưa được gán cho hộ này.");
        if (await repo.SlotInUseAsync(slot.Id, exceptVehicleId, ct))
            return new SlotCheck(null, ParkingStatus.Conflict, $"Chỗ {slot.Code} đã có xe khác sử dụng.");

        return new SlotCheck(slot);
    }

    private static string LimitMessage(HouseholdParkingQuota quota) =>
        $"Hộ {quota.HouseholdNumber} có {quota.MemberCount} nhân khẩu nên được gửi tối đa {quota.Limit} xe; " +
        $"đang có {quota.ActiveVehicles} xe.";

    private static string SlotNote(ParkingSlotEntity? slot) => slot is null ? string.Empty : $", chỗ {slot.Code}";

    private static bool IsUniqueViolation(Exception exception)
    {
        for (Exception? current = exception; current is not null; current = current.InnerException)
        {
            if (current is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation })
                return true;
        }
        return false;
    }

    // ===== Ánh xạ =====

    private static ParkingOperationResult<T> Ok<T>(T data) => new(ParkingStatus.Success, data);

    private static ParkingOperationResult<T> Fail<T>(ParkingStatus status, string message) =>
        new(status, default, message);

    private static VehicleTypeResponse MapType(VehicleTypeEntity t) =>
        new(t.Id, t.Name, t.RequiresPlate, t.IsActive);

    private static ParkingSlotResponse MapSlot(ParkingSlotEntity s, string? householdNumber) =>
        new(s.Id, s.Row, s.Col, s.Code, s.Status, s.HouseholdId, householdNumber ?? s.Household?.HouseholdNumber);

    private static ParkingZoneDetail MapZone(ParkingZoneEntity z) =>
        new(z.Id, z.Code, z.Name, z.Rows, z.Cols, z.Note,
            z.Slots.OrderBy(s => s.Row).ThenBy(s => s.Col).Select(s => MapSlot(s, null)).ToList());

    private static VehicleResponse MapVehicle(
        VehicleEntity v, string householdNumber, string typeName, string? slotCode) =>
        new(v.Id, v.HouseholdId, householdNumber, v.VehicleTypeId, typeName, v.Plate,
            v.SlotId, slotCode, v.IsActive, v.CreatedAt);
}

using BlueMoonApartementManagementConsole.Infrastructure.Validation;
using BlueMoonApartementManagementConsole.Models.DTOs;
using BlueMoonApartementManagementConsole.Models.Entities;
using BlueMoonApartementManagementConsole.Repositories;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace BlueMoonApartementManagementConsole.Tests.Fakes;

/// <summary>
/// Kho dữ liệu gửi xe trong bộ nhớ cho unit test service. Service sửa trực tiếp entity đang theo dõi nên SaveChanges không làm gì;
/// biển số so sánh theo bản chuẩn hóa, thay cho hash của repository thật (hash được kiểm ở test tích hợp).
/// </summary>
public sealed class FakeParkingRepository : IParkingRepository
{
    private int _nextTypeId = 1;
    private int _nextZoneId = 1;
    private int _nextSlotId = 1;
    private int _nextVehicleId = 1;

    public List<VehicleTypeEntity> Types { get; } = [];
    public List<ParkingZoneEntity> Zones { get; } = [];
    public List<VehicleEntity> Vehicles { get; } = [];

    /// <summary>Nhân khẩu gắn tài khoản (UserId) để test phần cư dân tự đăng ký.</summary>
    public List<ResidentEntity> Residents { get; } = [];

    /// <summary>Hộ tồn tại: Id → số hộ khẩu.</summary>
    public Dictionary<int, string> Households { get; } = [];

    /// <summary>Id hộ → số nhân khẩu đang cư trú (không tính người đã chuyển đi).</summary>
    public Dictionary<int, int> Members { get; } = [];

    /// <summary>Đặt giá trị khác Saved cho lần lưu xe kế tiếp, như khi người khác ghi cùng lúc.</summary>
    public VehicleSaveResult? NextAddResult { get; set; }

    /// <summary>Đặt một ngoại lệ vi phạm unique (23505) cho lần SaveChanges kế tiếp, như khi hai người lưu cùng lúc.</summary>
    public bool FailNextSaveWithUniqueViolation { get; set; }

    public IEnumerable<ParkingSlotEntity> Slots => Zones.SelectMany(z => z.Slots);

    public VehicleTypeEntity AddType(string name, bool requiresPlate, bool isActive = true)
    {
        var type = new VehicleTypeEntity { Id = _nextTypeId++, Name = name, RequiresPlate = requiresPlate, IsActive = isActive };
        Types.Add(type);
        return type;
    }

    // ===== Loại xe =====

    public Task<IReadOnlyList<VehicleTypeEntity>> GetVehicleTypesAsync(CancellationToken ct = default) =>
        Task.FromResult<IReadOnlyList<VehicleTypeEntity>>(Types.OrderBy(t => t.Id).ToList());

    public Task<VehicleTypeEntity?> GetVehicleTypeAsync(int id, CancellationToken ct = default) =>
        Task.FromResult(Types.FirstOrDefault(t => t.Id == id));

    public Task<bool> VehicleTypeNameExistsAsync(string name, int? exceptId, CancellationToken ct = default) =>
        Task.FromResult(Types.Any(t => t.Id != exceptId && string.Equals(t.Name, name, StringComparison.OrdinalIgnoreCase)));

    public Task AddVehicleTypeAsync(VehicleTypeEntity entity, CancellationToken ct = default)
    {
        entity.Id = _nextTypeId++;
        Types.Add(entity);
        return Task.CompletedTask;
    }

    // ===== Bãi và chỗ đỗ =====

    public Task<IReadOnlyList<ParkingZoneSummary>> GetZoneSummariesAsync(CancellationToken ct = default) =>
        Task.FromResult<IReadOnlyList<ParkingZoneSummary>>(Zones.OrderBy(z => z.Code).Select(z => new ParkingZoneSummary(
            z.Id, z.Code, z.Name, z.Rows, z.Cols, z.Note,
            z.Slots.Count(s => s.Status != ParkingSlotStatus.Trong),
            z.Slots.Count(s => s.Status == ParkingSlotStatus.DaGanHo))).ToList());

    public Task<ParkingZoneEntity?> GetZoneWithSlotsAsync(int id, CancellationToken ct = default) =>
        Task.FromResult(Zones.FirstOrDefault(z => z.Id == id));

    public Task<ParkingZoneEntity?> GetZoneAsync(int id, CancellationToken ct = default) =>
        Task.FromResult(Zones.FirstOrDefault(z => z.Id == id));

    public Task<bool> ZoneCodeExistsAsync(string code, CancellationToken ct = default) =>
        Task.FromResult(Zones.Any(z => z.Code == code));

    public Task AddZoneAsync(ParkingZoneEntity zone, CancellationToken ct = default)
    {
        zone.Id = _nextZoneId++;
        foreach (var slot in zone.Slots)
        {
            slot.Id = _nextSlotId++;
            slot.ZoneId = zone.Id;
            slot.Zone = zone;
        }
        Zones.Add(zone);
        return Task.CompletedTask;
    }

    public Task<IReadOnlyList<ParkingSlotEntity>> GetSlotsAsync(
        int zoneId, IReadOnlyCollection<int> ids, CancellationToken ct = default) =>
        Task.FromResult<IReadOnlyList<ParkingSlotEntity>>(
            Slots.Where(s => s.ZoneId == zoneId && ids.Contains(s.Id)).OrderBy(s => s.Row).ThenBy(s => s.Col).ToList());

    public Task<ParkingSlotEntity?> GetSlotAsync(int id, CancellationToken ct = default)
    {
        var slot = Slots.FirstOrDefault(s => s.Id == id);
        if (slot is { HouseholdId: int hid } && Households.TryGetValue(hid, out var number))
            slot.Household = new HouseholdEntity { Id = hid, HouseholdNumber = number };
        return Task.FromResult(slot);
    }

    public Task<bool> SlotInUseAsync(int slotId, int? exceptVehicleId, CancellationToken ct = default) =>
        Task.FromResult(Vehicles.Any(v => v.SlotId == slotId && v.Id != exceptVehicleId));

    // ===== Hạn mức và chỗ đỗ của hộ =====

    public Task<IReadOnlyList<HouseholdParkingQuota>> GetHouseholdQuotasAsync(CancellationToken ct = default) =>
        Task.FromResult<IReadOnlyList<HouseholdParkingQuota>>(
            Households.OrderBy(h => h.Value).Select(h => Quota(h.Key)).ToList());

    public Task<HouseholdParkingQuota?> GetHouseholdQuotaAsync(int householdId, CancellationToken ct = default) =>
        Task.FromResult(Households.ContainsKey(householdId) ? Quota(householdId) : null);

    public Task<IReadOnlyList<HouseholdSlot>> GetHouseholdSlotsAsync(int householdId, CancellationToken ct = default) =>
        Task.FromResult<IReadOnlyList<HouseholdSlot>>(Slots
            .Where(s => s.HouseholdId == householdId)
            .OrderBy(s => s.Code)
            .Select(s => new HouseholdSlot(s.Id, s.Code, Vehicles.FirstOrDefault(v => v.SlotId == s.Id)?.Id))
            .ToList());

    private HouseholdParkingQuota Quota(int id) => new(
        id, Households[id], "CH-" + id, Members.GetValueOrDefault(id),
        Vehicles.Count(v => v.HouseholdId == id && v.IsActive));

    // ===== Hộ =====

    public Task<string?> GetHouseholdNumberAsync(int householdId, CancellationToken ct = default) =>
        Task.FromResult(Households.TryGetValue(householdId, out var number) ? number : null);

    // ===== Phương tiện =====

    public Task<IReadOnlyList<VehicleEntity>> GetVehiclesAsync(int? householdId, string? plate, CancellationToken ct = default)
    {
        var wanted = PlateRules.Normalize(plate);
        return Task.FromResult<IReadOnlyList<VehicleEntity>>(Vehicles
            .Where(v => householdId is null || v.HouseholdId == householdId)
            .Where(v => wanted.Length == 0 || v.Plate == wanted)
            .Select(Link)
            .OrderBy(v => v.Id)
            .ToList());
    }

    public Task<VehicleEntity?> GetVehicleAsync(int id, CancellationToken ct = default)
    {
        var vehicle = Vehicles.FirstOrDefault(v => v.Id == id);
        return Task.FromResult(vehicle is null ? null : Link(vehicle));
    }

    public Task<bool> PlateInUseAsync(string plate, int? exceptVehicleId, CancellationToken ct = default) =>
        Task.FromResult(Vehicles.Any(v => v.IsActive && v.Id != exceptVehicleId && v.Plate == PlateRules.Normalize(plate)));

    public Task<VehicleSaveResult> AddVehicleWithinLimitAsync(VehicleEntity vehicle, CancellationToken ct = default)
    {
        if (NextAddResult is { } forced)
        {
            NextAddResult = null;
            return Task.FromResult(forced);
        }
        if (Quota(vehicle.HouseholdId) is var quota && quota.ActiveVehicles >= quota.Limit)
            return Task.FromResult(VehicleSaveResult.LimitExceeded);

        vehicle.Id = _nextVehicleId++;
        Vehicles.Add(vehicle);
        return Task.FromResult(VehicleSaveResult.Saved);
    }

    public Task SaveChangesAsync(CancellationToken ct = default)
    {
        if (FailNextSaveWithUniqueViolation)
        {
            FailNextSaveWithUniqueViolation = false;
            throw new DbUpdateException("lưu thất bại",
                new PostgresException("duplicate key", "ERROR", "ERROR", PostgresErrorCodes.UniqueViolation));
        }
        return Task.CompletedTask;
    }

    // ===== Cư dân tự chọn chỗ gửi xe =====

    public Task<ResidentEntity?> GetResidentOfUserAsync(int userId, CancellationToken ct = default) =>
        Task.FromResult(Residents.FirstOrDefault(r => r.UserId == userId));

    public Task<IReadOnlyList<ResidentParkingSlotResponse>> GetResidentSlotBoardAsync(CancellationToken ct = default) =>
        Task.FromResult<IReadOnlyList<ResidentParkingSlotResponse>>(Slots
            .OrderBy(s => s.Zone.Code).ThenBy(s => s.Row).ThenBy(s => s.Col)
            .Select(s => new ResidentParkingSlotResponse(
                s.Id, s.Zone.Code, s.Zone.Name, s.Row, s.Col, s.Code,
                s.Status == ParkingSlotStatus.Trong && Vehicles.All(v => v.SlotId != s.Id)))
            .ToList());

    public Task<IReadOnlyList<VehicleEntity>> GetActiveVehiclesOfResidentAsync(
        int residentId, CancellationToken ct = default) =>
        Task.FromResult<IReadOnlyList<VehicleEntity>>(Vehicles
            .Where(v => v.ResidentId == residentId && v.IsActive)
            .Select(Link)
            .OrderBy(v => v.Id)
            .ToList());

    public Task<VehicleSaveResult> AddResidentVehicleWithinLimitAsync(
        VehicleEntity vehicle, int maxSlots, CancellationToken ct = default)
    {
        if (NextAddResult is { } forced)
        {
            NextAddResult = null;
            return Task.FromResult(forced);
        }
        var residentId = vehicle.ResidentId!.Value;
        if (Vehicles.Count(v => v.ResidentId == residentId && v.IsActive) >= maxSlots)
            return Task.FromResult(VehicleSaveResult.LimitExceeded);
        if (vehicle.SlotId is int slotId && Vehicles.Any(v => v.SlotId == slotId))
            return Task.FromResult(VehicleSaveResult.Conflict);

        vehicle.Id = _nextVehicleId++;
        Vehicles.Add(vehicle);
        return Task.FromResult(VehicleSaveResult.Saved);
    }

    /// <summary>Điền navigation như khi repository thật Include.</summary>
    private VehicleEntity Link(VehicleEntity v)
    {
        v.VehicleType = Types.First(t => t.Id == v.VehicleTypeId);
        v.Household = new HouseholdEntity { Id = v.HouseholdId, HouseholdNumber = Households[v.HouseholdId] };
        v.Slot = v.SlotId is int sid ? Slots.FirstOrDefault(s => s.Id == sid) : null;
        return v;
    }
}

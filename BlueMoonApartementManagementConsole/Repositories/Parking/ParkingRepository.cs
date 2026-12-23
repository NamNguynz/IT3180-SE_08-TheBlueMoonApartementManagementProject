using System.Data;
using BlueMoonApartementManagementConsole.Data;
using BlueMoonApartementManagementConsole.Infrastructure.Security;
using BlueMoonApartementManagementConsole.Infrastructure.Validation;
using BlueMoonApartementManagementConsole.Models.DTOs;
using BlueMoonApartementManagementConsole.Models.Entities;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace BlueMoonApartementManagementConsole.Repositories;

public sealed class ParkingRepository(AppDbContext db, IPersonalDataEncryptor personalData) : IParkingRepository
{
    // ===== Loại xe =====

    public async Task<IReadOnlyList<VehicleTypeEntity>> GetVehicleTypesAsync(CancellationToken ct = default) =>
        await db.VehicleTypes.AsNoTracking().OrderBy(t => t.Id).ToListAsync(ct);

    public Task<VehicleTypeEntity?> GetVehicleTypeAsync(int id, CancellationToken ct = default) =>
        db.VehicleTypes.FirstOrDefaultAsync(t => t.Id == id, ct);

    // So khớp không phân biệt hoa thường; unique index của DB thì phân biệt hoa thường.
    public Task<bool> VehicleTypeNameExistsAsync(string name, int? exceptId, CancellationToken ct = default)
    {
        var key = name.ToLower();
        return db.VehicleTypes.AnyAsync(t => t.Name.ToLower() == key && (exceptId == null || t.Id != exceptId), ct);
    }

    public async Task AddVehicleTypeAsync(VehicleTypeEntity entity, CancellationToken ct = default) =>
        await db.VehicleTypes.AddAsync(entity, ct);

    // ===== Bãi và chỗ đỗ =====

    public async Task<IReadOnlyList<ParkingZoneSummary>> GetZoneSummariesAsync(CancellationToken ct = default) =>
        await db.ParkingZones.AsNoTracking()
            .OrderBy(z => z.Code)
            .Select(z => new ParkingZoneSummary(
                z.Id, z.Code, z.Name, z.Rows, z.Cols, z.Note,
                z.Slots.Count(s => s.Status != ParkingSlotStatus.Trong),
                z.Slots.Count(s => s.Status == ParkingSlotStatus.DaGanHo)))
            .ToListAsync(ct);

    public Task<ParkingZoneEntity?> GetZoneWithSlotsAsync(int id, CancellationToken ct = default) =>
        db.ParkingZones.AsNoTracking()
            .Include(z => z.Slots.OrderBy(s => s.Row).ThenBy(s => s.Col))
                .ThenInclude(s => s.Household)
            .FirstOrDefaultAsync(z => z.Id == id, ct);

    public Task<ParkingZoneEntity?> GetZoneAsync(int id, CancellationToken ct = default) =>
        db.ParkingZones.FirstOrDefaultAsync(z => z.Id == id, ct);

    public Task<bool> ZoneCodeExistsAsync(string code, CancellationToken ct = default) =>
        db.ParkingZones.AnyAsync(z => z.Code == code, ct);

    public async Task AddZoneAsync(ParkingZoneEntity zone, CancellationToken ct = default) =>
        await db.ParkingZones.AddAsync(zone, ct);

    public async Task<IReadOnlyList<ParkingSlotEntity>> GetSlotsAsync(
        int zoneId, IReadOnlyCollection<int> ids, CancellationToken ct = default) =>
        await db.ParkingSlots
            .Where(s => s.ZoneId == zoneId && ids.Contains(s.Id))
            .OrderBy(s => s.Row).ThenBy(s => s.Col)
            .ToListAsync(ct);

    public Task<ParkingSlotEntity?> GetSlotAsync(int id, CancellationToken ct = default) =>
        db.ParkingSlots.Include(s => s.Household).FirstOrDefaultAsync(s => s.Id == id, ct);

    public Task<bool> SlotInUseAsync(int slotId, int? exceptVehicleId, CancellationToken ct = default) =>
        db.Vehicles.AnyAsync(v => v.SlotId == slotId && (exceptVehicleId == null || v.Id != exceptVehicleId), ct);

    // ===== Hạn mức và chỗ đỗ của hộ =====

    public async Task<IReadOnlyList<HouseholdParkingQuota>> GetHouseholdQuotasAsync(CancellationToken ct = default) =>
        await QuotaQuery(db.Households.AsNoTracking().OrderBy(h => h.HouseholdNumber)).ToListAsync(ct);

    public Task<HouseholdParkingQuota?> GetHouseholdQuotaAsync(int householdId, CancellationToken ct = default) =>
        QuotaQuery(db.Households.AsNoTracking().Where(h => h.Id == householdId)).FirstOrDefaultAsync(ct);

    // Đếm nhân khẩu giống phí theo nhân khẩu (BillingPeriodRepository): mọi người trừ đã chuyển đi
    private IQueryable<HouseholdParkingQuota> QuotaQuery(IQueryable<HouseholdEntity> households) =>
        households.Select(h => new HouseholdParkingQuota(
            h.Id,
            h.HouseholdNumber,
            h.Apartment.Code,
            h.Residents.Count(r => r.ResidenceStatus != ResidenceStatus.DaChuyenDi),
            db.Vehicles.Count(v => v.HouseholdId == h.Id && v.IsActive)));

    public async Task<IReadOnlyList<HouseholdSlot>> GetHouseholdSlotsAsync(int householdId, CancellationToken ct = default) =>
        await db.ParkingSlots.AsNoTracking()
            .Where(s => s.HouseholdId == householdId)
            .OrderBy(s => s.Code)
            .Select(s => new HouseholdSlot(
                s.Id,
                s.Code,
                db.Vehicles.Where(v => v.SlotId == s.Id).Select(v => (int?)v.Id).FirstOrDefault()))
            .ToListAsync(ct);

    // ===== Hộ (chỉ đọc) =====

    public Task<string?> GetHouseholdNumberAsync(int householdId, CancellationToken ct = default) =>
        db.Households.AsNoTracking()
            .Where(h => h.Id == householdId)
            .Select(h => (string?)h.HouseholdNumber)
            .FirstOrDefaultAsync(ct);

    // ===== Phương tiện =====

    public async Task<IReadOnlyList<VehicleEntity>> GetVehiclesAsync(
        int? householdId, string? plate, CancellationToken ct = default)
    {
        var query = db.Vehicles.AsNoTracking()
            .Include(v => v.VehicleType)
            .Include(v => v.Household)
            .Include(v => v.Slot)
            .AsQueryable();

        if (householdId is int hid)
            query = query.Where(v => v.HouseholdId == hid);

        // Biển số mã hóa không tìm một phần được: chuẩn hóa rồi so hash, chỉ khớp đủ cả biển
        if (!string.IsNullOrWhiteSpace(plate))
        {
            var hash = personalData.HashPlate(plate);
            query = query.Where(v => v.PlateHash == hash);
        }

        return await query.OrderBy(v => v.Id).ToListAsync(ct);
    }

    public Task<VehicleEntity?> GetVehicleAsync(int id, CancellationToken ct = default) =>
        db.Vehicles
            .Include(v => v.VehicleType)
            .Include(v => v.Household)
            .Include(v => v.Slot)
            .FirstOrDefaultAsync(v => v.Id == id, ct);

    public Task<bool> PlateInUseAsync(string plate, int? exceptVehicleId, CancellationToken ct = default)
    {
        var hash = personalData.HashPlate(plate);
        return db.Vehicles.AnyAsync(
            v => v.IsActive && v.PlateHash == hash && (exceptVehicleId == null || v.Id != exceptVehicleId), ct);
    }

    public async Task<VehicleSaveResult> AddVehicleWithinLimitAsync(VehicleEntity vehicle, CancellationToken ct = default)
    {
        // Serializable: đếm rồi mới thêm trong cùng giao dịch. Hai BQT đăng ký cùng lúc cho một hộ thì PostgreSQL hủy một bên.
        await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct);
        try
        {
            var members = await db.Residents.CountAsync(
                r => r.HouseholdId == vehicle.HouseholdId && r.ResidenceStatus != ResidenceStatus.DaChuyenDi, ct);
            var active = await db.Vehicles.CountAsync(v => v.HouseholdId == vehicle.HouseholdId && v.IsActive, ct);
            if (active >= ParkingRules.VehicleLimit(members))
                return VehicleSaveResult.LimitExceeded; // giao dịch chưa commit, dispose sẽ rollback

            db.Vehicles.Add(vehicle);
            await db.SaveChangesAsync(ct);
            await transaction.CommitAsync(ct);
            return VehicleSaveResult.Saved;
        }
        catch (Exception exception) when (IsWriteRace(exception))
        {
            // Bỏ theo dõi để lần SaveChanges sau (vd ghi nhật ký) không chèn lại xe bị hủy
            db.Entry(vehicle).State = EntityState.Detached;
            return VehicleSaveResult.Conflict;
        }
    }

    private static bool IsWriteRace(Exception exception)
    {
        for (Exception? current = exception; current is not null; current = current.InnerException)
        {
            if (current is PostgresException
                {
                    SqlState: PostgresErrorCodes.SerializationFailure or PostgresErrorCodes.UniqueViolation
                })
                return true;
        }
        return false;
    }

    // ===== Cư dân tự chọn chỗ gửi xe =====

    public Task<ResidentEntity?> GetResidentOfUserAsync(int userId, CancellationToken ct = default) =>
        db.Residents.Include(r => r.Household).FirstOrDefaultAsync(r => r.UserId == userId, ct);

    public async Task<IReadOnlyList<ResidentParkingSlotResponse>> GetResidentSlotBoardAsync(
        CancellationToken ct = default) =>
        await db.ParkingSlots.AsNoTracking()
            .OrderBy(s => s.Zone.Code).ThenBy(s => s.Row).ThenBy(s => s.Col)
            .Select(s => new ResidentParkingSlotResponse(
                s.Id, s.Zone.Code, s.Zone.Name, s.Row, s.Col, s.Code,
                s.Status == ParkingSlotStatus.Trong && !db.Vehicles.Any(v => v.SlotId == s.Id)))
            .ToListAsync(ct);

    public async Task<IReadOnlyList<VehicleEntity>> GetActiveVehiclesOfResidentAsync(
        int residentId, CancellationToken ct = default) =>
        await db.Vehicles.AsNoTracking()
            .Include(v => v.VehicleType)
            .Include(v => v.Slot)
            .Where(v => v.ResidentId == residentId && v.IsActive)
            .OrderBy(v => v.Id)
            .ToListAsync(ct);

    public async Task<VehicleSaveResult> AddResidentVehicleWithinLimitAsync(
        VehicleEntity vehicle, int maxSlots, CancellationToken ct = default)
    {
        // Serializable: đếm hạn mức và kiểm ô trống rồi mới thêm trong cùng giao dịch.
        await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct);
        try
        {
            var residentId = vehicle.ResidentId!.Value;
            var active = await db.Vehicles.CountAsync(v => v.ResidentId == residentId && v.IsActive, ct);
            if (active >= maxSlots)
                return VehicleSaveResult.LimitExceeded;

            if (vehicle.SlotId is int slotId)
            {
                var slotFree = await db.ParkingSlots.AnyAsync(
                                    s => s.Id == slotId && s.Status == ParkingSlotStatus.Trong, ct)
                                && !await db.Vehicles.AnyAsync(v => v.SlotId == slotId, ct);
                if (!slotFree)
                    return VehicleSaveResult.Conflict;
            }

            db.Vehicles.Add(vehicle);
            await db.SaveChangesAsync(ct);
            await transaction.CommitAsync(ct);
            return VehicleSaveResult.Saved;
        }
        catch (Exception exception) when (IsWriteRace(exception))
        {
            db.Entry(vehicle).State = EntityState.Detached;
            return VehicleSaveResult.Conflict;
        }
    }

    public Task SaveChangesAsync(CancellationToken ct = default) => db.SaveChangesAsync(ct);
}

using BlueMoonApartementManagementConsole.Models.DTOs;
using BlueMoonApartementManagementConsole.Models.Entities;

namespace BlueMoonApartementManagementConsole.Repositories;

/// <summary>
/// Truy cập dữ liệu gửi xe (PBI-039). Module Parking sở hữu vehicle_types, parking_zones, parking_slots, vehicles;
/// bảng hộ chỉ được đọc (RX1). Các hàm trả entity để theo dõi (tracking) dùng cho thao tác sửa.
/// </summary>
public interface IParkingRepository
{
    // ===== Loại xe =====
    Task<IReadOnlyList<VehicleTypeEntity>> GetVehicleTypesAsync(CancellationToken ct = default);
    Task<VehicleTypeEntity?> GetVehicleTypeAsync(int id, CancellationToken ct = default);

    /// <summary>So khớp không phân biệt hoa thường; bỏ qua loại xe có Id là <paramref name="exceptId"/>.</summary>
    Task<bool> VehicleTypeNameExistsAsync(string name, int? exceptId, CancellationToken ct = default);
    Task AddVehicleTypeAsync(VehicleTypeEntity entity, CancellationToken ct = default);

    // ===== Bãi và chỗ đỗ =====
    Task<IReadOnlyList<ParkingZoneSummary>> GetZoneSummariesAsync(CancellationToken ct = default);

    /// <summary>Bãi kèm toàn bộ ô và hộ được gán (chỉ đọc).</summary>
    Task<ParkingZoneEntity?> GetZoneWithSlotsAsync(int id, CancellationToken ct = default);
    Task<ParkingZoneEntity?> GetZoneAsync(int id, CancellationToken ct = default);
    Task<bool> ZoneCodeExistsAsync(string code, CancellationToken ct = default);
    Task AddZoneAsync(ParkingZoneEntity zone, CancellationToken ct = default);

    /// <summary>Các ô của bãi <paramref name="zoneId"/> có Id trong danh sách; Id không thuộc bãi thì không có trong kết quả.</summary>
    Task<IReadOnlyList<ParkingSlotEntity>> GetSlotsAsync(int zoneId, IReadOnlyCollection<int> ids, CancellationToken ct = default);

    /// <summary>Ô kèm hộ được gán.</summary>
    Task<ParkingSlotEntity?> GetSlotAsync(int id, CancellationToken ct = default);

    /// <summary>Có xe nào đang dùng ô này không.</summary>
    Task<bool> SlotInUseAsync(int slotId, int? exceptVehicleId, CancellationToken ct = default);

    // ===== Hạn mức và chỗ đỗ của hộ (chỉ đọc households, residents) =====
    Task<IReadOnlyList<HouseholdParkingQuota>> GetHouseholdQuotasAsync(CancellationToken ct = default);

    /// <summary>Hạn mức của một hộ, null nếu hộ không tồn tại.</summary>
    Task<HouseholdParkingQuota?> GetHouseholdQuotaAsync(int householdId, CancellationToken ct = default);

    /// <summary>Các chỗ đã gán cho hộ, kèm xe đang dùng (nếu có).</summary>
    Task<IReadOnlyList<HouseholdSlot>> GetHouseholdSlotsAsync(int householdId, CancellationToken ct = default);

    // ===== Hộ (chỉ đọc) =====
    /// <summary>Số hộ khẩu của hộ, hoặc null nếu hộ không tồn tại.</summary>
    Task<string?> GetHouseholdNumberAsync(int householdId, CancellationToken ct = default);

    // ===== Phương tiện =====
    /// <summary>Danh sách xe kèm loại, hộ, chỗ đỗ. <paramref name="plate"/> khớp đủ cả biển (so bằng hash), nhập một phần không ra xe nào.</summary>
    Task<IReadOnlyList<VehicleEntity>> GetVehiclesAsync(int? householdId, string? plate, CancellationToken ct = default);
    Task<VehicleEntity?> GetVehicleAsync(int id, CancellationToken ct = default);

    /// <summary>Biển số đã có xe đang gửi dùng chưa (xe đã ngừng gửi không tính).</summary>
    Task<bool> PlateInUseAsync(string plate, int? exceptVehicleId, CancellationToken ct = default);
    /// <summary>
    /// Đếm lại số xe đang gửi và số nhân khẩu rồi mới thêm xe, trong một giao dịch Serializable,
    /// để hai người đăng ký cùng lúc không vượt hạn mức. Tự lưu (không cần gọi SaveChanges).
    /// </summary>
    Task<VehicleSaveResult> AddVehicleWithinLimitAsync(VehicleEntity vehicle, CancellationToken ct = default);

    // ===== Cư dân tự chọn chỗ gửi xe =====
    /// <summary>Nhân khẩu gắn tài khoản đăng nhập, kèm hộ nơi ở.</summary>
    Task<ResidentEntity?> GetResidentOfUserAsync(int userId, CancellationToken ct = default);

    /// <summary>Toàn bộ ô của mọi bãi, kèm cờ còn trống để cư dân chọn.</summary>
    Task<IReadOnlyList<ResidentParkingSlotResponse>> GetResidentSlotBoardAsync(CancellationToken ct = default);

    /// <summary>Xe đang gửi của nhân khẩu, kèm loại xe và chỗ đỗ.</summary>
    Task<IReadOnlyList<VehicleEntity>> GetActiveVehiclesOfResidentAsync(int residentId, CancellationToken ct = default);

    /// <summary>
    /// Đếm lại hạn mức của nhân khẩu và kiểm ô còn trống rồi mới thêm xe, trong giao dịch Serializable,
    /// để hai người đăng ký cùng lúc không vượt hạn mức hay chiếm trùng chỗ. Tự lưu (không cần gọi SaveChanges).
    /// </summary>
    Task<VehicleSaveResult> AddResidentVehicleWithinLimitAsync(
        VehicleEntity vehicle, int maxSlots, CancellationToken ct = default);

    Task SaveChangesAsync(CancellationToken ct = default);
}

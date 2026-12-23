using System.ComponentModel.DataAnnotations;
using BlueMoonApartementManagementConsole.Infrastructure.Validation;

namespace BlueMoonApartementManagementConsole.Models.DTOs;

// ===== Loại xe =====

/// <summary>Payload thêm loại xe (G6-2).</summary>
public sealed record CreateVehicleTypeRequest
{
    [Required, StringLength(50)]
    public string Name { get; init; } = string.Empty;

    [Required]
    public bool? RequiresPlate { get; init; }
}

/// <summary>Payload sửa loại xe: đổi tên, đổi yêu cầu biển số, ngừng hoặc dùng lại.</summary>
public sealed record UpdateVehicleTypeRequest
{
    [Required, StringLength(50)]
    public string Name { get; init; } = string.Empty;

    [Required]
    public bool? RequiresPlate { get; init; }

    [Required]
    public bool? IsActive { get; init; }
}

public sealed record VehicleTypeResponse(int Id, string Name, bool RequiresPlate, bool IsActive);

// ===== Bãi và chỗ đỗ =====

/// <summary>Payload tạo bãi: sinh đủ Rows × Cols ô, tất cả ở trạng thái "trống". Không đổi kích thước sau khi tạo.</summary>
public sealed record CreateParkingZoneRequest
{
    [Required, StringLength(10)]
    public string Code { get; init; } = string.Empty;

    [Required, StringLength(100)]
    public string Name { get; init; } = string.Empty;

    [Range(1, 50)]
    public int Rows { get; init; }

    [Range(1, 50)]
    public int Cols { get; init; }

    [StringLength(500)]
    public string? Note { get; init; }
}

/// <summary>Payload đổi nhiều ô cùng lúc giữa "trống" và "chỗ gửi xe" (gán hộ làm ở API riêng).</summary>
public sealed record UpdateParkingSlotsRequest
{
    [Required]
    [MinLength(1, ErrorMessage = "Danh sách chỗ đỗ không được để trống.")]
    [MaxLength(2500, ErrorMessage = "Mỗi lần chỉ đổi tối đa 2500 chỗ đỗ.")]
    public List<int>? SlotIds { get; init; }

    [Required]
    public ParkingSlotStatus? Status { get; init; }
}

/// <summary>Payload gán chỗ đỗ cho hộ; HouseholdId null là bỏ gán.</summary>
public sealed record AssignParkingSlotRequest
{
    public int? HouseholdId { get; init; }
}

public sealed record ParkingZoneSummary(
    int Id, string Code, string Name, int Rows, int Cols, string? Note, int SlotCount, int AssignedCount);

public sealed record ParkingSlotResponse(
    int Id, int Row, int Col, string Code, ParkingSlotStatus Status, int? HouseholdId, string? HouseholdNumber);

public sealed record ParkingZoneDetail(
    int Id, string Code, string Name, int Rows, int Cols, string? Note, IReadOnlyList<ParkingSlotResponse> Slots);

// ===== Hạn mức và chỗ đỗ của hộ =====

/// <summary>Một hộ kèm số nhân khẩu đang cư trú, số xe được gửi (n − 1) và số xe đang gửi.</summary>
public sealed record HouseholdParkingQuota(
    int HouseholdId, string HouseholdNumber, string ApartmentCode, int MemberCount, int ActiveVehicles)
{
    public int Limit => ParkingRules.VehicleLimit(MemberCount);
}

/// <summary>Chỗ đỗ đã gán cho một hộ; VehicleId khác null là chỗ đang có xe.</summary>
public sealed record HouseholdSlot(int SlotId, string Code, int? VehicleId);

// ===== Phương tiện =====

/// <summary>Payload đăng ký xe cho hộ. Biển số bỏ trống nếu loại xe không cần biển.</summary>
public sealed record CreateVehicleRequest
{
    [Required]
    public int? HouseholdId { get; init; }

    [Required]
    public int? VehicleTypeId { get; init; }

    [StringLength(20)]
    public string? Plate { get; init; }

    public int? SlotId { get; init; }
}

/// <summary>Payload sửa xe (không đổi hộ): loại xe, biển số, chỗ đỗ. SlotId null là bỏ chỗ đỗ.</summary>
public sealed record UpdateVehicleRequest
{
    [Required]
    public int? VehicleTypeId { get; init; }

    [StringLength(20)]
    public string? Plate { get; init; }

    public int? SlotId { get; init; }
}

public sealed record VehicleResponse(
    int Id,
    int HouseholdId,
    string HouseholdNumber,
    int VehicleTypeId,
    string VehicleTypeName,
    string? Plate,
    int? SlotId,
    string? SlotCode,
    bool IsActive,
    DateTimeOffset CreatedAt);

/// <summary>Kết quả thao tác gửi xe: trạng thái, dữ liệu và thông báo tiếng Việt khi lỗi.</summary>
public sealed record ParkingOperationResult<T>(
    ParkingStatus Status,
    T? Data = default,
    string? Message = null);

// ===== Cư dân tự chọn chỗ gửi xe =====

/// <summary>Một ô trên lưới nhìn từ cổng cư dân. Available = ô đang trống và chưa có xe.</summary>
public sealed record ResidentParkingSlotResponse(
    int Id, string ZoneCode, string ZoneName, int Row, int Col, string Code, bool Available);

/// <summary>Xe đang gửi của chính nhân khẩu đăng nhập.</summary>
public sealed record ResidentParkingVehicleResponse(
    int Id, string VehicleTypeName, string? Plate, string? SlotCode, DateTimeOffset CreatedAt);

/// <summary>
/// Trang gửi xe của cư dân: hạn mức chỗ mỗi người, số đã dùng, xe của tôi, lưới chỗ đỗ
/// và loại xe đang dùng được để đăng ký.
/// </summary>
public sealed record ResidentParkingResponse(
    int MaxSlots,
    int UsedSlots,
    IReadOnlyList<ResidentParkingVehicleResponse> Vehicles,
    IReadOnlyList<ResidentParkingSlotResponse> Slots,
    IReadOnlyList<VehicleTypeResponse> VehicleTypes);

/// <summary>Payload cư dân tự đăng ký xe vào một chỗ trống. Biển số bỏ trống nếu loại xe không cần biển.</summary>
public sealed record RegisterResidentVehicleRequest
{
    [Required]
    public int? VehicleTypeId { get; init; }

    [StringLength(20)]
    public string? Plate { get; init; }

    [Required]
    public int? SlotId { get; init; }
}

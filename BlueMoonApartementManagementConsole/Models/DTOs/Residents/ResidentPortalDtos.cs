using System.ComponentModel.DataAnnotations;
using BlueMoonApartementManagementConsole.Models.Enums;

namespace BlueMoonApartementManagementConsole.Models.DTOs;

/// <summary>Hộ gia đình của tài khoản cư dân đang đăng nhập (chỉ hộ mình, không nhận id từ client).</summary>
public sealed record ResidentHouseholdResponse(
    int HouseholdId,
    string HouseholdNumber,
    string ApartmentCode,
    string BuildingName,
    IReadOnlyList<ResidentMemberResponse> Members);

/// <summary>
/// Căn hộ gắn với tài khoản cư dân: đang ở (theo hộ khẩu) và/hoặc có quyền sở hữu/thuê.
/// Một người có thể ở hộ này và sở hữu nhiều căn khác; cùng một căn thì gộp thành một dòng.
/// </summary>
public sealed record ResidentHomeApartmentResponse(
    int ApartmentId,
    string Code,
    string BuildingName,
    int Floor,
    decimal Area,
    ApartmentStatus Status,
    bool IsResiding,
    ApartmentOwnershipRole? OwnershipRole);

/// <summary>Trang chủ cư dân: lời chào theo nhân khẩu gắn tài khoản và các căn hộ liên quan.</summary>
public sealed record ResidentHomeResponse(
    string FullName,
    IReadOnlyList<ResidentHomeApartmentResponse> Apartments);

/// <summary>Một thành viên trong hộ, đã che dữ liệu cá nhân nhạy cảm.</summary>
public sealed record ResidentMemberResponse(
    int Id,
    string FullName,
    ResidentRelationship Relationship,
    string Gender,
    DateOnly DateOfBirth,
    string MaskedIdentityNumber,
    ResidenceStatus ResidenceStatus,
    bool IsHead);

/// <summary>Yêu cầu liên kết tài khoản đang đăng nhập với một nhân khẩu đã có.</summary>
public sealed record SubmitResidentClaimRequest
{
    [Required, StringLength(30)]
    public required string HouseholdNumber { get; init; }

    [Required, StringLength(100)]
    public required string FullName { get; init; }

    public DateTimeOffset DateOfBirth { get; init; }

    [StringLength(500)]
    public string? Note { get; init; }
}

public sealed record SubmitNewResidentClaimRequest
{
    [Required, StringLength(30)]
    public required string HouseholdNumber { get; init; }

    [Required, StringLength(100)]
    public required string FullName { get; init; }

    public DateTimeOffset DateOfBirth { get; init; }

    [Required, StringLength(20)]
    public required string Gender { get; init; }

    public ResidentRelationship? Relationship { get; init; }

    [StringLength(500)]
    public string? Note { get; init; }
}

/// <summary>Yêu cầu liên kết và trạng thái duyệt, dùng cho cả cư dân và BQT.</summary>
public sealed record ResidentClaimResponse(
    int Id,
    string Username,
    ResidentClaimKind Kind,
    ResidentClaimStatus Status,
    string HouseholdNumber,
    string ProposedFullName,
    DateTimeOffset ProposedDateOfBirth,
    DateTimeOffset CreatedAt,
    string? Note,
    string? ReviewNote);

public sealed record ReviewResidentClaimRequest
{
    [StringLength(500)]
    public string? Note { get; init; }
}

/// <summary>
/// Một khoản thu trong kỳ mà hộ phải nộp, kèm đơn giá và cơ sở tính đã áp dụng cho chính hộ đó.
/// RateSource cho biết đơn giá là giá chung, theo loại căn, bình quân bậc thang hay giá riêng của căn.
/// </summary>
public sealed record ResidentDueLineResponse(
    int FeeItemId,
    string Code,
    string Name,
    CalculationBasis? CalculationBasis,
    decimal Quantity,
    decimal Rate,
    decimal Amount,
    RateSource RateSource = RateSource.Chung);

/// <summary>Tổng hợp một kỳ thu của hộ: phải nộp, đã nộp, còn thiếu và trạng thái.</summary>
public sealed record ResidentDueResponse(
    int BillingPeriodId,
    int Year,
    int Month,
    BillingPeriodKind Kind,
    DateOnly DueDate,
    DateTimeOffset CreatedAt,
    decimal TotalDue,
    decimal TotalPaid,
    decimal Remaining,
    PaymentStatus Status,
    IReadOnlyList<ResidentDueLineResponse> Lines);

/// <summary>Một lần nộp tiền đã được Kế toán xác nhận của hộ.</summary>
public sealed record ResidentPaymentResponse(
    int Id,
    int Year,
    int Month,
    BillingPeriodKind Kind,
    decimal Amount,
    DateTimeOffset PaidAt,
    DateTimeOffset RecordedAt,
    PaymentMethod Method,
    string? Reference,
    string? Note);

/// <summary>
/// Dịch vụ của chính hộ mình (G6-5): xe đang gửi, phí gửi xe theo kỳ, chỉ số điện, nước kèm tiền đã vào kỳ thu hộ.
/// Hộ lấy từ tài khoản đăng nhập, không nhận id từ client.
/// </summary>
public sealed record ResidentServicesResponse(
    IReadOnlyList<ResidentVehicleResponse> Vehicles,
    IReadOnlyList<ResidentParkingFeeResponse> ParkingFees,
    IReadOnlyList<ResidentUsageResponse> Usages);

/// <summary>Xe đang gửi của hộ. Plate là biển số đầy đủ (chỉ hộ đó xem được); xe không cần biển thì null.</summary>
public sealed record ResidentVehicleResponse(
    string VehicleType,
    string? Plate,
    string? SlotCode,
    DateTimeOffset RegisteredAt);

/// <summary>Một dòng phí gửi xe của hộ trong một kỳ thu (cơ sở tính là số xe đang gửi theo loại).</summary>
public sealed record ResidentParkingFeeResponse(
    int BillingPeriodId,
    int Year,
    int Month,
    BillingPeriodKind Kind,
    string Code,
    string Name,
    decimal Quantity,
    decimal Rate,
    decimal Amount);

/// <summary>
/// Chỉ số điện hoặc nước của hộ ở một tháng tiêu thụ. Chỉ số tháng M vào kỳ thu hộ tháng M + 1 (G6-15):
/// chưa vào kỳ thì các trường kỳ và tiền là null.
/// </summary>
public sealed record ResidentUsageResponse(
    string ProviderName,
    UtilityServiceType ServiceType,
    string Unit,
    int Year,
    int Month,
    decimal PreviousReading,
    decimal CurrentReading,
    decimal Consumption,
    int? BillingPeriodId,
    int? PeriodYear,
    int? PeriodMonth,
    decimal? Rate,
    decimal? Amount,
    RateSource? RateSource);

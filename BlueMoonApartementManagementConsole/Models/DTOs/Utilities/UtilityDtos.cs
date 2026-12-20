using System.ComponentModel.DataAnnotations;
using BlueMoonApartementManagementConsole.Models.Entities;

namespace BlueMoonApartementManagementConsole.Models.DTOs;

/// <summary>Thêm nhà cung cấp điện, nước, internet (PBI-040). Loại dịch vụ không đổi được sau khi tạo.</summary>
public sealed record CreateServiceProviderRequest
{
    [Required, StringLength(100)]
    public string Name { get; init; } = string.Empty;

    // Nullable để thiếu loại dịch vụ thì bị từ chối, không lặng lẽ nhận giá trị enum đầu tiên
    [Required]
    public UtilityServiceType? ServiceType { get; init; }

    [StringLength(30)]
    public string? Phone { get; init; }

    [StringLength(40)]
    public string? BankAccount { get; init; }

    [Required, StringLength(20)]
    public string Unit { get; init; } = string.Empty;
}

/// <summary>Sửa nhà cung cấp: tên, liên hệ, đơn vị, ngừng hoặc dùng lại. Loại dịch vụ giữ nguyên.</summary>
public sealed record UpdateServiceProviderRequest
{
    [Required, StringLength(100)]
    public string Name { get; init; } = string.Empty;

    [StringLength(30)]
    public string? Phone { get; init; }

    [StringLength(40)]
    public string? BankAccount { get; init; }

    [Required, StringLength(20)]
    public string Unit { get; init; } = string.Empty;

    [Required]
    public bool? IsActive { get; init; }
}

public sealed record ServiceProviderResponse(
    int Id,
    string Name,
    UtilityServiceType ServiceType,
    string? Phone,
    string? BankAccount,
    string Unit,
    bool IsActive);

/// <summary>
/// Nhập chỉ số công tơ điện hoặc nước của nhiều hộ cho một tháng tiêu thụ (PBI-040, AC-012). Lưu cả lô hoặc không lưu gì.
/// Các trường là kiểu nullable để thiếu trường thì bị từ chối, không lặng lẽ nhận số 0.
/// </summary>
public sealed record RecordUtilityUsageRequest
{
    [Required]
    public int? ProviderId { get; init; }

    [Required]
    public int? Year { get; init; }

    [Required]
    public int? Month { get; init; }

    [Required]
    public IReadOnlyList<UtilityReadingItemRequest>? Readings { get; init; }
}

/// <summary>
/// Chỉ số của một hộ. Lần đầu của (hộ, nhà cung cấp) phải có chỉ số cũ; từ lần hai server lấy chỉ số mới của tháng gần nhất
/// trước đó, và nếu gửi kèm số khác thì bị từ chối.
/// </summary>
public sealed record UtilityReadingItemRequest
{
    public int? HouseholdId { get; init; }

    public decimal? PreviousReading { get; init; }

    public decimal? CurrentReading { get; init; }
}

/// <summary>Sửa chỉ số đã nhập. Không gửi chỉ số cũ thì giữ nguyên.</summary>
public sealed record UpdateUtilityUsageRequest
{
    public decimal? PreviousReading { get; init; }

    [Required]
    public decimal? CurrentReading { get; init; }
}

/// <summary>Chỉ số đã lưu của một hộ trong một tháng tiêu thụ.</summary>
public sealed record UtilityUsageResponse(
    int Id,
    int HouseholdId,
    string HouseholdNumber,
    string ApartmentCode,
    int ProviderId,
    int Year,
    int Month,
    decimal PreviousReading,
    decimal CurrentReading,
    decimal Consumption,
    DateTimeOffset RecordedAt);

/// <summary>
/// Chỉ số của mọi hộ cho một nhà cung cấp và một tháng tiêu thụ, để Kế toán nhập từng hàng.
/// </summary>
public sealed record UtilityReadingsResponse(
    int ProviderId,
    string ProviderName,
    UtilityServiceType ServiceType,
    string Unit,
    int Year,
    int Month,
    IReadOnlyList<UtilityReadingRowResponse> Rows);

/// <summary>
/// Một hộ trong bảng nhập chỉ số. PreviousFromHistory: chỉ số cũ lấy từ chỉ số mới của tháng gần nhất trước đó, không nhập tay.
/// CanChange: nhập hoặc sửa được; không thì Reason nói vì sao.
/// </summary>
public sealed record UtilityReadingRowResponse(
    int HouseholdId,
    string HouseholdNumber,
    string ApartmentCode,
    int? UsageId,
    decimal? PreviousReading,
    bool PreviousFromHistory,
    decimal? CurrentReading,
    decimal? Consumption,
    UtilityReadingStatus Status,
    bool CanChange,
    string? Reason);

/// <summary>Kết quả thao tác điện nước internet: trạng thái, dữ liệu và thông báo tiếng Việt khi lỗi.</summary>
public sealed record UtilityOperationResult<T>(
    UtilityStatus Status,
    T? Data = default,
    string? Message = null);

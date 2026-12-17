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

/// <summary>Kết quả thao tác điện nước internet: trạng thái, dữ liệu và thông báo tiếng Việt khi lỗi.</summary>
public sealed record UtilityOperationResult<T>(
    UtilityStatus Status,
    T? Data = default,
    string? Message = null);

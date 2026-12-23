using System.ComponentModel.DataAnnotations;
using BlueMoonApartementManagementConsole.Models.Entities;

namespace BlueMoonApartementManagementConsole.Models.DTOs;

public sealed record FeeTypeRateRequest
{
    [Required]
    public ApartmentType ApartmentType { get; init; }

    [Range(typeof(decimal), "0", "1000000000")]
    public decimal Rate { get; init; }
}

/// <summary>Một bậc của đơn giá bậc thang: phần lượng dùng trong (FromQty, ToQty] tính theo Rate; bậc cuối bỏ trống ToQty.</summary>
public sealed record FeeTierRequest
{
    [Range(typeof(decimal), "0", "1000000000")]
    public decimal FromQty { get; init; }

    [Range(typeof(decimal), "0", "1000000000")]
    public decimal? ToQty { get; init; }

    [Range(typeof(decimal), "0", "1000000000")]
    public decimal Rate { get; init; }
}

public sealed record CreateFeeItemRequest
{
    [Required, StringLength(30)]
    public required string Code { get; init; }

    [Required, StringLength(100)]
    public required string Name { get; init; }

    // Nullable so a missing field is rejected instead of silently taking the enum's first value.
    [Required]
    public FeeType? FeeType { get; init; }

    [Required]
    public FeeScope? FeeScope { get; init; }

    [Required]
    public FeeCycle? FeeCycle { get; init; }

    /// <summary>
    /// Cơ sở tính giá; bắt buộc với khoản bắt buộc, để trống với khoản tự nguyện
    /// (service kiểm tra theo loại khoản thu).
    /// </summary>
    public CalculationBasis? CalculationBasis { get; init; }

    /// <summary>Loại xe của khoản phí gửi xe; bắt buộc khi cơ sở tính là PhuongTien, để trống với khoản khác.</summary>
    public int? VehicleTypeId { get; init; }

    /// <summary>Nhà cung cấp của khoản thu hộ; bắt buộc với loại ThuHo, để trống với khoản khác.</summary>
    public int? ServiceProviderId { get; init; }

    /// <summary>Tòa nhà của quỹ (null = toàn chung cư). Dùng cho khoản bảo trì riêng.</summary>
    public int? BuildingId { get; init; }

    [StringLength(20)]
    public string? Unit { get; init; }

    [StringLength(500)]
    public string? Note { get; init; }

    /// <summary>Mặc định Chung để tương thích với client cũ; TheoLoai chỉ hợp lệ với cơ sở DienTich.</summary>
    public RateMode RateMode { get; init; } = RateMode.Chung;

    [Range(typeof(decimal), "0", "1000000000")]
    public decimal Rate { get; init; }

    public IReadOnlyList<FeeTypeRateRequest> TypeRates { get; init; } = [];

    /// <summary>Các bậc khi RateMode là BacThang (khoản thu hộ tính theo chỉ số).</summary>
    public IReadOnlyList<FeeTierRequest> Tiers { get; init; } = [];

    public DateOnly EffectiveFrom { get; init; }

    public DateOnly? EffectiveTo { get; init; }
}

public sealed record ChangeRateRequest
{
    public RateMode RateMode { get; init; } = RateMode.Chung;

    [Range(typeof(decimal), "0", "1000000000")]
    public decimal Rate { get; init; }

    public IReadOnlyList<FeeTypeRateRequest> TypeRates { get; init; } = [];

    public IReadOnlyList<FeeTierRequest> Tiers { get; init; } = [];

    public DateOnly EffectiveFrom { get; init; }
}

/// <summary>Đặt giá riêng cho một căn hộ của khoản thu hộ (G6-3, G6-13). Giá phẳng, ghi đè mọi cách tính của khoản.</summary>
public sealed record SetApartmentRateRequest
{
    [Range(1, int.MaxValue)]
    public int ApartmentId { get; init; }

    [Range(typeof(decimal), "0", "1000000000")]
    public decimal Rate { get; init; }

    public DateOnly EffectiveFrom { get; init; }
}

/// <summary>Ngừng giá riêng của căn hộ từ một ngày: từ ngày đó căn quay về cách tính chung của khoản.</summary>
public sealed record StopApartmentRateRequest
{
    public DateOnly EffectiveTo { get; init; }
}

public sealed record FeeItemResponse(
    int Id,
    string Code,
    string Name,
    FeeType FeeType,
    FeeScope FeeScope,
    FeeCycle FeeCycle,
    CalculationBasis? CalculationBasis,
    RateMode RateMode,
    string? Unit,
    string? Note,
    IReadOnlyList<FeeRateResponse> Rates,
    IReadOnlyList<FeeTypeRateResponse> TypeRates,
    DateOnly? EffectiveFrom = null,
    DateOnly? EffectiveTo = null,
    int? VehicleTypeId = null,
    string? VehicleTypeName = null,
    // false: khoản dịch vụ đang bị tắt, không đưa vào kỳ thu hay đổi giá được (AC-013)
    bool Available = true,
    int? ServiceProviderId = null,
    string? ServiceProviderName = null,
    IReadOnlyList<FeeTierRateResponse>? TierRates = null,
    IReadOnlyList<FeeApartmentRateResponse>? ApartmentRates = null,
    int? BuildingId = null,
    string? BuildingName = null);

public sealed record FeeTierRateResponse(
    int Id,
    decimal FromQty,
    decimal? ToQty,
    decimal Rate,
    DateOnly EffectiveFrom,
    DateOnly? EffectiveTo);

public sealed record FeeApartmentRateResponse(
    int Id,
    int ApartmentId,
    string ApartmentCode,
    decimal Rate,
    DateOnly EffectiveFrom,
    DateOnly? EffectiveTo);

public sealed record AppliedTierResponse(decimal FromQty, decimal? ToQty, decimal Rate);

/// <summary>Đơn giá một căn hộ được áp dụng vào một ngày: giá riêng > bậc thang hoặc theo loại > chung (G6-13).</summary>
public sealed record AppliedPriceResponse(
    int FeeItemId,
    int ApartmentId,
    string ApartmentCode,
    DateOnly Date,
    RateSource Source,
    decimal? Rate,
    IReadOnlyList<AppliedTierResponse>? Tiers,
    DateOnly EffectiveFrom);

public sealed record FeeRateResponse(
    int Id,
    decimal Rate,
    DateOnly EffectiveFrom,
    DateOnly? EffectiveTo);

public sealed record FeeTypeRateResponse(
    int Id,
    ApartmentType ApartmentType,
    decimal Rate,
    DateOnly EffectiveFrom,
    DateOnly? EffectiveTo);


public sealed record FeeRateLookupResponse(
    int FeeItemId,
    string Code,
    string Name,
    CalculationBasis CalculationBasis,
    string Unit,
    DateOnly Date,
    decimal Rate,
    DateOnly EffectiveFrom,
    DateOnly? EffectiveTo);

/// <summary>Bản xem trước ba giá theo loại căn hộ tại một ngày, dùng chung cho danh mục và trang kỳ thu.</summary>
public sealed record FeeTypeRateLookupResponse(
    int FeeItemId,
    string Code,
    string Name,
    CalculationBasis CalculationBasis,
    string Unit,
    RateMode RateMode,
    DateOnly Date,
    IReadOnlyList<FeeTypeRateResponse> Rates);

public sealed record FeeItemOperationResult<T>(
    FeeItemStatus Status,
    T? Data = default,
    string? Message = null);

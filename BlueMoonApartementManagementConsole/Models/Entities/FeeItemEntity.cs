namespace BlueMoonApartementManagementConsole.Models.Entities;



public class FeeItemEntity
{
    public int Id { get; set; }
    public string Code { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public FeeType FeeType { get; set; }
    public FeeScope FeeScope { get; set; }
    public FeeCycle FeeCycle { get; set; }

    /// <summary>
    /// Cơ sở tính giá. Null với khoản thu tự nguyện vì không có đơn giá để tính.
    /// </summary>
    public CalculationBasis? CalculationBasis { get; set; }

    /// <summary>
    /// Loại xe của khoản phí gửi xe (PBI-039). Chỉ có khi cơ sở tính là PhuongTien; mỗi loại xe tối đa một khoản thu.
    /// </summary>
    public int? VehicleTypeId { get; set; }
    public VehicleTypeEntity? VehicleType { get; set; }

    /// <summary>Nhà cung cấp của khoản thu hộ (FeeType.ThuHo); mỗi nhà cung cấp tối đa một khoản thu.</summary>
    public int? ServiceProviderId { get; set; }
    public ServiceProviderEntity? ServiceProvider { get; set; }

    /// <summary>Tòa nhà của quỹ (null = toàn chung cư). Dùng cho khoản bảo trì riêng để tách quỹ theo tòa.</summary>
    public int? BuildingId { get; set; }
    public BuildingEntity? Building { get; set; }

    /// <summary>Đơn vị tính; null với khoản thu tự nguyện.</summary>
    public string? Unit { get; set; }

    public string? Note { get; set; }

    /// <summary>
    /// Hiệu lực của khoản thu (dùng cho khoản tự nguyện, không có đơn giá để lưu hiệu lực).
    /// Với khoản bắt buộc, hiệu lực nằm ở từng dòng đơn giá.
    /// </summary>
    public DateOnly? EffectiveFrom { get; set; }
    public DateOnly? EffectiveTo { get; set; }

    public int CreatedById { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public RateMode RateMode { get; set; } = RateMode.Chung;
    public List<FeeRateEntity> Rates { get; set; } = [];
    public List<FeeTypeRateEntity> TypeRates { get; set; } = [];
    public List<FeeTierRateEntity> TierRates { get; set; } = [];
    public List<FeeApartmentRateEntity> ApartmentRates { get; set; } = [];
}

// Ko xóa, giữ lịch sử (AC-007)
public class FeeRateEntity
{
    public int Id { get; set; }
    public int FeeItemId { get; set; }
    public decimal Rate { get; set; }
    public DateOnly EffectiveFrom { get; set; }
    public DateOnly? EffectiveTo { get; set; }
    public FeeItemEntity FeeItem { get; set; } = null!;
}

/// <summary>
/// Đơn giá riêng theo loại căn hộ, dùng khi khoản thu tính theo diện tích và chủ chế độ TheoLoai.
/// Cùng quy tắc lịch sử với FeeRateEntity: không xóa dòng cũ, chỉ đóng EffectiveTo.
/// </summary>
public class FeeTypeRateEntity
{
    public int Id { get; set; }
    public int FeeItemId { get; set; }
    public ApartmentType ApartmentType { get; set; }
    public decimal Rate { get; set; }
    public DateOnly EffectiveFrom { get; set; }
    public DateOnly? EffectiveTo { get; set; }
    public FeeItemEntity FeeItem { get; set; } = null!;
}

/// <summary>
/// Một bậc của đơn giá bậc thang (chế độ BacThang, khoản thu hộ tính theo chỉ số). Bậc áp cho phần lượng dùng trong
/// (FromQty, ToQty]; bậc đầu bắt đầu từ 0, bậc cuối không có ToQty. Một bảng bậc là các dòng cùng EffectiveFrom.
/// Không xóa, chỉ đóng EffectiveTo như các đơn giá khác (AC-007).
/// </summary>
public class FeeTierRateEntity
{
    public int Id { get; set; }
    public int FeeItemId { get; set; }
    public decimal FromQty { get; set; }
    public decimal? ToQty { get; set; }
    public decimal Rate { get; set; }
    public DateOnly EffectiveFrom { get; set; }
    public DateOnly? EffectiveTo { get; set; }
    public FeeItemEntity FeeItem { get; set; } = null!;
}

/// <summary>
/// Giá riêng của một căn hộ cho một khoản thu hộ: giá phẳng (giá × lượng dùng), ghi đè mọi cách tính của khoản (G6-13, G6-17).
/// Mỗi căn thuộc đúng một hộ nên cũng là giá riêng của hộ đó. Không xóa, chỉ đóng EffectiveTo.
/// </summary>
public class FeeApartmentRateEntity
{
    public int Id { get; set; }
    public int FeeItemId { get; set; }
    public int ApartmentId { get; set; }
    public decimal Rate { get; set; }
    public DateOnly EffectiveFrom { get; set; }
    public DateOnly? EffectiveTo { get; set; }
    public FeeItemEntity FeeItem { get; set; } = null!;
    public ApartmentEntity Apartment { get; set; } = null!;
}

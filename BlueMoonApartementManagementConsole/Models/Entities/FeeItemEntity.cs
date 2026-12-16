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

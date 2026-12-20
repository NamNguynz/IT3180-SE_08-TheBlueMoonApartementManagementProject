using System.ComponentModel.DataAnnotations;
using BlueMoonApartementManagementConsole.Models.Entities;

namespace BlueMoonApartementManagementConsole.Models.DTOs;

/// <summary>
/// Lập kỳ thu (PBI-014). Các quy tắc phụ thuộc dữ liệu (ngày tính phí đã đến chưa, khoản thu có hợp lệ,
/// đã lập trong kỳ khác chưa) được kiểm ở BillingPeriodService, thông báo lỗi chỉ rõ chỗ cần sửa.
/// </summary>
public sealed record CreateBillingPeriodRequest
{
    [Range(2000, 2100)]
    public int Year { get; init; }

    [Range(1, 12)]
    public int Month { get; init; }

    /// <summary>
    /// Kỳ phí chung cư (mặc định, để client cũ chạy như cũ) hoặc kỳ thu hộ điện, nước, internet (G6-14).
    /// Khoản thu hộ chỉ vào kỳ thu hộ, các khoản khác chỉ vào kỳ phí chung cư.
    /// </summary>
    public BillingPeriodKind Kind { get; init; } = BillingPeriodKind.PhiChungCu;

    public DateOnly ChargeDate { get; init; }

    public DateOnly DueDate { get; init; }

    /// <summary>Các khoản thu bắt buộc đưa vào kỳ, gồm cả khoản toàn chung cư và khoản chỉ định hộ.</summary>
    [Required]
    public IReadOnlyList<int> FeeItemIds { get; init; } = [];

    /// <summary>
    /// Danh sách hộ phải nộp của từng khoản chỉ định hộ có trong FeeItemIds (chọn ở pop-up khi lập kỳ).
    /// Khoản toàn chung cư thu của mọi hộ nên không có ở đây. Riêng khoản internet của kỳ thu hộ: danh sách là các hộ có dùng
    /// internet (hộ không dùng được miễn, G6-18); không gửi thì thu mọi hộ.
    /// </summary>
    public IReadOnlyList<TargetedFeeItemRequest> TargetedFeeItems { get; init; } = [];

    /// <summary>
    /// Chế độ đơn giá chọn ở trang kỳ thu cho từng khoản thu tính theo diện tích.
    /// Thiếu một khoản thì mặc định Chung, để tương thích với client/API cũ. Kỳ thu hộ không nhận: đơn giá theo cách đặt giá của khoản.
    /// </summary>
    public IReadOnlyList<FeeRateChoiceRequest> RateChoices { get; init; } = [];

    [StringLength(500)]
    public string? Note { get; init; }
}

/// <summary>Chế độ đơn giá (Chung/TheoLoai) được chọn khi lập kỳ; không cho nhập số tiền ở đây.</summary>
public sealed record FeeRateChoiceRequest
{
    public int FeeItemId { get; init; }

    public RateMode Mode { get; init; } = RateMode.Chung;
}

/// <summary>Một khoản thu chỉ định hộ và các hộ được chọn để thu khoản đó trong kỳ (ít nhất một hộ).</summary>
public sealed record TargetedFeeItemRequest
{
    public int FeeItemId { get; init; }

    [Required]
    public IReadOnlyList<int> HouseholdIds { get; init; } = [];
}

/// <summary>Một hộ trong pop-up chọn hộ cho khoản thu chỉ định.</summary>
/// <summary>ApartmentId để trang Điện nước chọn căn hộ cho giá riêng và tra giá (Kế toán không gọi được api/can-ho).</summary>
public sealed record HouseholdOptionResponse(int HouseholdId, string HouseholdNumber, string ApartmentCode, int ApartmentId);

/// <summary>Một dòng trong danh sách kỳ thu.</summary>
public sealed record BillingPeriodSummaryResponse(
    int Id,
    int Year,
    int Month,
    BillingPeriodKind Kind,
    DateOnly ChargeDate,
    DateOnly DueDate,
    int ItemCount,
    int HouseholdCount,
    decimal TotalAmount,
    string CreatedBy,
    DateTimeOffset CreatedAt);

/// <summary>Kỳ thu kèm bảng kê: các khoản thu với đơn giá đã áp dụng, và số phải thu của từng hộ.</summary>
public sealed record BillingPeriodResponse(
    int Id,
    int Year,
    int Month,
    BillingPeriodKind Kind,
    int? ConsumptionYear,
    int? ConsumptionMonth,
    DateOnly ChargeDate,
    DateOnly DueDate,
    string? Note,
    string CreatedBy,
    DateTimeOffset CreatedAt,
    decimal TotalAmount,
    IReadOnlyList<BillingPeriodItemResponse> Items,
    IReadOnlyList<HouseholdBillResponse> Households,
    // Chỉ kỳ thu hộ có: hộ thiếu chỉ số và hộ đã có chỉ số đang chờ bổ sung, theo từng khoản điện, nước
    IReadOnlyList<PendingReadingResponse> PendingReadings,
    // Chỉ có ở kết quả lập kỳ: phần chưa tính được phí mà người lập cần biết
    IReadOnlyList<string>? Warnings = null);

/// <summary>
/// Một khoản điện hoặc nước của kỳ thu hộ còn hộ chưa có dòng phải thu. Missing: hộ chưa có chỉ số của tháng tiêu thụ.
/// Ready: hộ đã có chỉ số (lượng dùng &gt; 0) nhưng chưa có dòng trong khoản này, tức là bổ sung được (G6-15).
/// </summary>
public sealed record PendingReadingResponse(
    int FeeItemId,
    string Code,
    string ProviderName,
    IReadOnlyList<PendingHouseholdResponse> Missing,
    IReadOnlyList<PendingHouseholdResponse> Ready);

public sealed record PendingHouseholdResponse(int HouseholdId, string HouseholdNumber, string ApartmentCode);

/// <summary>
/// Khoản thu trong kỳ. Với chế độ Chung, Rate/RateEffectiveFrom giải thích số tiền đã tính;
/// với chế độ TheoLoai, Rate/RateEffectiveFrom là null và TypeRates chứa ba giá đã chụp (AC-007).
/// </summary>
public sealed record BillingPeriodItemResponse(
    int FeeItemId,
    string Code,
    string Name,
    FeeCycle FeeCycle,
    CalculationBasis CalculationBasis,
    string Unit,
    RateMode RateMode,
    decimal? Rate,
    DateOnly? RateEffectiveFrom,
    IReadOnlyList<BillingPeriodItemTypeRateResponse> TypeRates,
    IReadOnlyList<BillingPeriodItemTierResponse> Tiers,
    decimal TotalAmount);

/// <summary>Một bậc đã chụp lại trong kỳ thu hộ khi giá của khoản là bậc thang.</summary>
public sealed record BillingPeriodItemTierResponse(decimal FromQty, decimal? ToQty, decimal Rate);

/// <summary>Một giá theo loại căn hộ đã chụp lại trong kỳ thu.</summary>
public sealed record BillingPeriodItemTypeRateResponse(
    ApartmentType ApartmentType,
    decimal Rate,
    DateOnly EffectiveFrom);

/// <summary>Bảng kê của một hộ: các khoản bắt buộc gom thành một lần thu, TotalAmount là số phải nộp.</summary>
public sealed record HouseholdBillResponse(
    int HouseholdId,
    string HouseholdNumber,
    string ApartmentCode,
    string Building,
    IReadOnlyList<ReceivableLineResponse> Lines,
    decimal TotalAmount);

/// <summary>Amount = Rate × Quantity, làm tròn đến đồng. Rate là đơn giá thực tế đã áp dụng cho hộ này.</summary>
public sealed record ReceivableLineResponse(
    int FeeItemId,
    decimal Quantity,
    decimal Rate,
    decimal Amount,
    RateSource RateSource);

/// <summary>
/// Kết quả tính thử phí của một hộ cho một khoản thu vào một ngày (PBI-015): đủ dữ liệu để giải thích số tiền,
/// Amount = Rate × Quantity làm tròn đến đồng, Rate là đơn giá có hiệu lực từ RateEffectiveFrom.
/// </summary>
public sealed record FeeCalculationResponse(
    int FeeItemId,
    string Code,
    string Name,
    CalculationBasis CalculationBasis,
    string Unit,
    int HouseholdId,
    string HouseholdNumber,
    string ApartmentCode,
    DateOnly Date,
    decimal Quantity,
    RateMode RateMode,
    ApartmentType? ApartmentType,
    decimal Rate,
    DateOnly RateEffectiveFrom,
    decimal Amount);

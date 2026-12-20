using BlueMoonApartementManagementConsole.Models;
using BlueMoonApartementManagementConsole.Models.Entities;
using BlueMoonApartementManagementConsole.Repositories;

namespace BlueMoonApartementManagementConsole.Services;

/// <summary>
/// Quy tắc tính phí duy nhất của hệ thống (PBI-015, US-015, LOG-027, OBS-001). Mọi nơi cần số tiền phải thu
/// (bảng kê của kỳ thu, API tính thử, tra đơn giá theo ngày) đều gọi các hàm ở đây, nên cùng đầu vào thì
/// luôn ra cùng một số ("tính nhất quán theo đơn giá và cơ sở tính").
///
/// Cách tính số phải thu của một hộ cho một khoản thu vào một ngày:
///   1. Chọn đơn giá có hiệu lực vào ngày đó: EffectiveFrom ≤ ngày &lt; EffectiveTo (EffectiveTo trống là chưa hết hiệu lực).
///      Không có đơn giá nào thì không tính được.
///   2. Lấy cơ sở tính của hộ theo loại cơ sở tính của khoản thu: diện tích căn hộ (m²), số nhân khẩu chưa chuyển đi,
///      1 với khoản tính theo hộ / cố định, hoặc số xe đang gửi đúng loại xe của khoản với phí gửi xe (PBI-039).
///      Khoản theo diện tích cần căn hộ có diện tích &gt; 0 (cơ sở tính đã cấu hình).
///   3. Số phải thu = đơn giá × cơ sở tính, làm tròn đến đồng (.5 làm tròn lên).
/// Ví dụ: phí dịch vụ 7.000 đ/m², căn 72,5 m² → 72,5 × 7.000 = 507.500 đ;
///        phí quản lý 2.505 đ/m², căn 72,5 m² → 181.612,5 → 181.613 đ.
/// Khoản thu hộ điện, nước tính theo lượng dùng của tháng tiêu thụ (chỉ số mới − chỉ số cũ), internet theo gói mỗi hộ (PBI-040).
/// </summary>
/// <summary>Đơn giá có hiệu lực, kèm nguồn để chụp lại vào kỳ thu và giải thích số tiền.</summary>
public sealed record EffectiveRate(
    decimal Rate,
    DateOnly EffectiveFrom,
    RateMode RateMode,
    ApartmentType? ApartmentType,
    int SourceId);

/// <summary>Một bậc của đơn giá bậc thang: phần lượng dùng trong (FromQty, ToQty] tính theo Rate; bậc cuối không có ToQty.</summary>
public sealed record TierPrice(decimal FromQty, decimal? ToQty, decimal Rate);

/// <summary>
/// Đơn giá áp dụng cho một căn hộ vào một ngày, kèm nguồn. Bậc thang thì Rate trống và Tiers có đủ các bậc.
/// </summary>
public sealed record AppliedPrice(RateSource Source, decimal? Rate, IReadOnlyList<TierPrice>? Tiers, DateOnly EffectiveFrom);

/// <summary>Một bậc đã chọn để chụp vào kỳ thu, kèm Id dòng bậc gốc.</summary>
public sealed record TierSnapshot(decimal FromQty, decimal? ToQty, decimal Rate, int SourceId);

/// <summary>
/// Cách đặt giá của một khoản vào một ngày, dùng để chụp vào kỳ thu: một giá chung, đủ ba giá theo loại căn hộ,
/// hoặc các bậc. Giá riêng của một căn (<see cref="OwnRate"/>) không nằm ở đây vì chỉ áp cho căn đó.
/// </summary>
public sealed record PricingMethod(
    RateMode Mode,
    EffectiveRate? Common,
    IReadOnlyDictionary<ApartmentType, EffectiveRate> ByType,
    IReadOnlyList<TierSnapshot> Tiers);

/// <summary>Giá riêng của một căn hộ có hiệu lực vào một ngày (G6-13).</summary>
public sealed record OwnRate(decimal Rate, DateOnly EffectiveFrom);

/// <summary>Đơn giá, số tiền và nguồn giá của một dòng phải thu. Với bậc thang Rate là bình quân, Amount là số có thẩm quyền.</summary>
public sealed record PricedLine(decimal Rate, decimal Amount, RateSource Source);

public static class FeeCalculator
{
    /// <summary>Bước 1: đơn giá có hiệu lực vào ngày <paramref name="day"/>, hoặc null nếu không có.</summary>
    public static FeeRateEntity? RateOn(IEnumerable<FeeRateEntity> rates, DateOnly day) =>
        rates
            .Where(r => r.EffectiveFrom <= day && (r.EffectiveTo is null || r.EffectiveTo > day))
            .OrderByDescending(r => r.EffectiveFrom) // phòng dữ liệu cũ có hai khoảng chồng nhau: lấy đơn giá mới nhất
            .FirstOrDefault();

    /// <summary>
    /// Chọn đơn giá theo chế độ đã định cho kỳ thu. Chung dùng fee_rates như cũ; TheoLoai dùng đúng giá
    /// của loại căn hộ, không fallback về giá chung để tránh thu nhầm (đã chốt khi triển khai).
    /// </summary>
    public static EffectiveRate? RateOn(
        IEnumerable<FeeRateEntity> commonRates,
        IEnumerable<FeeTypeRateEntity> typeRates,
        DateOnly day,
        ApartmentType apartmentType,
        RateMode mode)
    {
        if (mode == RateMode.Chung)
        {
            var common = RateOn(commonRates, day);
            return common is null
                ? null
                : new EffectiveRate(common.Rate, common.EffectiveFrom, RateMode.Chung, null, common.Id);
        }

        var typed = typeRates
            .Where(r => r.ApartmentType == apartmentType
                        && r.EffectiveFrom <= day
                        && (r.EffectiveTo is null || r.EffectiveTo > day))
            .OrderByDescending(r => r.EffectiveFrom) // phòng dữ liệu cũ có hai khoảng chồng nhau: lấy đơn giá mới nhất
            .FirstOrDefault();
        return typed is null
            ? null
            : new EffectiveRate(typed.Rate, typed.EffectiveFrom, RateMode.TheoLoai, typed.ApartmentType, typed.Id);
    }

    /// <summary>
    /// Đơn giá của khoản thu hộ cho một căn hộ vào một ngày (G6-13, G6-17): giá riêng của căn nếu có, không thì
    /// cách tính của khoản có hiệu lực ngày đó (bậc thang, theo loại căn hộ, hoặc chung). Khoản thu hộ đổi cách tính
    /// thì đóng giá của cách cũ, nên mỗi ngày chỉ có một cách; nếu dữ liệu lệch thì lấy cách bắt đầu sau cùng.
    /// Không có giá nào hiệu lực thì trả null.
    /// </summary>
    public static AppliedPrice? PriceOn(FeeItemEntity feeItem, int apartmentId, ApartmentType apartmentType, DateOnly day)
    {
        var own = feeItem.ApartmentRates
            .Where(r => r.ApartmentId == apartmentId && r.EffectiveFrom <= day && (r.EffectiveTo is null || r.EffectiveTo > day))
            .OrderByDescending(r => r.EffectiveFrom)
            .FirstOrDefault();
        if (own is not null)
            return new AppliedPrice(RateSource.GiaRieng, own.Rate, null, own.EffectiveFrom);

        var candidates = new List<AppliedPrice>();
        var tiers = feeItem.TierRates
            .Where(r => r.EffectiveFrom <= day && (r.EffectiveTo is null || r.EffectiveTo > day))
            .ToList();
        if (tiers.Count > 0)
        {
            var start = tiers.Max(r => r.EffectiveFrom);
            candidates.Add(new AppliedPrice(RateSource.BacThang, null,
                tiers.Where(r => r.EffectiveFrom == start).OrderBy(r => r.FromQty)
                    .Select(r => new TierPrice(r.FromQty, r.ToQty, r.Rate)).ToList(), start));
        }

        var typed = RateOn(feeItem.Rates, feeItem.TypeRates, day, apartmentType, RateMode.TheoLoai);
        if (typed is not null)
            candidates.Add(new AppliedPrice(RateSource.TheoLoai, typed.Rate, null, typed.EffectiveFrom));

        var common = RateOn(feeItem.Rates, day);
        if (common is not null)
            candidates.Add(new AppliedPrice(RateSource.Chung, common.Rate, null, common.EffectiveFrom));

        return candidates.OrderByDescending(c => c.EffectiveFrom).FirstOrDefault();
    }

    /// <summary>Giá riêng của căn vào một ngày, hoặc null. Nếu dữ liệu có hai khoảng chồng nhau thì lấy khoảng bắt đầu sau cùng.</summary>
    public static OwnRate? OwnRateOn(FeeItemEntity feeItem, int apartmentId, DateOnly day)
    {
        var own = feeItem.ApartmentRates
            .Where(r => r.ApartmentId == apartmentId && r.EffectiveFrom <= day && (r.EffectiveTo is null || r.EffectiveTo > day))
            .OrderByDescending(r => r.EffectiveFrom)
            .FirstOrDefault();
        return own is null ? null : new OwnRate(own.Rate, own.EffectiveFrom);
    }

    /// <summary>
    /// Cách đặt giá của khoản thu hộ vào một ngày để chụp vào kỳ thu (G6-3, G6-17): bậc thang, đủ ba giá theo loại căn hộ,
    /// hoặc giá chung. Khoản đổi cách tính thì cách cũ đã bị đóng, nên mỗi ngày chỉ có một cách; nếu dữ liệu lệch thì lấy cách
    /// bắt đầu sau cùng. Trả lý do khi chưa có giá nào hiệu lực, hoặc theo loại căn mà thiếu giá của một loại.
    /// </summary>
    public static (PricingMethod? Method, string? Error) MethodOn(FeeItemEntity feeItem, DateOnly day)
    {
        var noType = new Dictionary<ApartmentType, EffectiveRate>();

        var tiers = feeItem.TierRates
            .Where(r => r.EffectiveFrom <= day && (r.EffectiveTo is null || r.EffectiveTo > day))
            .ToList();
        DateOnly? tierStart = tiers.Count > 0 ? tiers.Max(r => r.EffectiveFrom) : null;

        var typed = ApartmentTypeLabels.All
            .Select(t => (t.Type, t.Label, Rate: RateOn(feeItem.Rates, feeItem.TypeRates, day, t.Type, RateMode.TheoLoai)))
            .ToList();
        DateOnly? typedStart = typed.Any(t => t.Rate is not null)
            ? typed.Where(t => t.Rate is not null).Max(t => t.Rate!.EffectiveFrom)
            : null;

        var common = RateOn(feeItem.Rates, feeItem.TypeRates, day, default, RateMode.Chung);

        // Cách bắt đầu sau cùng thắng; bằng nhau thì theo thứ tự bậc thang, theo loại căn, chung (giống PriceOn)
        var starts = new List<(RateMode Mode, DateOnly? Start)>
        {
            (RateMode.BacThang, tierStart), (RateMode.TheoLoai, typedStart), (RateMode.Chung, common?.EffectiveFrom)
        }.Where(s => s.Start is not null).ToList();
        if (starts.Count == 0)
            return (null, $"Khoản thu {feeItem.Code} chưa có đơn giá hiệu lực vào ngày {day:dd/MM/yyyy}.");

        switch (starts.OrderByDescending(s => s.Start).First().Mode)
        {
            case RateMode.BacThang:
                return (new PricingMethod(RateMode.BacThang, null, noType,
                    tiers.Where(r => r.EffectiveFrom == tierStart).OrderBy(r => r.FromQty)
                        .Select(r => new TierSnapshot(r.FromQty, r.ToQty, r.Rate, r.Id)).ToList()), null);
            case RateMode.TheoLoai:
                var missing = typed.FirstOrDefault(t => t.Rate is null);
                return missing.Label is not null
                    ? (null, $"Khoản thu {feeItem.Code} chưa có đơn giá hiệu lực vào ngày {day:dd/MM/yyyy} cho loại căn hộ {missing.Label}.")
                    : (new PricingMethod(RateMode.TheoLoai, null, typed.ToDictionary(t => t.Type, t => t.Rate!), []), null);
            default:
                return (new PricingMethod(RateMode.Chung, common, noType, []), null);
        }
    }

    /// <summary>Cách đặt giá đã chụp trong một khoản của kỳ thu, để bổ sung hộ sau này vẫn dùng đúng giá lúc lập kỳ.</summary>
    public static PricingMethod MethodOf(BillingPeriodItemEntity item) => item.RateMode switch
    {
        RateMode.TheoLoai => new PricingMethod(RateMode.TheoLoai, null,
            item.TypeRates.ToDictionary(r => r.ApartmentType,
                r => new EffectiveRate(r.Rate, r.EffectiveFrom, RateMode.TheoLoai, r.ApartmentType, r.FeeTypeRateId)),
            []),
        RateMode.BacThang => new PricingMethod(RateMode.BacThang, null, new Dictionary<ApartmentType, EffectiveRate>(),
            item.Tiers.OrderBy(t => t.FromQty).Select(t => new TierSnapshot(t.FromQty, t.ToQty, t.Rate, t.FeeTierRateId)).ToList()),
        _ => new PricingMethod(RateMode.Chung,
            new EffectiveRate(item.Rate ?? 0m, item.FeeRate?.EffectiveFrom ?? default, RateMode.Chung, null, item.FeeRateId ?? 0),
            new Dictionary<ApartmentType, EffectiveRate>(), [])
    };

    /// <summary>
    /// Dòng phải thu của một hộ: giá riêng của căn (nếu có) ghi đè cách đặt giá đã chụp; còn lại theo cách đã chụp
    /// (chung, theo loại căn của hộ, hoặc cộng các bậc). Bậc thang: Amount là tổng các bậc, Rate = Amount / lượng làm tròn 2 số lẻ.
    /// </summary>
    public static PricedLine LineFor(PricingMethod method, OwnRate? own, ApartmentType apartmentType, decimal quantity)
    {
        if (own is not null)
            return new PricedLine(own.Rate, AmountFor(own.Rate, quantity), RateSource.GiaRieng);

        switch (method.Mode)
        {
            case RateMode.BacThang:
                var amount = TieredAmount(quantity, method.Tiers.Select(t => new TierPrice(t.FromQty, t.ToQty, t.Rate)).ToList());
                var average = quantity > 0 ? Math.Round(amount / quantity, 2, MidpointRounding.AwayFromZero) : 0m;
                return new PricedLine(average, amount, RateSource.BacThang);
            case RateMode.TheoLoai:
                var typed = method.ByType[apartmentType].Rate;
                return new PricedLine(typed, AmountFor(typed, quantity), RateSource.TheoLoai);
            default:
                var common = method.Common!.Rate;
                return new PricedLine(common, AmountFor(common, quantity), RateSource.Chung);
        }
    }

    /// <summary>
    /// Tiền theo bậc thang: mỗi bậc tính phần lượng dùng nằm trong (từ, đến] nhân giá của bậc, cộng lại rồi làm tròn
    /// đến đồng một lần ở cuối. Ví dụ bậc 0–50 giá 2.000, 50–100 giá 2.500, trên 100 giá 3.000, dùng 120:
    /// 50 × 2.000 + 50 × 2.500 + 20 × 3.000 = 285.000 đ.
    /// </summary>
    public static decimal TieredAmount(decimal quantity, IReadOnlyList<TierPrice> tiers)
    {
        var total = 0m;
        foreach (var tier in tiers.OrderBy(t => t.FromQty))
        {
            var upper = tier.ToQty is { } to ? Math.Min(quantity, to) : quantity;
            var used = upper - tier.FromQty;
            if (used > 0)
                total += used * tier.Rate;
        }
        return Math.Round(total, 0, MidpointRounding.AwayFromZero);
    }

    /// <summary>Số tiền theo đơn giá đã chọn: bậc thang thì cộng các bậc, còn lại là giá phẳng nhân lượng dùng.</summary>
    public static decimal AmountFor(AppliedPrice price, decimal quantity) =>
        price.Source == RateSource.BacThang
            ? TieredAmount(quantity, price.Tiers!)
            : AmountFor(price.Rate!.Value, quantity);

    /// <summary>Bước 2: cơ sở tính của hộ cho loại cơ sở tính của khoản thu.</summary>
    public static decimal QuantityFor(CalculationBasis basis, HouseholdBillingBasis household) => basis switch
    {
        CalculationBasis.DienTich => household.Area,
        CalculationBasis.NhanKhau => household.ResidentCount,
        CalculationBasis.Ho or CalculationBasis.CoDinh => 1, // mỗi hộ một suất
        _ => throw new ArgumentOutOfRangeException(nameof(basis), basis, "Cơ sở tính chưa được hỗ trợ.")
    };

    /// <summary>
    /// Bước 2 cho một khoản thu cụ thể: phí gửi xe lấy số xe của hộ đúng loại xe của khoản,
    /// các khoản khác theo cơ sở tính của hộ.
    /// </summary>
    public static decimal QuantityFor(
        FeeItemEntity feeItem, HouseholdBillingBasis household, ServiceQuantities services) =>
        feeItem.CalculationBasis switch
        {
            CalculationBasis.PhuongTien => services.VehiclesOf(household.HouseholdId, feeItem.VehicleTypeId!.Value),
            // Hộ chưa có chỉ số: không có lượng dùng. Bên lập kỳ phân biệt "chưa có chỉ số" bằng ConsumptionOf.
            CalculationBasis.ChiSo => services.ConsumptionOf(household.HouseholdId, feeItem.ServiceProviderId!.Value) ?? 0m,
            _ => QuantityFor(feeItem.CalculationBasis!.Value, household)
        };

    /// <summary>Bước 3: tiền Việt không có đơn vị lẻ, làm tròn đến đồng, .5 làm tròn lên.</summary>
    public static decimal AmountFor(decimal rate, decimal quantity) =>
        Math.Round(rate * quantity, 0, MidpointRounding.AwayFromZero);

    /// <summary>
    /// Cơ sở tính của hộ chưa được cấu hình hợp lệ cho khoản thu: khoản theo diện tích mà căn hộ không có diện tích.
    /// Hộ không còn nhân khẩu thì không phải lỗi, chỉ là không phát sinh phí theo đầu người.
    /// </summary>
    public static string? BasisError(FeeItemEntity feeItem, HouseholdBillingBasis household) =>
        feeItem.CalculationBasis == CalculationBasis.DienTich && household.Area <= 0
            ? $"Căn hộ {household.ApartmentCode} chưa có diện tích hợp lệ, chưa tính được khoản thu {feeItem.Code} theo diện tích."
            : null;
}

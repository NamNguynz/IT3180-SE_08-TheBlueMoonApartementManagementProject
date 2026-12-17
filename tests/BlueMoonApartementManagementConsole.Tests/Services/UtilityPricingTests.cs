using BlueMoonApartementManagementConsole.Models.Entities;
using BlueMoonApartementManagementConsole.Services;

namespace BlueMoonApartementManagementConsole.Tests.Services;

/// <summary>
/// Cách đặt giá của khoản thu hộ và số tiền của từng dòng phải thu (PBI-040; G6-3, G6-12, G6-13, G6-17; AC-007):
/// chọn cách đặt giá theo ngày, giá riêng của căn ghi đè, các ví dụ số của mục 5.2 C5, và cách đặt giá chụp vào kỳ dùng lại được.
/// </summary>
[Trait("PBI", "PBI-040")]
public class UtilityPricingTests
{
    private static readonly DateOnly Start = new(2026, 12, 1);
    private static readonly DateOnly Day = new(2026, 12, 15);

    private static FeeItemEntity MeterFee(string code = "DIEN") => new()
    {
        Id = 1, Code = code, Name = code, FeeType = FeeType.ThuHo, FeeScope = FeeScope.Chung, FeeCycle = FeeCycle.Thang,
        CalculationBasis = CalculationBasis.ChiSo, Unit = "kWh"
    };

    private static FeeTierRateEntity Tier(int id, decimal from, decimal? to, decimal rate, DateOnly? start = null, DateOnly? end = null) =>
        new() { Id = id, FromQty = from, ToQty = to, Rate = rate, EffectiveFrom = start ?? Start, EffectiveTo = end };

    private static FeeTypeRateEntity TypeRate(int id, ApartmentType type, decimal rate, DateOnly? start = null, DateOnly? end = null) =>
        new() { Id = id, ApartmentType = type, Rate = rate, EffectiveFrom = start ?? Start, EffectiveTo = end };

    private static FeeRateEntity Common(int id, decimal rate, DateOnly? start = null, DateOnly? end = null) =>
        new() { Id = id, Rate = rate, EffectiveFrom = start ?? Start, EffectiveTo = end };

    /// <summary>Bậc 0–50: 2.000; 50–100: 2.500; trên 100: 3.000 (ví dụ của mục 5.2 C5).</summary>
    private static FeeItemEntity TieredFee()
    {
        var fee = MeterFee();
        fee.RateMode = RateMode.BacThang;
        fee.TierRates.AddRange([Tier(1, 0, 50, 2_000m), Tier(2, 50, 100, 2_500m), Tier(3, 100, null, 3_000m)]);
        return fee;
    }

    private static PricingMethod Method(FeeItemEntity fee, DateOnly? day = null)
    {
        var (method, error) = FeeCalculator.MethodOn(fee, day ?? Day);
        Assert.True(method is not null, error);
        return method!;
    }

    // ===== Số tiền bậc thang (G6-3, ví dụ mục 5.2 C5) =====

    [Theory]
    [InlineData("120", "285000", "2375")]       // 50 × 2.000 + 50 × 2.500 + 20 × 3.000
    [InlineData("40", "80000", "2000")]         // chỉ bậc đầu
    [InlineData("100", "225000", "2250")]       // đúng cuối bậc hai: 50 × 2.000 + 50 × 2.500
    [InlineData("33.5", "67000", "2000")]       // lượng dùng lẻ
    [InlineData("50", "100000", "2000")]        // đúng cuối bậc một
    [InlineData("100.5", "226500", "2253.73")]  // 225.000 + 0,5 × 3.000; 226.500 / 100,5 = 2.253,73
    public void Tiered_LineIsOneRowWithTheSumOfTheTiers_AndTheAverageRate(string used, string amount, string average)
    {
        var line = FeeCalculator.LineFor(Method(TieredFee()), null, ApartmentType.CanHo, Qty(used));

        Assert.Equal((RateSource.BacThang, Qty(amount), Qty(average)), (line.Source, line.Amount, line.Rate));
    }

    [Fact]
    public void Tiered_AverageRateIsRoundedToTwoDecimals()
    {
        // 70 số: 50 × 2.000 + 20 × 2.500 = 150.000; 150.000 / 70 = 2.142,857... → 2.142,86
        var line = FeeCalculator.LineFor(Method(TieredFee()), null, ApartmentType.CanHo, 70m);

        Assert.Equal((150_000m, 2_142.86m), (line.Amount, line.Rate));
    }

    // ===== Giá riêng của căn, theo loại căn, giá chung =====

    [Fact]
    public void OwnRate_OverridesTheTiers_AsAFlatPrice()
    {
        var fee = TieredFee();
        fee.ApartmentRates.Add(new FeeApartmentRateEntity { Id = 1, ApartmentId = 102, Rate = 2_200m, EffectiveFrom = Start });

        var own = FeeCalculator.OwnRateOn(fee, 102, Day);
        var line = FeeCalculator.LineFor(Method(fee), own, ApartmentType.CanHo, 120m);

        // 120 × 2.200 = 264.000, không tính bậc
        Assert.Equal((RateSource.GiaRieng, 2_200m, 264_000m), (line.Source, line.Rate, line.Amount));
        Assert.Null(FeeCalculator.OwnRateOn(fee, 101, Day));
    }

    [Fact]
    public void OwnRate_IsAlsoUsedByTheTypedAndCommonMethods()
    {
        var typed = MeterFee("NUOC");
        typed.RateMode = RateMode.TheoLoai;
        typed.TypeRates.AddRange(
        [
            TypeRate(1, ApartmentType.CanHo, 15_000m), TypeRate(2, ApartmentType.Kiot, 20_000m), TypeRate(3, ApartmentType.Penthouse, 30_000m)
        ]);
        typed.ApartmentRates.Add(new FeeApartmentRateEntity { Id = 1, ApartmentId = 7, Rate = 12_000m, EffectiveFrom = Start });

        var plain = FeeCalculator.LineFor(Method(typed), null, ApartmentType.CanHo, 10m);
        var own = FeeCalculator.LineFor(Method(typed), FeeCalculator.OwnRateOn(typed, 7, Day), ApartmentType.CanHo, 10m);

        // Nước theo loại căn: 10 m³ × 15.000 = 150.000; căn có giá riêng 12.000 thì 120.000
        Assert.Equal((RateSource.TheoLoai, 15_000m, 150_000m), (plain.Source, plain.Rate, plain.Amount));
        Assert.Equal((RateSource.GiaRieng, 12_000m, 120_000m), (own.Source, own.Rate, own.Amount));
    }

    [Fact]
    public void TypedMethod_UsesThePriceOfTheHouseholdsApartmentType()
    {
        var fee = MeterFee("NUOC");
        fee.TypeRates.AddRange(
        [
            TypeRate(1, ApartmentType.CanHo, 15_000m), TypeRate(2, ApartmentType.Kiot, 20_000m), TypeRate(3, ApartmentType.Penthouse, 30_000m)
        ]);
        var method = Method(fee);

        Assert.Equal(RateMode.TheoLoai, method.Mode);
        Assert.Equal(200_000m, FeeCalculator.LineFor(method, null, ApartmentType.Kiot, 10m).Amount);
        Assert.Equal(300_000m, FeeCalculator.LineFor(method, null, ApartmentType.Penthouse, 10m).Amount);
    }

    [Fact]
    public void Internet_CommonPackagePrice_AndOneApartmentWithItsOwnPrice()
    {
        var fee = new FeeItemEntity
        {
            Id = 2, Code = "NET", Name = "NET", FeeType = FeeType.ThuHo, FeeScope = FeeScope.Chung, FeeCycle = FeeCycle.Thang,
            CalculationBasis = CalculationBasis.Ho, Unit = "gói"
        };
        fee.Rates.Add(Common(1, 200_000m));
        fee.ApartmentRates.Add(new FeeApartmentRateEntity { Id = 1, ApartmentId = 101, Rate = 150_000m, EffectiveFrom = Start });
        var method = Method(fee);

        var other = FeeCalculator.LineFor(method, FeeCalculator.OwnRateOn(fee, 102, Day), ApartmentType.CanHo, 1m);
        var special = FeeCalculator.LineFor(method, FeeCalculator.OwnRateOn(fee, 101, Day), ApartmentType.CanHo, 1m);

        Assert.Equal((RateSource.Chung, 200_000m), (other.Source, other.Amount));
        Assert.Equal((RateSource.GiaRieng, 150_000m), (special.Source, special.Amount));
    }

    // ===== Chọn cách đặt giá theo ngày =====

    [Fact]
    public void MethodOn_PicksTheMethodThatStartedLast_WhenTheFeeChangedItsWayOfPricing()
    {
        var fee = MeterFee();
        // Cách cũ (giá chung) đã bị đóng đúng ngày bậc thang bắt đầu
        var switchDay = new DateOnly(2026, 12, 10);
        fee.Rates.Add(Common(1, 2_000m, Start, switchDay));
        fee.TierRates.AddRange([Tier(1, 0, 50, 2_000m, switchDay), Tier(2, 50, null, 2_500m, switchDay)]);

        Assert.Equal(RateMode.Chung, Method(fee, new DateOnly(2026, 12, 9)).Mode);
        Assert.Equal(RateMode.BacThang, Method(fee, switchDay).Mode);
        Assert.Equal(RateMode.BacThang, Method(fee, new DateOnly(2026, 12, 31)).Mode);
    }

    [Fact]
    public void MethodOn_WhenTheStartDatesTie_PrefersTiersThenTypedThenCommon()
    {
        var fee = TieredFee();
        fee.Rates.Add(Common(1, 9_999m));

        Assert.Equal(RateMode.BacThang, Method(fee).Mode);
    }

    [Fact]
    public void MethodOn_ExplainsWhyThereIsNoPrice()
    {
        var none = MeterFee();
        var (method, error) = FeeCalculator.MethodOn(none, Day);
        Assert.Null(method);
        Assert.Contains("DIEN", error);
        Assert.Contains("15/12/2026", error);

        // Giá bắt đầu sau ngày tính phí: chưa có giá hiệu lực
        var future = MeterFee();
        future.Rates.Add(Common(1, 2_000m, new DateOnly(2027, 1, 1)));
        Assert.Null(FeeCalculator.MethodOn(future, Day).Method);

        // Giá đã hết hiệu lực trước ngày tính phí
        var expired = MeterFee();
        expired.Rates.Add(Common(1, 2_000m, Start, new DateOnly(2026, 12, 15)));
        Assert.Null(FeeCalculator.MethodOn(expired, Day).Method);
    }

    [Fact]
    public void MethodOn_TypedMethodNeedsAllThreeTypes()
    {
        var fee = MeterFee("NUOC");
        fee.TypeRates.AddRange([TypeRate(1, ApartmentType.CanHo, 15_000m), TypeRate(2, ApartmentType.Kiot, 20_000m)]);

        var (method, error) = FeeCalculator.MethodOn(fee, Day);

        Assert.Null(method);
        Assert.Contains("Penthouse", error);
    }

    // ===== Cách đặt giá đã chụp vào kỳ =====

    [Fact]
    public void MethodOf_RebuildsTheSnapshotOfAPeriodItem_SoALateHouseholdGetsTheSameAmount()
    {
        var tiers = new BillingPeriodItemEntity
        {
            RateMode = RateMode.BacThang,
            Tiers =
            [
                new() { FromQty = 100, ToQty = null, Rate = 3_000m, FeeTierRateId = 3 },
                new() { FromQty = 0, ToQty = 50, Rate = 2_000m, FeeTierRateId = 1 },
                new() { FromQty = 50, ToQty = 100, Rate = 2_500m, FeeTierRateId = 2 }
            ]
        };
        var typed = new BillingPeriodItemEntity
        {
            RateMode = RateMode.TheoLoai,
            TypeRates =
            [
                new() { ApartmentType = ApartmentType.CanHo, Rate = 15_000m, EffectiveFrom = Start, FeeTypeRateId = 1 },
                new() { ApartmentType = ApartmentType.Kiot, Rate = 20_000m, EffectiveFrom = Start, FeeTypeRateId = 2 },
                new() { ApartmentType = ApartmentType.Penthouse, Rate = 30_000m, EffectiveFrom = Start, FeeTypeRateId = 3 }
            ]
        };
        var common = new BillingPeriodItemEntity { RateMode = RateMode.Chung, Rate = 200_000m, FeeRateId = 5 };

        Assert.Equal(285_000m, FeeCalculator.LineFor(FeeCalculator.MethodOf(tiers), null, ApartmentType.CanHo, 120m).Amount);
        Assert.Equal(300_000m, FeeCalculator.LineFor(FeeCalculator.MethodOf(typed), null, ApartmentType.Penthouse, 10m).Amount);
        Assert.Equal(200_000m, FeeCalculator.LineFor(FeeCalculator.MethodOf(common), null, ApartmentType.CanHo, 1m).Amount);
    }

    [Fact]
    public void OwnRateOn_RespectsTheEffectiveRangeOfTheApartmentRate()
    {
        var fee = MeterFee();
        fee.ApartmentRates.Add(new FeeApartmentRateEntity
        {
            Id = 1, ApartmentId = 5, Rate = 1_000m, EffectiveFrom = new DateOnly(2026, 12, 10), EffectiveTo = new DateOnly(2026, 12, 20)
        });

        Assert.Null(FeeCalculator.OwnRateOn(fee, 5, new DateOnly(2026, 12, 9)));
        Assert.Equal(1_000m, FeeCalculator.OwnRateOn(fee, 5, new DateOnly(2026, 12, 10))!.Rate);
        Assert.Equal(1_000m, FeeCalculator.OwnRateOn(fee, 5, new DateOnly(2026, 12, 19))!.Rate);
        Assert.Null(FeeCalculator.OwnRateOn(fee, 5, new DateOnly(2026, 12, 20)));
    }

    private static decimal Qty(string value) => decimal.Parse(value, System.Globalization.CultureInfo.InvariantCulture);
}

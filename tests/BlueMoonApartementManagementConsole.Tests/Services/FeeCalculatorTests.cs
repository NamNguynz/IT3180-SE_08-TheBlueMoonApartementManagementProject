using BlueMoonApartementManagementConsole.Models.Entities;
using BlueMoonApartementManagementConsole.Repositories;
using BlueMoonApartementManagementConsole.Services;

namespace BlueMoonApartementManagementConsole.Tests.Services;

/// <summary>
/// Unit test quy tắc tính phí dùng chung (PBI-015): chọn đơn giá theo ngày, cơ sở tính theo loại, làm tròn,
/// và cơ sở tính chưa cấu hình. Test chấp nhận độc lập (WBS 4.15.02) do Tester làm riêng.
/// </summary>
[Trait("PBI", "PBI-015")]
public sealed class FeeCalculatorTests
{
    // Lịch sử đơn giá: 5.000 từ 01/01 đến hết 09/11, 8.000 từ 10/11 trở đi (EffectiveTo là ngày đầu tiên hết hiệu lực)
    private static readonly FeeRateEntity OldRate = new()
    {
        Id = 1, Rate = 5_000m, EffectiveFrom = new DateOnly(2026, 1, 1), EffectiveTo = new DateOnly(2026, 11, 10)
    };
    private static readonly FeeRateEntity NewRate = new()
    {
        Id = 2, Rate = 8_000m, EffectiveFrom = new DateOnly(2026, 11, 10), EffectiveTo = null
    };
    private static readonly FeeRateEntity[] History = [NewRate, OldRate];

    private static HouseholdBillingBasis Household(decimal area = 72.5m, int residents = 3) =>
        new(1, "HK-0501", "A-501", ApartmentType.CanHo, area, residents, 1);

    // ===== Bước 1: đơn giá theo ngày =====

    [Theory]
    [InlineData(2025, 12, 31, null)]  // trước đơn giá đầu tiên: không có
    [InlineData(2026, 1, 1, 5_000)]   // ngày bắt đầu hiệu lực được tính
    [InlineData(2026, 11, 9, 5_000)]  // ngày cuối của đơn giá cũ
    [InlineData(2026, 11, 10, 8_000)] // ngày EffectiveTo của đơn giá cũ không còn thuộc đơn giá cũ
    [InlineData(2030, 6, 1, 8_000)]   // đơn giá chưa có ngày hết hiệu lực
    public void RateOn_UsesFromInclusive_ToExclusive(int year, int month, int day, int? expected)
    {
        var rate = FeeCalculator.RateOn(History, new DateOnly(year, month, day));

        Assert.Equal(expected, rate is null ? null : (int)rate.Rate);
    }

    [Fact]
    public void RateOn_OverlappingLegacyRates_TakesTheLatestStart()
    {
        var overlapping = new FeeRateEntity { Id = 3, Rate = 9_000m, EffectiveFrom = new DateOnly(2026, 6, 1) };

        var rate = FeeCalculator.RateOn([OldRate, overlapping], new DateOnly(2026, 7, 1));

        Assert.Same(overlapping, rate);
    }

    // ===== Bước 2: cơ sở tính =====

    [Theory]
    [InlineData(CalculationBasis.DienTich, 72.5)]
    [InlineData(CalculationBasis.NhanKhau, 3)]
    [InlineData(CalculationBasis.Ho, 1)]
    [InlineData(CalculationBasis.CoDinh, 1)]
    public void QuantityFor_EachBasis(CalculationBasis basis, decimal expected)
    {
        Assert.Equal(expected, FeeCalculator.QuantityFor(basis, Household()));
    }

    // ===== Bước 3: làm tròn =====

    [Theory]
    [InlineData(7_000, 72.5, 507_500)]      // ví dụ trong tài liệu: 72,5 m² × 7.000
    [InlineData(2_505, 72.5, 181_613)]      // 181.612,5 → .5 làm tròn lên
    [InlineData(2_505, 10.05, 25_175)]      // 25.175,25 → làm tròn xuống
    [InlineData(16_500, 33.33, 549_945)]    // mức trần phí dịch vụ trong đề bài
    [InlineData(0, 50, 0)]
    public void AmountFor_RoundsToWholeDong(decimal rate, decimal quantity, decimal expected)
    {
        Assert.Equal(expected, FeeCalculator.AmountFor(rate, quantity));
    }

    // ===== Cơ sở tính chưa cấu hình =====

    [Fact]
    public void BasisError_AreaFeeOnApartmentWithoutArea_IsReported()
    {
        var areaFee = new FeeItemEntity { Code = "PHI_DV", CalculationBasis = CalculationBasis.DienTich };

        Assert.Equal("Căn hộ A-501 chưa có diện tích hợp lệ, chưa tính được khoản thu PHI_DV theo diện tích.",
            FeeCalculator.BasisError(areaFee, Household(area: 0)));
        Assert.Null(FeeCalculator.BasisError(areaFee, Household(area: 72.5m)));
    }

    [Fact]
    public void QuantityFor_ParkingFee_CountsOnlyThisHouseholdAndThisVehicleType()
    {
        var fee = new FeeItemEntity { CalculationBasis = CalculationBasis.PhuongTien, VehicleTypeId = 1 };
        var services = ServiceQuantities.FromVehicleCounts(
            [new VehicleCountRow(1, 1, 2), new VehicleCountRow(1, 2, 1), new VehicleCountRow(2, 1, 5)]);

        Assert.Equal(2m, FeeCalculator.QuantityFor(fee, Household(), services));
        Assert.Equal(0m, FeeCalculator.QuantityFor(fee, Household(), ServiceQuantities.Empty));
    }

    [Theory]
    [InlineData(CalculationBasis.DienTich)]
    [InlineData(CalculationBasis.NhanKhau)]
    [InlineData(CalculationBasis.Ho)]
    [InlineData(CalculationBasis.CoDinh)]
    public void QuantityFor_OtherFees_IgnoreVehicles(CalculationBasis basis)
    {
        var fee = new FeeItemEntity { CalculationBasis = basis };
        var services = ServiceQuantities.FromVehicleCounts([new VehicleCountRow(1, 1, 9)]);

        Assert.Equal(FeeCalculator.QuantityFor(basis, Household()),
            FeeCalculator.QuantityFor(fee, Household(), services));
    }

    // ===== Khoản thu hộ: bậc thang, giá riêng của căn, thứ tự ưu tiên (PBI-040, G6-13, G6-17) =====

    private static readonly DateOnly D0 = new(2026, 12, 1);
    private static readonly DateOnly D5 = new(2026, 12, 6);

    private static FeeTierRateEntity Tier(decimal from, decimal? to, decimal rate, DateOnly start, DateOnly? end = null) =>
        new() { FromQty = from, ToQty = to, Rate = rate, EffectiveFrom = start, EffectiveTo = end };

    /// <summary>Bậc thang ví dụ: 0–50 giá 2.000, 50–100 giá 2.500, trên 100 giá 3.000.</summary>
    private static FeeTierRateEntity[] ElectricityTiers(DateOnly start, DateOnly? end = null) =>
        [Tier(0, 50, 2_000m, start, end), Tier(50, 100, 2_500m, start, end), Tier(100, null, 3_000m, start, end)];

    private static FeeApartmentRateEntity OwnRate(int apartmentId, decimal rate, DateOnly start, DateOnly? end = null) =>
        new() { ApartmentId = apartmentId, Rate = rate, EffectiveFrom = start, EffectiveTo = end };

    [Theory]
    [InlineData(120, 285_000)] // 50 × 2.000 + 50 × 2.500 + 20 × 3.000
    [InlineData(40, 80_000)]
    [InlineData(50, 100_000)]  // đúng ranh giới bậc 1
    [InlineData(100, 225_000)] // đúng ranh giới bậc 2
    [InlineData(33.5, 67_000)]
    [InlineData(0, 0)]
    [InlineData(200, 525_000)] // 100.000 + 125.000 + 100 × 3.000
    public void TieredAmount_ChargesEachTierOnlyForTheUsageInsideIt(decimal usage, decimal expected)
    {
        var tiers = ElectricityTiers(D0).Select(t => new TierPrice(t.FromQty, t.ToQty, t.Rate)).ToList();

        Assert.Equal(expected, FeeCalculator.TieredAmount(usage, tiers));
    }

    [Fact]
    public void TieredAmount_RoundsOnceAtTheEnd()
    {
        // 0,5 × 1.001 + 0,5 × 1.001 = 1.001: làm tròn từng bậc (501 + 501) sẽ ra 1.002
        TierPrice[] tiers = [new(0, 0.5m, 1_001m), new(0.5m, null, 1_001m)];

        Assert.Equal(1_001m, FeeCalculator.TieredAmount(1m, tiers));
    }

    [Fact]
    public void PriceOn_ApartmentOwnRate_OverridesTieredPricing()
    {
        var fee = new FeeItemEntity { TierRates = [.. ElectricityTiers(D0)], ApartmentRates = [OwnRate(2, 2_200m, D0)] };

        var own = FeeCalculator.PriceOn(fee, 2, ApartmentType.CanHo, D0)!;
        var other = FeeCalculator.PriceOn(fee, 1, ApartmentType.CanHo, D0)!;

        Assert.Equal(RateSource.GiaRieng, own.Source);
        Assert.Equal(264_000m, FeeCalculator.AmountFor(own, 120m)); // giá phẳng, không tính bậc
        Assert.Equal(RateSource.BacThang, other.Source);
        Assert.Equal(285_000m, FeeCalculator.AmountFor(other, 120m));
    }

    [Fact]
    public void PriceOn_TypedRate_UsesTheRateOfTheApartmentType()
    {
        var fee = new FeeItemEntity
        {
            TypeRates =
            [
                new() { ApartmentType = ApartmentType.CanHo, Rate = 15_000m, EffectiveFrom = D0 },
                new() { ApartmentType = ApartmentType.Kiot, Rate = 20_000m, EffectiveFrom = D0 },
                new() { ApartmentType = ApartmentType.Penthouse, Rate = 30_000m, EffectiveFrom = D0 }
            ]
        };

        var price = FeeCalculator.PriceOn(fee, 1, ApartmentType.CanHo, D0)!;

        Assert.Equal(RateSource.TheoLoai, price.Source);
        Assert.Equal(150_000m, FeeCalculator.AmountFor(price, 10m)); // 10 m³ × 15.000
        Assert.Equal(20_000m, FeeCalculator.PriceOn(fee, 1, ApartmentType.Kiot, D0)!.Rate);
    }

    [Fact]
    public void PriceOn_FixedPackage_CommonRateWithOneApartmentOverride()
    {
        var fee = new FeeItemEntity
        {
            Rates = [new() { Rate = 200_000m, EffectiveFrom = D0 }],
            ApartmentRates = [OwnRate(101, 150_000m, D0)]
        };

        Assert.Equal(150_000m, FeeCalculator.AmountFor(FeeCalculator.PriceOn(fee, 101, ApartmentType.CanHo, D0)!, 1m));
        Assert.Equal(200_000m, FeeCalculator.AmountFor(FeeCalculator.PriceOn(fee, 102, ApartmentType.CanHo, D0)!, 1m));
    }

    [Fact]
    public void PriceOn_ChangingTheMethod_TakesEffectOnTheDateTheOldPriceIsClosed()
    {
        var fee = new FeeItemEntity
        {
            Rates = [new() { Rate = 2_000m, EffectiveFrom = D0, EffectiveTo = D5 }],
            TierRates = [.. ElectricityTiers(D5)]
        };

        Assert.Equal(RateSource.Chung, FeeCalculator.PriceOn(fee, 1, ApartmentType.CanHo, D5.AddDays(-1))!.Source);
        Assert.Equal(RateSource.BacThang, FeeCalculator.PriceOn(fee, 1, ApartmentType.CanHo, D5)!.Source);
    }

    [Fact]
    public void PriceOn_StoppedApartmentRate_FallsBackToTheFeeMethod()
    {
        var fee = new FeeItemEntity
        {
            Rates = [new() { Rate = 2_000m, EffectiveFrom = D0 }],
            ApartmentRates = [OwnRate(2, 1_800m, D0, D5)]
        };

        Assert.Equal(RateSource.GiaRieng, FeeCalculator.PriceOn(fee, 2, ApartmentType.CanHo, D5.AddDays(-1))!.Source);
        Assert.Equal(RateSource.Chung, FeeCalculator.PriceOn(fee, 2, ApartmentType.CanHo, D5)!.Source);
    }

    [Fact]
    public void PriceOn_NoEffectivePrice_ReturnsNull()
    {
        var fee = new FeeItemEntity { Rates = [new() { Rate = 2_000m, EffectiveFrom = D5 }] };

        Assert.Null(FeeCalculator.PriceOn(fee, 1, ApartmentType.CanHo, D0));
    }

    [Fact]
    public void BasisError_HouseholdWithoutResidents_IsNotAnError()
    {
        var perPersonFee = new FeeItemEntity { Code = "PHI_VS", CalculationBasis = CalculationBasis.NhanKhau };

        Assert.Null(FeeCalculator.BasisError(perPersonFee, Household(residents: 0)));
        Assert.Equal(0m, FeeCalculator.QuantityFor(CalculationBasis.NhanKhau, Household(residents: 0)));
    }
}

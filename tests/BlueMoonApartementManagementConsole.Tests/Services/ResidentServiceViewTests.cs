using BlueMoonApartementManagementConsole.Models.Entities;
using BlueMoonApartementManagementConsole.Services;

namespace BlueMoonApartementManagementConsole.Tests.Services;

/// <summary>
/// Ghép dịch vụ của hộ cho cổng cư dân (G6-5): chỉ xe đang gửi, phí gửi xe chỉ lấy dòng tính theo phương tiện,
/// chỉ số tháng M ghép với kỳ thu hộ tháng M + 1 của đúng nhà cung cấp.
/// </summary>
[Trait("Acceptance", "V10")]
public class ResidentServiceViewTests
{
    private static readonly VehicleTypeEntity Motorbike = new() { Id = 1, Name = "Xe máy", RequiresPlate = true };
    private static readonly VehicleTypeEntity Bicycle = new() { Id = 2, Name = "Xe đạp", RequiresPlate = false };
    private static readonly ServiceProviderEntity Power = new() { Id = 10, Name = "EVN", ServiceType = UtilityServiceType.Dien, Unit = "kWh" };
    private static readonly ServiceProviderEntity Water = new() { Id = 11, Name = "Cấp nước", ServiceType = UtilityServiceType.Nuoc, Unit = "m³" };

    private static VehicleEntity Vehicle(int id, VehicleTypeEntity type, string? plate, bool active = true, string? slot = null) => new()
    {
        Id = id, VehicleType = type, VehicleTypeId = type.Id, Plate = plate, IsActive = active,
        Slot = slot is null ? null : new ParkingSlotEntity { Code = slot },
        CreatedAt = new DateTimeOffset(2026, 11, 1, 0, 0, 0, TimeSpan.Zero)
    };

    private static FeeItemEntity ParkingFee() => new()
    {
        Id = 100, Code = "GUIXE_XEMAY", Name = "Phí gửi xe máy", CalculationBasis = CalculationBasis.PhuongTien, VehicleTypeId = 1
    };

    private static FeeItemEntity ManagementFee() => new()
    {
        Id = 101, Code = "PHI_QL", Name = "Phí quản lý", CalculationBasis = CalculationBasis.Ho
    };

    private static FeeItemEntity UtilityFee(ServiceProviderEntity provider) => new()
    {
        Id = 200 + provider.Id, Code = "TH_" + provider.Id, Name = provider.Name, FeeType = FeeType.ThuHo,
        CalculationBasis = CalculationBasis.ChiSo, ServiceProviderId = provider.Id, ServiceProvider = provider
    };

    private static ReceivableEntity Line(
        FeeItemEntity fee, int periodId, int year, int month, BillingPeriodKind kind, decimal quantity, decimal rate, decimal amount,
        RateSource source = RateSource.Chung) => new()
    {
        BillingPeriodItemId = periodId * 1000 + fee.Id,
        BillingPeriodItem = new BillingPeriodItemEntity
        {
            Id = periodId * 1000 + fee.Id,
            BillingPeriodId = periodId,
            BillingPeriod = new BillingPeriodEntity { Id = periodId, Year = year, Month = month, Kind = kind },
            FeeItemId = fee.Id,
            FeeItem = fee
        },
        Quantity = quantity, Rate = rate, Amount = amount, RateSource = source
    };

    private static UtilityUsageEntity Usage(ServiceProviderEntity provider, int year, int month, decimal previous, decimal current) => new()
    {
        ServiceProvider = provider, ServiceProviderId = provider.Id, Year = year, Month = month, PreviousReading = previous, CurrentReading = current
    };

    [Fact]
    public void Vehicles_ListsOnlyActiveOnes_WithThePlateOrNothingForVehiclesWithoutPlate()
    {
        var view = ResidentServiceView.Build(
            [Vehicle(2, Bicycle, null), Vehicle(1, Motorbike, "29A112345", slot: "B1-01-02"), Vehicle(3, Motorbike, "30B999999", active: false)],
            [], []);

        Assert.Equal(
            [("Xe máy", "29A112345", "B1-01-02"), ("Xe đạp", (string?)null, (string?)null)],
            view.Vehicles.Select(v => (v.VehicleType, v.Plate, v.SlotCode)));
    }

    [Fact]
    public void ParkingFees_KeepOnlyLinesChargedByVehicle_NewestPeriodFirst()
    {
        var view = ResidentServiceView.Build([], [
            Line(ParkingFee(), 1, 2026, 11, BillingPeriodKind.PhiChungCu, 2, 70_000m, 140_000m),
            Line(ManagementFee(), 1, 2026, 11, BillingPeriodKind.PhiChungCu, 1, 7_000m, 7_000m),
            Line(ParkingFee(), 2, 2026, 12, BillingPeriodKind.PhiChungCu, 3, 70_000m, 210_000m)
        ], []);

        Assert.Equal([(2026, 12, 3m, 210_000m), (2026, 11, 2m, 140_000m)],
            view.ParkingFees.Select(f => (f.Year, f.Month, f.Quantity, f.Amount)));
        Assert.All(view.ParkingFees, f => Assert.Equal("GUIXE_XEMAY", f.Code));
    }

    [Fact]
    public void ParkingFees_AreLimitedToTheTwelveNewestPeriods()
    {
        var lines = Enumerable.Range(1, 14)
            .Select(i => Line(ParkingFee(), i, 2025 + (i - 1) / 12, (i - 1) % 12 + 1, BillingPeriodKind.PhiChungCu, 1, 70_000m, 70_000m))
            .ToList();

        var view = ResidentServiceView.Build([], lines, []);

        Assert.Equal(12, view.ParkingFees.Count);
        // 14 kỳ từ 01/2025 đến 02/2026: hai kỳ cũ nhất (01/2025, 02/2025) bị bỏ
        Assert.Equal((2026, 2), (view.ParkingFees[0].Year, view.ParkingFees[0].Month));
        Assert.Equal((2025, 3), (view.ParkingFees[^1].Year, view.ParkingFees[^1].Month));
    }

    [Fact]
    public void Usage_IsMatchedWithTheUtilityPeriodOfTheNextMonth_AndTheSameProvider()
    {
        var view = ResidentServiceView.Build([], [
            Line(UtilityFee(Power), 7, 2026, 12, BillingPeriodKind.ThuHo, 120m, 2_375m, 285_000m, RateSource.BacThang),
            // Cùng kỳ nhưng của nhà cung cấp nước: không được ghép vào chỉ số điện
            Line(UtilityFee(Water), 7, 2026, 12, BillingPeriodKind.ThuHo, 10m, 15_000m, 150_000m)
        ], [Usage(Power, 2026, 11, 0m, 120m), Usage(Water, 2026, 11, 0m, 10m)]);

        var power = view.Usages.Single(u => u.ProviderName == "EVN");
        Assert.Equal((7, 2026, 12, 2_375m, 285_000m, RateSource.BacThang),
            (power.BillingPeriodId, power.PeriodYear, power.PeriodMonth, power.Rate, power.Amount, power.RateSource));
        Assert.Equal((120m, "kWh", UtilityServiceType.Dien), (power.Consumption, power.Unit, power.ServiceType));
        Assert.Equal(150_000m, view.Usages.Single(u => u.ProviderName == "Cấp nước").Amount);
    }

    [Fact]
    public void Usage_OfDecember_IsMatchedWithTheJanuaryPeriodOfTheNextYear()
    {
        var view = ResidentServiceView.Build([], [
            Line(UtilityFee(Power), 8, 2027, 1, BillingPeriodKind.ThuHo, 40m, 2_000m, 80_000m)
        ], [Usage(Power, 2026, 12, 100m, 140m)]);

        var usage = Assert.Single(view.Usages);
        Assert.Equal((2027, 1, 80_000m), (usage.PeriodYear, usage.PeriodMonth, usage.Amount));
    }

    [Fact]
    public void Usage_NotYetInAPeriod_HasNoPeriodAndNoMoney()
    {
        var view = ResidentServiceView.Build([], [
            // Cùng tháng nhưng là kỳ phí chung cư, và kỳ thu hộ của tháng khác: đều không phải kỳ của chỉ số này
            Line(ManagementFee(), 3, 2026, 12, BillingPeriodKind.PhiChungCu, 1, 7_000m, 7_000m),
            Line(UtilityFee(Power), 4, 2026, 11, BillingPeriodKind.ThuHo, 5m, 2_000m, 10_000m)
        ], [Usage(Power, 2026, 11, 0m, 120m)]);

        var usage = Assert.Single(view.Usages);
        Assert.Equal((null, null, null, null, null),
            (usage.BillingPeriodId, usage.PeriodYear, usage.PeriodMonth, usage.Amount, usage.RateSource));
    }

    [Fact]
    public void Usages_AreLimitedToTheTwelveNewestMonthsWithReadings_BothProvidersOfAMonthStay()
    {
        var usages = new List<UtilityUsageEntity>();
        for (var i = 0; i < 14; i++)
        {
            var date = new DateOnly(2025, 1, 1).AddMonths(i);
            usages.Add(Usage(Power, date.Year, date.Month, i * 10, i * 10 + 5));
        }
        usages.Add(Usage(Water, 2026, 2, 0m, 3m));

        var view = ResidentServiceView.Build([], [], usages);

        Assert.Equal(13, view.Usages.Count);
        Assert.Equal([(2026, 2, "Cấp nước"), (2026, 2, "EVN")],
            view.Usages.Take(2).Select(u => (u.Year, u.Month, u.ProviderName)));
        Assert.Equal((2025, 3), (view.Usages[^1].Year, view.Usages[^1].Month));
    }
}

using BlueMoonApartementManagementConsole.Data.Seed;
using BlueMoonApartementManagementConsole.Models.Entities;

namespace BlueMoonApartementManagementConsole.Tests.Services;

/// <summary>Unit test phần quyết định tạo khoản phí gửi xe mặc định lúc khởi động (PBI-039).</summary>
[Trait("PBI", "PBI-039")]
public sealed class ParkingFeeSeederTests
{
    private static readonly DateOnly Today = new(2026, 12, 17);
    private static readonly DateTimeOffset Now = new(2026, 12, 17, 9, 0, 0, TimeSpan.Zero);

    private static readonly VehicleTypeEntity[] Types =
    [
        new() { Id = 1, Name = "Xe máy", IsActive = true },
        new() { Id = 2, Name = "Ô tô", IsActive = true },
        new() { Id = 3, Name = "Xe điện", IsActive = true },
        new() { Id = 4, Name = "Xe đạp", IsActive = true }
    ];

    private static IReadOnlyList<FeeItemEntity> Plan(
        VehicleTypeEntity[]? types = null, int[]? typesWithFee = null, string[]? codes = null, bool enabled = true) =>
        ParkingFeeSeeder.Plan(types ?? Types, typesWithFee ?? [], codes ?? [], enabled, 7, Now, Today);

    [Fact]
    public void Plan_CreatesMotorbikeAndCarAtTheAssignedPrices_FromTheFirstOfTheMonth()
    {
        var planned = Plan();

        Assert.Equal(["GUIXE_XEMAY", "GUIXE_OTO"], planned.Select(f => f.Code));
        Assert.Equal([(int?)1, 2], planned.Select(f => f.VehicleTypeId));
        Assert.Equal([70_000m, 1_200_000m], planned.Select(f => Assert.Single(f.Rates).Rate));
        Assert.All(planned, f =>
        {
            Assert.Equal(new DateOnly(2026, 12, 1), Assert.Single(f.Rates).EffectiveFrom);
            Assert.Equal(FeeType.BatBuoc, f.FeeType);
            Assert.Equal(FeeScope.Chung, f.FeeScope);
            Assert.Equal(FeeCycle.Thang, f.FeeCycle);
            Assert.Equal(CalculationBasis.PhuongTien, f.CalculationBasis);
            Assert.Equal(RateMode.Chung, f.RateMode);
            Assert.Equal("xe", f.Unit);
            Assert.Equal(7, f.CreatedById);
        });
    }

    [Fact]
    public void Plan_SkipsVehicleTypeThatAlreadyHasAFeeItem()
    {
        Assert.Equal("GUIXE_OTO", Assert.Single(Plan(typesWithFee: [1])).Code);
    }

    [Fact]
    public void Plan_SkipsCodeThatSomeoneAlreadyUses()
    {
        Assert.Equal("GUIXE_XEMAY", Assert.Single(Plan(codes: ["GUIXE_OTO"])).Code);
    }

    [Fact]
    public void Plan_SkipsRenamedOrStoppedVehicleType()
    {
        VehicleTypeEntity[] types =
        [
            new() { Id = 1, Name = "Xe hai bánh", IsActive = true },
            new() { Id = 2, Name = "Ô tô", IsActive = false }
        ];

        Assert.Empty(Plan(types: types));
    }

    [Fact]
    public void Plan_DoesNothingWhenServicesAreTurnedOff()
    {
        Assert.Empty(Plan(enabled: false));
    }
}

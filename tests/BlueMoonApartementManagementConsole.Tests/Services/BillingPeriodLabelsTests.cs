using BlueMoonApartementManagementConsole.Models;
using BlueMoonApartementManagementConsole.Models.Entities;

namespace BlueMoonApartementManagementConsole.Tests.Services;

/// <summary>Cách gọi kỳ thu theo loại và tháng tiêu thụ của kỳ thu hộ (G6-14, G6-15).</summary>
[Trait("PBI", "PBI-040")]
public class BillingPeriodLabelsTests
{
    [Fact]
    public void CommonFeePeriod_KeepsTheOldWording()
    {
        Assert.Equal("kỳ thu tháng 12/2026", BillingPeriodLabels.Phrase(BillingPeriodKind.PhiChungCu, 2026, 12));
        Assert.Equal("tháng 03/2027", BillingPeriodLabels.MonthPhrase(BillingPeriodKind.PhiChungCu, 2027, 3));
        Assert.Equal("Phí chung cư 12/2026", BillingPeriodLabels.Name(BillingPeriodKind.PhiChungCu, 2026, 12));
    }

    [Fact]
    public void UtilityPeriod_IsCalledAUtilityPeriod()
    {
        Assert.Equal("kỳ thu hộ tháng 12/2026", BillingPeriodLabels.Phrase(BillingPeriodKind.ThuHo, 2026, 12));
        Assert.Equal("thu hộ tháng 03/2027", BillingPeriodLabels.MonthPhrase(BillingPeriodKind.ThuHo, 2027, 3));
        Assert.Equal("Thu hộ 12/2026", BillingPeriodLabels.Name(BillingPeriodKind.ThuHo, 2026, 12));
    }

    [Theory]
    [InlineData(2026, 12, 2026, 11)]
    [InlineData(2026, 2, 2026, 1)]
    [InlineData(2027, 1, 2026, 12)] // giao năm: kỳ thu hộ tháng 1 lấy chỉ số tháng 12 năm trước
    public void ConsumptionMonth_IsTheMonthBeforeThePeriod(int year, int month, int consumptionYear, int consumptionMonth) =>
        Assert.Equal((consumptionYear, consumptionMonth), BillingPeriodLabels.ConsumptionMonthOf(year, month));
}

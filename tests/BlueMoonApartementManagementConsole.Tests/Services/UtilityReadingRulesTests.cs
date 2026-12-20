using BlueMoonApartementManagementConsole.Infrastructure.Validation;

namespace BlueMoonApartementManagementConsole.Tests.Services;

/// <summary>Quy tắc của chỉ số công tơ điện, nước (PBI-040, AC-011, AC-012).</summary>
[Trait("PBI", "PBI-040")]
public class UtilityReadingRulesTests
{
    [Theory]
    [InlineData("0")]
    [InlineData("1")]
    [InlineData("120.5")]
    [InlineData("33.55")]
    [InlineData("99999999.99")]
    public void IsValidReading_AcceptsNonNegativeNumbersWithUpToTwoDecimals(string value) =>
        Assert.True(UtilityReadingRules.IsValidReading(decimal.Parse(value, System.Globalization.CultureInfo.InvariantCulture)));

    [Theory]
    [InlineData("-0.01")]
    [InlineData("-1")]
    [InlineData("1.234")]
    [InlineData("0.001")]
    [InlineData("100000000")]
    [InlineData("99999999.991")]
    public void IsValidReading_RejectsNegativeTooLargeOrMoreThanTwoDecimals(string value) =>
        Assert.False(UtilityReadingRules.IsValidReading(decimal.Parse(value, System.Globalization.CultureInfo.InvariantCulture)));

    [Theory]
    [InlineData("12.5", "12,5")]
    [InlineData("40", "40")]
    [InlineData("40.00", "40")]
    [InlineData("0", "0")]
    [InlineData("1234.56", "1234,56")]
    public void Format_UsesACommaAndDropsTrailingZeros(string value, string expected) =>
        Assert.Equal(expected, UtilityReadingRules.Format(decimal.Parse(value, System.Globalization.CultureInfo.InvariantCulture)));

    [Fact]
    public void MaxReading_FitsTheQuantityColumnOfAReceivable()
    {
        // receivables.Quantity là numeric(10,2): 8 chữ số nguyên và 2 chữ số thập phân
        Assert.Equal(99_999_999.99m, UtilityReadingRules.MaxReading);
    }
}

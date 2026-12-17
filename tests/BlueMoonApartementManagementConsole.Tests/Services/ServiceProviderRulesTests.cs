using BlueMoonApartementManagementConsole.Infrastructure.Validation;

namespace BlueMoonApartementManagementConsole.Tests.Services;

/// <summary>Unit test chuẩn hóa và kiểm số điện thoại, số tài khoản của nhà cung cấp thu hộ (PBI-040, G6-7).</summary>
[Trait("PBI", "PBI-040")]
public sealed class ServiceProviderRulesTests
{
    [Theory]
    [InlineData(null, null)]
    [InlineData("", null)]
    [InlineData("   ", null)]
    [InlineData(" 1234 5678 90 ", "1234567890")]
    [InlineData("0901\t234 567", "0901234567")]
    public void Normalize_RemovesAllWhitespace_AndTreatsBlankAsMissing(string? input, string? expected) =>
        Assert.Equal(expected, ServiceProviderRules.Normalize(input));

    [Theory]
    [InlineData("123456", true)]
    [InlineData("12345678901234567890", true)]
    [InlineData("12345", false)]
    [InlineData("123456789012345678901", false)]
    [InlineData("12345a", false)]
    [InlineData("1234-5678", false)]
    [InlineData("١٢٣٤٥٦٧٨", false)] // chữ số Ả Rập không phải chữ số 0–9
    public void BankAccount_OnlyDigits_SixToTwenty(string normalized, bool expected) =>
        Assert.Equal(expected, ServiceProviderRules.IsValidBankAccount(normalized));

    [Theory]
    [InlineData("19001006", true)]
    [InlineData("0901234567", true)]
    [InlineData("+842838221234", true)]
    [InlineData("1234567", false)]
    [InlineData("1234567890123456", false)]
    [InlineData("090123456a", false)]
    [InlineData("84+2838221234", false)]
    public void Phone_EightToFifteenDigits_WithOptionalLeadingPlus(string normalized, bool expected) =>
        Assert.Equal(expected, ServiceProviderRules.IsValidPhone(normalized));
}

using BlueMoonApartementManagementConsole.Infrastructure.Validation;

namespace BlueMoonApartementManagementConsole.Tests.Security;

/// <summary>
/// Chuẩn hóa và định dạng biển số xe (PBI-039, G6-7, mục 5.2 D), không cần database.
/// Mọi biển số trong test là dữ liệu giả (RSK-008).
/// </summary>
public class PlateRulesTests
{
    [Theory]
    [Trait("TestId", "P3")]
    [InlineData("29A-123.45", "29A12345")]
    [InlineData(" 29a 123.45 ", "29A12345")]
    [InlineData("29A12345", "29A12345")]
    [InlineData("30LD-123.45", "30LD12345")]
    [InlineData("\t51g 123.45", "51G12345")]
    public void Normalize_UppercasesAndDropsSpacesDashesAndDots(string raw, string expected)
    {
        Assert.Equal(expected, PlateRules.Normalize(raw));
    }

    [Theory]
    [Trait("TestId", "P3")]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("-.- .")]
    public void Normalize_NothingLeft_ReturnsEmpty(string? raw)
    {
        Assert.Equal(string.Empty, PlateRules.Normalize(raw));
    }

    [Theory]
    [Trait("TestId", "P4")]
    [InlineData("30A12345")]   // ô tô
    [InlineData("30A1234")]    // ô tô, biển 4 số
    [InlineData("29B112345")]  // xe máy 29-B1 123.45
    [InlineData("30LD12345")]  // hai chữ cái
    [InlineData("51G123456")]  // 6 chữ số
    public void IsValid_AcceptsVietnameseCivilPlates(string normalized)
    {
        Assert.True(PlateRules.IsValid(normalized), normalized);
    }

    [Theory]
    [Trait("TestId", "P4")]
    [InlineData("")]
    [InlineData("ABC")]
    [InlineData("1234567")]
    [InlineData("29A123")]       // thiếu số
    [InlineData("29A1234567")]   // thừa số
    [InlineData("2A12345")]      // tỉnh chỉ 1 chữ số
    [InlineData("29ABC12345")]   // 3 chữ cái
    [InlineData("29A12345X")]    // chữ cái ở cuối
    [InlineData("29a12345")]     // chưa chuẩn hóa (chữ thường)
    [InlineData("29A-12345")]    // chưa chuẩn hóa (có dấu gạch)
    public void IsValid_RejectsWrongFormats(string normalized)
    {
        Assert.False(PlateRules.IsValid(normalized), normalized);
    }
}

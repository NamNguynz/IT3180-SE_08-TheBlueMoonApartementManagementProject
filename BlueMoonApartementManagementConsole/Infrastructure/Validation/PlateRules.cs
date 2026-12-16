using System.Text.RegularExpressions;

namespace BlueMoonApartementManagementConsole.Infrastructure.Validation;

/// <summary>
/// Chuẩn hóa và kiểm định dạng biển số xe (G6-7). Biển số lưu và so sánh theo bản đã chuẩn hóa,
/// nên "29A-123.45", " 29a 123.45 " và "29A12345" là cùng một biển.
/// </summary>
public static partial class PlateRules
{
    /// <summary>Hai chữ số tỉnh, một hoặc hai chữ cái, rồi 4 đến 6 chữ số. Biển ngoại giao, quân đội không thuộc phạm vi.</summary>
    [GeneratedRegex("^[0-9]{2}[A-Z]{1,2}[0-9]{4,6}$")]
    private static partial Regex PlatePattern();

    /// <summary>Viết hoa, bỏ khoảng trắng, "-" và ".". Chuỗi null hoặc chỉ có ký tự bị bỏ cho kết quả rỗng.</summary>
    public static string Normalize(string? plate)
    {
        if (string.IsNullOrEmpty(plate))
            return string.Empty;

        var buffer = new System.Text.StringBuilder(plate.Length);
        foreach (var ch in plate)
        {
            if (char.IsWhiteSpace(ch) || ch is '-' or '.')
                continue;
            buffer.Append(char.ToUpperInvariant(ch));
        }
        return buffer.ToString();
    }

    /// <summary>Kiểm định dạng; chuỗi truyền vào phải là kết quả của <see cref="Normalize"/>.</summary>
    public static bool IsValid(string normalizedPlate) => PlatePattern().IsMatch(normalizedPlate);
}

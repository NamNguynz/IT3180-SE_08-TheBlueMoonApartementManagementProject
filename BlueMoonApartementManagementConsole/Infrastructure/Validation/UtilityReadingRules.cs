namespace BlueMoonApartementManagementConsole.Infrastructure.Validation;

/// <summary>
/// Quy tắc của chỉ số công tơ điện, nước (PBI-040, AC-012). Giới hạn trên bằng sức chứa của cột numeric(10,2),
/// cũng là sức chứa của số lượng ở dòng phải thu, nên lượng dùng không bao giờ làm tràn khi lập kỳ.
/// </summary>
public static class UtilityReadingRules
{
    public const decimal MaxReading = 99_999_999.99m;

    /// <summary>Số hộ tối đa trong một lần lưu.</summary>
    public const int MaxBatchSize = 500;

    /// <summary>Không âm, không quá <see cref="MaxReading"/>, tối đa hai chữ số thập phân.</summary>
    public static bool IsValidReading(decimal value) =>
        value >= 0 && value <= MaxReading && decimal.Round(value, 2) == value;

    /// <summary>Số kiểu Việt Nam, bỏ số 0 thừa: 12,5 và 40.</summary>
    public static string Format(decimal value) =>
        value.ToString("0.##", System.Globalization.CultureInfo.InvariantCulture).Replace('.', ',');
}

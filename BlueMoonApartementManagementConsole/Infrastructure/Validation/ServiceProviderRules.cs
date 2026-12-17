using System.Text.RegularExpressions;

namespace BlueMoonApartementManagementConsole.Infrastructure.Validation;

/// <summary>Chuẩn hóa và kiểm số điện thoại, số tài khoản của nhà cung cấp thu hộ (PBI-040, G6-7).</summary>
public static partial class ServiceProviderRules
{
    public const int MaxUnitLength = 20;

    [GeneratedRegex("^[0-9]{6,20}$")]
    private static partial Regex BankAccountRegex();

    [GeneratedRegex(@"^\+?[0-9]{8,15}$")]
    private static partial Regex PhoneRegex();

    /// <summary>Bỏ mọi khoảng trắng; trống thì coi như không nhập (null).</summary>
    public static string? Normalize(string? value)
    {
        if (value is null)
            return null;
        var compact = string.Concat(value.Where(c => !char.IsWhiteSpace(c)));
        return compact.Length == 0 ? null : compact;
    }

    /// <summary>Số tài khoản đã chuẩn hóa: chỉ chữ số, 6–20 ký tự.</summary>
    public static bool IsValidBankAccount(string normalized) => BankAccountRegex().IsMatch(normalized);

    /// <summary>Số điện thoại đã chuẩn hóa: 8–15 chữ số, cho phép dấu + ở đầu.</summary>
    public static bool IsValidPhone(string normalized) => PhoneRegex().IsMatch(normalized);
}

using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;

namespace BlueMoonApartementManagementConsole.Services;

/// <summary>
/// Mã giao dịch của mã thanh toán QR (PBI-020): "BM" + 8 ký tự ngẫu nhiên. Đây là chìa khóa để bộ khớp biết
/// tiền về thuộc hộ nào, kỳ nào, nên chỉ dùng mã này trong nội dung chuyển khoản, không dùng tên hay CCCD.
///
/// Bảng chữ 32 ký tự: A–Z bỏ I và O (dễ nhầm với 1 và 0) cộng 2–9. 32 = 2^5 nên lấy 5 bit thấp của mỗi byte ngẫu nhiên
/// là chọn đều. 8 ký tự cho 32^8 ≈ 1,1 nghìn tỷ mã, trùng gần như không xảy ra (DB vẫn có index unique để chặn).
/// </summary>
public static partial class PaymentReference
{
    public const string Prefix = "BM";
    public const string Alphabet = "ABCDEFGHJKLMNPQRSTUVWXYZ23456789";
    public const int RandomLength = 8;
    public const int Length = 10;

    public static string New()
    {
        Span<byte> bytes = stackalloc byte[RandomLength];
        RandomNumberGenerator.Fill(bytes);

        var builder = new StringBuilder(Prefix, Length);
        foreach (var value in bytes)
            builder.Append(Alphabet[value & 31]);
        return builder.ToString();
    }

    /// <summary>
    /// Các mã giao dịch xuất hiện trong nội dung chuyển khoản. Ngân hàng có thể đổi chữ hoa/thường hoặc bỏ dấu cách,
    /// nên tìm trên chữ hoa và không đòi khoảng trắng quanh mã.
    /// </summary>
    public static IReadOnlyList<string> FindIn(string? content) =>
        string.IsNullOrEmpty(content)
            ? []
            : ReferencePattern().Matches(content.ToUpperInvariant()).Select(m => m.Value).Distinct().ToList();

    public static bool IsWellFormed(string? value) =>
        value is { Length: Length } && ReferencePattern().IsMatch(value) && value.StartsWith(Prefix, StringComparison.Ordinal);

    /// <summary>Nội dung chuyển khoản không dấu: "Thanh toan can ho A-501 ky 12/2026 BM7K3QZ9PA".</summary>
    public static string TransferContent(string apartmentCode, int year, int month, string reference) =>
        $"Thanh toan can ho {Ascii(apartmentCode)} ky {month:00}/{year} {reference}";

    // Nội dung chuyển khoản ở nhiều ngân hàng không nhận chữ có dấu
    private static string Ascii(string value)
    {
        var builder = new StringBuilder(value.Length);
        foreach (var c in value.Normalize(NormalizationForm.FormD))
        {
            if (CharUnicodeInfo.GetUnicodeCategory(c) == UnicodeCategory.NonSpacingMark)
                continue;
            builder.Append(c switch { 'đ' => 'd', 'Đ' => 'D', _ => c });
        }
        return builder.ToString().Normalize(NormalizationForm.FormC);
    }

    [GeneratedRegex("BM[A-HJ-NP-Z2-9]{8}", RegexOptions.CultureInvariant)]
    private static partial Regex ReferencePattern();
}

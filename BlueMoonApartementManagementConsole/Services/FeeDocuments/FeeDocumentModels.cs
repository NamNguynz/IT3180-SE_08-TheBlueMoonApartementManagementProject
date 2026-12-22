using System.Globalization;
using System.Text.RegularExpressions;

namespace BlueMoonApartementManagementConsole.Services;

// Nội dung một chứng từ (PBI-021), dựng từ số liệu kỳ thu rồi FeeDocumentPdf vẽ ra PDF.
// Tách khỏi phần vẽ để test kiểm được số liệu mà không phải đọc lại file PDF.

/// <summary>
/// Cách viết số tiền, số lượng, ngày giờ trên chứng từ và thông báo: 507.500 đ, 72,5, 31/12/2026, giờ Việt Nam.
/// Tự đặt dấu phân cách thay vì dựa vào văn hóa vi-VN của máy chủ để máy Mac và Docker ra cùng một chữ.
/// </summary>
public static class FeeDocumentFormat
{
    private static readonly NumberFormatInfo Vietnamese = new() { NumberGroupSeparator = ".", NumberDecimalSeparator = "," };
    private static readonly TimeSpan VietnamOffset = TimeSpan.FromHours(7);

    public static string Money(decimal value) => value.ToString("#,##0", Vietnamese) + " đ";
    public static string Number(decimal value) => value.ToString("#,##0.##", Vietnamese);
    public static string Date(DateOnly value) => value.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture);
    public static string Date(DateTimeOffset value) => Date(DateOnly.FromDateTime(value.ToOffset(VietnamOffset).DateTime));
    public static string DateAndTime(DateTimeOffset value) =>
        value.ToOffset(VietnamOffset).ToString("HH:mm dd/MM/yyyy", CultureInfo.InvariantCulture);
}

/// <summary>Tên file PDF chỉ gồm chữ không dấu, số và gạch ngang để trình duyệt nào cũng lưu đúng tên.</summary>
public static partial class FeeDocumentFileNames
{
    public static string Notice(DocumentPeriod period, string apartmentCode) =>
        $"giay-bao-phi-{PeriodSlug(period)}-{Slug(apartmentCode)}.pdf";

    public static string AllNotices(DocumentPeriod period) => $"giay-bao-phi-{PeriodSlug(period)}-tat-ca-cac-ho.pdf";

    public static string Receipt(string receiptNumber) => $"bien-nhan-{Slug(receiptNumber)}.pdf";

    private static string PeriodSlug(DocumentPeriod period) =>
        $"{(period.Kind == BillingPeriodKind.ThuHo ? "thu-ho" : "phi-chung-cu")}-{period.Year}-{period.Month:00}";

    private static string Slug(string value) => UnsafeCharacters().Replace(value, "-").Trim('-');

    [GeneratedRegex("[^A-Za-z0-9-]+")]
    private static partial Regex UnsafeCharacters();
}

public sealed record DocumentPeriod(BillingPeriodKind Kind, int Year, int Month, DateOnly ChargeDate, DateOnly DueDate);

public sealed record DocumentHousehold(
    int HouseholdId, string HouseholdNumber, string HeadName, string ApartmentCode, string Building);

/// <summary>Một khoản thu trên giấy báo: số lượng × đơn giá = thành tiền, như bảng kê của kỳ.</summary>
public sealed record FeeNoticeLine(
    string Code, string Name, CalculationBasis? Basis, decimal Quantity, decimal Rate, RateSource RateSource, decimal Amount);

/// <summary>Giấy báo phí của một hộ trong một kỳ: các khoản phải nộp, đã nộp tới lúc lập, còn phải nộp.</summary>
public sealed record FeeNoticeDocument(
    DocumentPeriod Period,
    DocumentHousehold Household,
    IReadOnlyList<FeeNoticeLine> Lines,
    decimal AmountDue,
    decimal AmountPaid,
    decimal Remaining,
    DateTimeOffset IssuedAt);

/// <summary>Biên nhận một lần nộp, kèm tình hình kỳ thu của hộ tính tới hết lần nộp này.</summary>
public sealed record PaymentReceiptDocument(
    string ReceiptNumber,
    DocumentPeriod Period,
    DocumentHousehold Household,
    decimal Amount,
    DateTimeOffset PaidAt,
    PaymentMethod Method,
    string? Reference,
    string? PayerName,
    string? Note,
    string RecordedBy,
    DateTimeOffset RecordedAt,
    decimal AmountDue,
    decimal PaidToDate,
    decimal RemainingAfter,
    DateTimeOffset IssuedAt);

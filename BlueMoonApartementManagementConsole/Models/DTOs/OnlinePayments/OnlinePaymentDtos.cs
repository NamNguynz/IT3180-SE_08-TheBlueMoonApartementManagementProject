using System.ComponentModel.DataAnnotations;

namespace BlueMoonApartementManagementConsole.Models.DTOs;

// ---- Cư dân: mã thanh toán QR (PBI-020) ----

/// <summary>Cư dân tạo mã QR cho một kỳ của hộ mình; số tiền có thể chỉ là một phần số còn thiếu. Không gửi id hộ.</summary>
public sealed record CreatePaymentIntentRequest
{
    [Range(1, int.MaxValue)]
    public int BillingPeriodId { get; init; }

    public decimal Amount { get; init; }
}

/// <summary>Mã thanh toán của hộ: dùng để hiện QR, mã giao dịch, đếm ngược và trạng thái.</summary>
public sealed record PaymentIntentResponse(
    int Id,
    string Reference,
    int BillingPeriodId,
    int Year,
    int Month,
    BillingPeriodKind Kind,
    decimal Amount,
    string TransferContent,
    PaymentIntentStatus Status,
    DateTimeOffset CreatedAt,
    DateTimeOffset ExpiresAt,
    string? ReceiptNumber,
    string QrImageUrl,
    string DemoBankUrl,
    string? UnmatchedNote);

// ---- Ngân hàng demo (trang ẩn danh mở từ QR) ----

/// <summary>Thông tin chuyển khoản điền sẵn trên trang ngân hàng demo. Không kèm thông tin hộ ngoài nội dung chuyển khoản.</summary>
public sealed record DemoBankIntentResponse(
    string Reference,
    decimal Amount,
    string TransferContent,
    string BankName,
    string AccountNumber,
    string AccountName,
    PaymentIntentStatus Status,
    DateTimeOffset ExpiresAt);

public sealed record DemoTransferRequest
{
    [Required]
    public DemoTransferKind? Kind { get; init; }
}

/// <summary>Ngân hàng nhận về: đã khớp và ghi lần nộp, vào hàng đợi đối soát, hoặc là giao dịch trùng đã bỏ qua.</summary>
public enum BankReceiveOutcome { DaKhop, ChoDoiSoat, Trung }

public sealed record DemoTransferResponse(
    BankReceiveOutcome Outcome,
    string Message,
    decimal Amount,
    string Content,
    string? ReceiptNumber);

// ---- Kế toán/BQT: đối soát chuyển khoản ----

/// <summary>Một giao dịch ngân hàng; hộ và kỳ lấy từ lần nộp đã ghi, nếu chưa ghi thì từ mã thanh toán tìm thấy.</summary>
public sealed record BankTransactionResponse(
    int Id,
    string ExternalId,
    string Gateway,
    DateTimeOffset TransactionDate,
    string Content,
    decimal Amount,
    string? ReferenceCode,
    BankTransactionStatus Status,
    DateTimeOffset ReceivedAt,
    string? MatchNote,
    string? IntentReference,
    decimal? IntentAmount,
    PaymentIntentStatus? IntentStatus,
    int? HouseholdId,
    string? HouseholdNumber,
    string? ApartmentCode,
    int? BillingPeriodId,
    int? PeriodYear,
    int? PeriodMonth,
    BillingPeriodKind? PeriodKind,
    string? ReceiptNumber,
    string? ReviewNote,
    string? ReviewedBy,
    DateTimeOffset? ReviewedAt);

/// <summary>Mã thanh toán cư dân đã tạo gần đây, để Kế toán đối chiếu với giao dịch.</summary>
public sealed record PaymentIntentSummaryResponse(
    int Id,
    string Reference,
    string HouseholdNumber,
    string ApartmentCode,
    int Year,
    int Month,
    BillingPeriodKind Kind,
    decimal Amount,
    PaymentIntentStatus Status,
    string CreatedBy,
    DateTimeOffset CreatedAt,
    DateTimeOffset ExpiresAt,
    string? ReceiptNumber);

/// <summary>Kế toán khớp tay một giao dịch vào kỳ thu của một hộ; ghi lần nộp bằng đúng số tiền giao dịch.</summary>
public sealed record MatchBankTransactionRequest
{
    [Range(1, int.MaxValue)]
    public int BillingPeriodId { get; init; }

    [Range(1, int.MaxValue)]
    public int HouseholdId { get; init; }

    [StringLength(300)]
    public string? Note { get; init; }
}

public sealed record RejectBankTransactionRequest
{
    [StringLength(300)]
    public string? Note { get; init; }
}

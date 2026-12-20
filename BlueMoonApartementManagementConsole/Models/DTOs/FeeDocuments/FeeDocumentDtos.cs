namespace BlueMoonApartementManagementConsole.Models.DTOs;

// ---- Kế toán: chứng từ của một kỳ thu (PBI-021) ----

/// <summary>Trang Chứng từ thu phí: các hộ của kỳ (số phải thu, đã nộp, đã gửi giấy báo chưa) và các biên nhận của kỳ.</summary>
public sealed record FeeDocumentPeriodResponse(
    int BillingPeriodId,
    int Year,
    int Month,
    BillingPeriodKind Kind,
    DateOnly DueDate,
    IReadOnlyList<FeeDocumentHouseholdResponse> Households,
    IReadOnlyList<FeeDocumentReceiptResponse> Receipts);

public sealed record FeeDocumentHouseholdResponse(
    int HouseholdId,
    string HouseholdNumber,
    string ApartmentCode,
    string Building,
    decimal AmountDue,
    decimal AmountPaid,
    decimal Remaining,
    PaymentStatus Status,
    // Lúc giấy báo được gửi lên cổng cư dân; null nếu chưa gửi
    DateTimeOffset? NoticeSentAt);

public sealed record FeeDocumentReceiptResponse(
    int PaymentId,
    string ReceiptNumber,
    int HouseholdId,
    string HouseholdNumber,
    string ApartmentCode,
    decimal Amount,
    DateTimeOffset PaidAt,
    PaymentMethod Method);

/// <summary>Kết quả gửi giấy báo: số hộ vừa gửi và số hộ đã được gửi từ trước (không gửi lại).</summary>
public sealed record SendFeeNoticesResponse(int Sent, int AlreadySent);

// ---- Cư dân: chứng từ của hộ mình ----

/// <summary>Chứng từ hộ mình được tải: giấy báo theo kỳ, biên nhận theo lần nộp (đã áp quy tắc người đã chuyển đi).</summary>
public sealed record ResidentDocumentsResponse(
    IReadOnlyList<int> NoticePeriodIds,
    IReadOnlyList<ResidentReceiptDocumentResponse> Receipts);

public sealed record ResidentReceiptDocumentResponse(int PaymentId, string ReceiptNumber);

namespace BlueMoonApartementManagementConsole.Models.Entities;

/// <summary>
/// Mã thanh toán QR cư dân tạo cho một kỳ thu của hộ mình (PBI-020). Mỗi mã có một mã giao dịch riêng
/// ("BM" + 8 ký tự) nằm trong nội dung chuyển khoản; bộ khớp dựa vào mã này để biết tiền về là của hộ nào, kỳ nào.
/// Mỗi hộ, mỗi kỳ chỉ có tối đa một mã đang chờ thanh toán (index unique có điều kiện).
/// </summary>
public class PaymentIntentEntity
{
    public int Id { get; set; }

    /// <summary>Mã giao dịch "BM" + 8 ký tự (A–Z trừ I, O và 2–9), duy nhất.</summary>
    public string Reference { get; set; } = string.Empty;

    public int HouseholdId { get; set; }
    public HouseholdEntity Household { get; set; } = null!;
    public int BillingPeriodId { get; set; }
    public BillingPeriodEntity BillingPeriod { get; set; } = null!;

    /// <summary>Số tiền cư dân chọn nộp lần này (có thể chỉ một phần số còn thiếu), đồng nguyên.</summary>
    public decimal Amount { get; set; }

    /// <summary>Nội dung chuyển khoản không dấu, có mã giao dịch, ví dụ "Thanh toan can ho A-501 ky 12/2026 BM7K3QZ9PA".</summary>
    public string TransferContent { get; set; } = string.Empty;

    public PaymentIntentStatus Status { get; set; }

    public int CreatedById { get; set; }
    public AppUserEntity CreatedBy { get; set; } = null!;
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset ExpiresAt { get; set; }

    /// <summary>Lần nộp được ghi từ giao dịch của mã này (khi đã thanh toán).</summary>
    public int? PaymentId { get; set; }
    public PaymentEntity? Payment { get; set; }
}

/// <summary>
/// Một giao dịch tiền vào tài khoản mà ngân hàng báo về (PBI-020): từ ngân hàng demo, sau này từ webhook SePay.
/// Lưu nguyên payload để đối soát. Mã giao dịch ngân hàng (ExternalId) duy nhất nên ngân hàng gửi trùng không bị xử lý hai lần.
/// Không ghi được lần nộp tự động thì nằm ở trạng thái ChuaKhop chờ Kế toán khớp tay hoặc từ chối (AC-022).
/// </summary>
public class BankTransactionEntity
{
    public int Id { get; set; }

    /// <summary>Mã giao dịch phía ngân hàng/cổng (SePay "id"); duy nhất.</summary>
    public string ExternalId { get; set; } = string.Empty;

    /// <summary>Nguồn giao dịch, ví dụ "Demo".</summary>
    public string Gateway { get; set; } = string.Empty;

    public string AccountNumber { get; set; } = string.Empty;
    public DateTimeOffset TransactionDate { get; set; }
    public string Content { get; set; } = string.Empty;

    /// <summary>"in" là tiền vào.</summary>
    public string TransferType { get; set; } = "in";

    public decimal Amount { get; set; }

    /// <summary>Mã tham chiếu của ngân hàng (không phải mã thanh toán BM...).</summary>
    public string? ReferenceCode { get; set; }

    public string RawPayload { get; set; } = string.Empty;
    public BankTransactionStatus Status { get; set; }

    /// <summary>Mã thanh toán tìm thấy trong nội dung chuyển khoản (nếu có).</summary>
    public int? IntentId { get; set; }
    public PaymentIntentEntity? Intent { get; set; }

    /// <summary>Lần nộp đã ghi từ giao dịch này (khớp tự động hoặc khớp tay).</summary>
    public int? PaymentId { get; set; }
    public PaymentEntity? Payment { get; set; }

    /// <summary>Lý do hệ thống không tự khớp, hiện cho Kế toán ở hàng đợi.</summary>
    public string? MatchNote { get; set; }

    /// <summary>Lý do Kế toán ghi khi khớp tay hoặc từ chối.</summary>
    public string? ReviewNote { get; set; }

    public int? ReviewedById { get; set; }
    public AppUserEntity? ReviewedBy { get; set; }
    public DateTimeOffset? ReviewedAt { get; set; }

    public DateTimeOffset ReceivedAt { get; set; }
}

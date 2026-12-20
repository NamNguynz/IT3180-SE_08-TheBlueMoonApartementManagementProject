using BlueMoonApartementManagementConsole.Models;
using BlueMoonApartementManagementConsole.Models.DTOs;
using BlueMoonApartementManagementConsole.Models.Entities;
using BlueMoonApartementManagementConsole.Repositories;

namespace BlueMoonApartementManagementConsole.Services;

public interface IReconciliationService
{
    Task<IReadOnlyList<BankTransactionResponse>> GetTransactionsAsync(BankTransactionStatus? status, CancellationToken ct = default);
    Task<IReadOnlyList<PaymentIntentSummaryResponse>> GetRecentIntentsAsync(CancellationToken ct = default);

    Task<FeeItemOperationResult<BankTransactionResponse>> MatchAsync(
        int actorId, string actorName, int transactionId, MatchBankTransactionRequest request, CancellationToken ct = default);

    Task<FeeItemOperationResult<BankTransactionResponse>> RejectAsync(
        int actorId, string actorName, int transactionId, RejectBankTransactionRequest request, CancellationToken ct = default);
}

/// <summary>
/// Đối soát chuyển khoản (PBI-020, AC-022): Kế toán/BQT xử lý các giao dịch hệ thống không tự khớp được.
///   - Khớp tay: chọn kỳ và hộ, ghi lần nộp bằng đúng số tiền giao dịch. Vẫn không cho ghi vượt số còn thiếu;
///     chuyển thừa thì từ chối và hoàn tiền ngoài hệ thống (hoàn tiền chưa làm, ngoài phạm vi).
///   - Từ chối: giao dịch giữ lại để tra cứu, không ghi lần nộp, số đã thu không đổi.
/// Cả hai bắt buộc ghi lý do và đều ghi nhật ký. Giao dịch đã xử lý thì không xử lý lại.
/// </summary>
public sealed class ReconciliationService(
    IOnlinePaymentRepository repo,
    IPaymentRepository payments,
    IAuditService audit,
    TimeProvider clock) : IReconciliationService
{
    private const int ListLimit = 200;
    private const int RecentIntentLimit = 50;

    public async Task<IReadOnlyList<BankTransactionResponse>> GetTransactionsAsync(
        BankTransactionStatus? status, CancellationToken ct = default) =>
        (await repo.GetTransactionsAsync(status, ListLimit, ct)).Select(Map).ToList();

    public async Task<IReadOnlyList<PaymentIntentSummaryResponse>> GetRecentIntentsAsync(CancellationToken ct = default)
    {
        await repo.ExpireOverdueAsync(clock.GetUtcNow(), ct);
        return (await repo.GetRecentIntentsAsync(RecentIntentLimit, ct))
            .Select(i => new PaymentIntentSummaryResponse(
                i.Id, i.Reference, i.Household.HouseholdNumber, i.Household.Apartment?.Code ?? string.Empty,
                i.BillingPeriod.Year, i.BillingPeriod.Month, i.BillingPeriod.Kind, i.Amount, i.Status,
                i.CreatedBy.Username, i.CreatedAt, i.ExpiresAt,
                i.PaymentId is { } paymentId ? PaymentService.ReceiptNumber(paymentId) : null))
            .ToList();
    }

    public async Task<FeeItemOperationResult<BankTransactionResponse>> MatchAsync(
        int actorId, string actorName, int transactionId, MatchBankTransactionRequest request, CancellationToken ct = default)
    {
        var note = Normalize(request.Note);
        if (note is null)
            return Invalid("Hãy ghi lý do khớp tay để lưu vết đối soát.");

        var transaction = await repo.GetTransactionAsync(transactionId, ct);
        if (transaction is null)
            return NotFound();
        if (transaction.Status != BankTransactionStatus.ChuaKhop)
            return AlreadyHandled();

        var period = await payments.GetPeriodAsync(request.BillingPeriodId, ct);
        if (period is null)
            return new(FeeItemStatus.NotFound, Message: "Không tìm thấy kỳ thu.");

        var phrase = BillingPeriodLabels.Phrase(period.Kind, period.Year, period.Month);
        var due = (await payments.GetDuesAsync(period.Id, request.HouseholdId, ct)).SingleOrDefault();
        if (due is null)
            return Invalid($"Hộ đã chọn không có khoản phải thu trong {phrase}.");

        var paid = (await payments.GetPaidAsync(period.Id, request.HouseholdId, ct)).SingleOrDefault()?.AmountPaid ?? 0;
        var remaining = due.AmountDue - paid;
        if (remaining <= 0)
            return Invalid($"Hộ {due.HouseholdNumber} đã nộp đủ {phrase}. Không ghi thêm; hãy từ chối giao dịch nếu cần hoàn tiền.");
        if (transaction.Amount > remaining)
            return Invalid(
                $"Số tiền giao dịch ({PaymentService.Money(transaction.Amount)} đ) vượt số còn thiếu của hộ {due.HouseholdNumber} " +
                $"trong {phrase} ({PaymentService.Money(remaining)} đ). Không ghi vượt; hãy từ chối giao dịch và hoàn tiền ngoài hệ thống.");

        // Mã thanh toán của giao dịch chỉ được đóng lại khi khớp đúng vào hộ và kỳ của mã đó
        var intent = transaction.Intent;
        var intentToClose = intent is not null && intent.HouseholdId == due.HouseholdId && intent.BillingPeriodId == period.Id
            ? intent.Id
            : (int?)null;

        var now = clock.GetUtcNow();
        var payment = new PaymentEntity
        {
            BillingPeriodId = period.Id,
            HouseholdId = due.HouseholdId,
            Amount = transaction.Amount,
            PaidAt = transaction.TransactionDate,
            Method = PaymentMethod.ChuyenKhoan,
            Reference = intent?.Reference ?? transaction.ReferenceCode ?? $"GD-{transaction.Id}",
            Note = $"Khớp tay giao dịch {transaction.Gateway} #{transaction.Id}: {note}",
            RecordedById = actorId,
            RecordedAt = now
        };
        var content = Shorten(transaction.Content, 60);
        var amount = transaction.Amount;

        var saved = await repo.SaveMatchAsync(transaction.Id, intentToClose, requirePendingIntent: false, payment,
            due.AmountDue, actorId, note, now, ct);
        switch (saved)
        {
            case MatchSaveResult.AlreadyHandled:
                return AlreadyHandled();
            case MatchSaveResult.ExceedsDue:
            case MatchSaveResult.Conflict:
            case MatchSaveResult.IntentChanged:
                return new(FeeItemStatus.Conflict, Message:
                    "Vừa có lần nộp khác được ghi cho hộ này nên số còn thiếu đã thay đổi. Hãy tải lại và kiểm tra trước khi khớp.");
        }

        await audit.LogAsync(AuditAction.ManualMatchBankTransfer, actorName, actorId, transactionId.ToString(),
            $"Giao dịch #{transactionId} ({PaymentService.Money(amount)} đ, \"{content}\") → hộ {due.HouseholdNumber}, {phrase}, " +
            $"biên nhận {PaymentService.ReceiptNumber(payment.Id)}. Lý do: {Shorten(note, 200)}",
            ct);
        return new(FeeItemStatus.Success, Map((await repo.GetTransactionAsync(transactionId, ct))!));
    }

    public async Task<FeeItemOperationResult<BankTransactionResponse>> RejectAsync(
        int actorId, string actorName, int transactionId, RejectBankTransactionRequest request, CancellationToken ct = default)
    {
        var note = Normalize(request.Note);
        if (note is null)
            return Invalid("Hãy ghi lý do từ chối để lưu vết đối soát.");

        var transaction = await repo.GetTransactionAsync(transactionId, ct);
        if (transaction is null)
            return NotFound();
        if (transaction.Status != BankTransactionStatus.ChuaKhop)
            return AlreadyHandled();

        transaction.Status = BankTransactionStatus.TuChoi;
        transaction.ReviewNote = note;
        transaction.ReviewedById = actorId;
        transaction.ReviewedAt = clock.GetUtcNow();
        await repo.SaveChangesAsync(ct);

        await audit.LogAsync(AuditAction.RejectBankTransfer, actorName, actorId, transactionId.ToString(),
            $"Từ chối giao dịch #{transactionId} ({PaymentService.Money(transaction.Amount)} đ, \"{Shorten(transaction.Content, 60)}\"). " +
            $"Lý do: {Shorten(note, 200)}",
            ct);
        return new(FeeItemStatus.Success, Map((await repo.GetTransactionAsync(transactionId, ct))!));
    }

    // ---- Map ----

    internal static BankTransactionResponse Map(BankTransactionEntity b)
    {
        // Hộ và kỳ: theo lần nộp đã ghi (khớp tay có thể khác mã); chưa ghi thì theo mã thanh toán tìm thấy
        var household = b.Payment?.Household ?? b.Intent?.Household;
        var period = b.Payment?.BillingPeriod ?? b.Intent?.BillingPeriod;
        return new BankTransactionResponse(
            b.Id, b.ExternalId, b.Gateway, b.TransactionDate, b.Content, b.Amount, b.ReferenceCode, b.Status, b.ReceivedAt,
            b.MatchNote, b.Intent?.Reference, b.Intent?.Amount, b.Intent?.Status,
            household?.Id, household?.HouseholdNumber, household?.Apartment?.Code,
            period?.Id, period?.Year, period?.Month, period?.Kind,
            b.PaymentId is { } paymentId ? PaymentService.ReceiptNumber(paymentId) : null,
            b.ReviewNote, b.ReviewedBy?.Username, b.ReviewedAt);
    }

    private static string? Normalize(string? value) =>
        string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    private static string Shorten(string value, int max) =>
        value.Length <= max ? value : value[..(max - 1)] + "…";

    private static FeeItemOperationResult<BankTransactionResponse> Invalid(string message) =>
        new(FeeItemStatus.Invalid, Message: message);

    private static FeeItemOperationResult<BankTransactionResponse> NotFound() =>
        new(FeeItemStatus.NotFound, Message: "Không tìm thấy giao dịch.");

    private static FeeItemOperationResult<BankTransactionResponse> AlreadyHandled() =>
        new(FeeItemStatus.Conflict, Message: "Giao dịch này đã được xử lý. Hãy tải lại danh sách.");
}

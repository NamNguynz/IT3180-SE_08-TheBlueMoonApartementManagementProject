using System.Text.Json;
using BlueMoonApartementManagementConsole.Models;
using BlueMoonApartementManagementConsole.Models.DTOs;
using BlueMoonApartementManagementConsole.Models.Entities;
using BlueMoonApartementManagementConsole.Repositories;

namespace BlueMoonApartementManagementConsole.Services;

/// <summary>Một giao dịch ngân hàng báo về, đã đọc từ payload của nguồn (ngân hàng demo, sau này webhook SePay).</summary>
public sealed record BankTransactionInput(
    string ExternalId,
    string Gateway,
    string AccountNumber,
    DateTimeOffset TransactionDate,
    string Content,
    string TransferType,
    decimal Amount,
    string? ReferenceCode,
    string RawPayload);

public sealed record BankReceiveResult(BankReceiveOutcome Outcome, string? Reason, string? ReceiptNumber);

public interface IBankTransactionService
{
    /// <summary>Nhận một giao dịch: lưu lại, rồi khớp tự động hoặc đưa vào hàng đợi đối soát. Gửi trùng thì bỏ qua.</summary>
    Task<BankReceiveResult> ReceiveAsync(BankTransactionInput input, CancellationToken ct = default);

    /// <summary>
    /// Thông tin chuyển khoản điền sẵn cho trang ngân hàng demo; null nếu mã không tồn tại hoặc thuộc hộ khác
    /// (chỉ cư dân của hộ tạo mã mới giả lập chuyển khoản được).
    /// </summary>
    Task<DemoBankIntentResponse?> GetDemoIntentAsync(int userId, string reference, CancellationToken ct = default);

    /// <summary>Ngân hàng demo giả lập một lần chuyển khoản theo mã thanh toán của hộ mình rồi gọi <see cref="ReceiveAsync"/>.</summary>
    Task<FeeItemOperationResult<DemoTransferResponse>> DemoTransferAsync(
        int userId, string reference, DemoTransferKind kind, CancellationToken ct = default);
}

/// <summary>
/// Nhận giao dịch ngân hàng và khớp với mã thanh toán (PBI-020, AC-021, AC-022):
///   1. Lưu giao dịch trước khi xử lý (giữ payload gốc). Mã giao dịch ngân hàng đã có thì là gửi trùng: bỏ qua, không ghi gì thêm.
///   2. Tìm mã "BM..." trong nội dung, đọc số còn thiếu của hộ trong kỳ, rồi để TransactionMatcher quyết định.
///   3. Khớp: ghi lần nộp chuyển khoản (không cần ảnh minh chứng, giao dịch ngân hàng là căn cứ), đánh dấu giao dịch
///      "Đã khớp" và mã "Đã thanh toán" trong một transaction, rồi ghi nhật ký.
///      Không khớp: giữ giao dịch ở "Chưa khớp" kèm lý do, Kế toán xử lý ở trang Đối soát.
/// Ngân hàng demo chỉ tạo giao dịch rồi gọi đúng hàm này, như webhook ngân hàng thật sẽ làm.
/// </summary>
public sealed class BankTransactionService(
    IOnlinePaymentRepository repo,
    IPaymentRepository payments,
    IAuditService audit,
    TimeProvider clock) : IBankTransactionService
{
    /// <summary>Tên người thực hiện trong nhật ký khi hệ thống tự khớp (không có tài khoản nào bấm).</summary>
    public const string SystemActor = "he-thong";

    public async Task<BankReceiveResult> ReceiveAsync(BankTransactionInput input, CancellationToken ct = default)
    {
        var now = clock.GetUtcNow();
        var transaction = new BankTransactionEntity
        {
            ExternalId = input.ExternalId,
            Gateway = input.Gateway,
            AccountNumber = input.AccountNumber,
            // Cột timestamptz chỉ nhận offset 0 (Npgsql)
            TransactionDate = input.TransactionDate.ToUniversalTime(),
            Content = input.Content,
            TransferType = input.TransferType,
            Amount = input.Amount,
            ReferenceCode = input.ReferenceCode,
            RawPayload = input.RawPayload,
            Status = BankTransactionStatus.ChuaKhop,
            ReceivedAt = now
        };
        if (!await repo.AddTransactionAsync(transaction, ct))
            return new(BankReceiveOutcome.Trung, null, null);

        await repo.ExpireOverdueAsync(now, ct);
        var references = PaymentReference.FindIn(input.Content);
        var intent = references.Count == 0 ? null : await repo.FindIntentAsync(references, ct);

        HouseholdDueRow? due = null;
        decimal remaining = 0;
        if (intent is not null)
        {
            due = (await payments.GetDuesAsync(intent.BillingPeriodId, intent.HouseholdId, ct)).SingleOrDefault();
            var paid = (await payments.GetPaidAsync(intent.BillingPeriodId, intent.HouseholdId, ct)).SingleOrDefault()?.AmountPaid ?? 0;
            remaining = (due?.AmountDue ?? 0) - paid;
        }

        var decision = TransactionMatcher.Decide(
            intent is null ? null : new IntentSnapshot(intent.Status, intent.Amount, intent.ExpiresAt),
            input.TransferType, input.Amount, remaining, now);
        if (!decision.IsMatch)
            return await QueueAsync(transaction.Id, intent?.Id, decision.Reason!, ct);

        var payment = new PaymentEntity
        {
            BillingPeriodId = intent!.BillingPeriodId,
            HouseholdId = intent.HouseholdId,
            Amount = input.Amount,
            PaidAt = transaction.TransactionDate,
            Method = PaymentMethod.ChuyenKhoan,
            Reference = intent.Reference,
            Note = $"Tự động khớp giao dịch {input.Gateway} #{transaction.Id}",
            // Lần nộp do cư dân tự chuyển khoản theo mã của mình; giao dịch ngân hàng là căn cứ, không cần ảnh minh chứng (G5)
            RecordedById = intent.CreatedById,
            RecordedAt = now
        };
        var saved = await repo.SaveMatchAsync(transaction.Id, intent.Id, requirePendingIntent: true, payment,
            due!.AmountDue, reviewerId: null, reviewNote: null, now, ct);
        if (saved != MatchSaveResult.Saved)
            return await QueueAsync(transaction.Id, intent.Id,
                "Không ghi tự động được vì dữ liệu của hộ vừa thay đổi; Kế toán kiểm tra lại.", ct);

        var period = intent.BillingPeriod;
        var receipt = PaymentService.ReceiptNumber(payment.Id);
        await audit.LogAsync(AuditAction.AutoMatchBankTransfer, SystemActor, null, transaction.Id.ToString(),
            $"Giao dịch {input.Gateway} #{transaction.Id} khớp mã {intent.Reference}: hộ {due.HouseholdNumber}, " +
            $"{BillingPeriodLabels.Phrase(period.Kind, period.Year, period.Month)}, {PaymentService.Money(input.Amount)} đ, biên nhận {receipt}",
            ct);
        return new(BankReceiveOutcome.DaKhop, null, receipt);
    }

    public async Task<DemoBankIntentResponse?> GetDemoIntentAsync(int userId, string reference, CancellationToken ct = default)
    {
        var intent = await FindDemoIntentAsync(userId, reference, ct);
        return intent is null
            ? null
            : new DemoBankIntentResponse(intent.Reference, intent.Amount, intent.TransferContent,
                DemoBank.BankName, DemoBank.AccountNumber, DemoBank.AccountName, intent.Status, intent.ExpiresAt);
    }

    public async Task<FeeItemOperationResult<DemoTransferResponse>> DemoTransferAsync(
        int userId, string reference, DemoTransferKind kind, CancellationToken ct = default)
    {
        var intent = await FindDemoIntentAsync(userId, reference, ct);
        if (intent is null)
            return new(FeeItemStatus.NotFound, Message: "Không tìm thấy mã thanh toán.");

        var prefix = DemoBank.ExternalIdPrefix(intent.Id);
        BankTransactionInput input;
        if (kind == DemoTransferKind.GuiTrung)
        {
            // Ngân hàng gửi lại đúng giao dịch cũ (cùng mã giao dịch ngân hàng, cùng payload)
            var last = await repo.GetLastTransactionAsync(prefix, ct);
            if (last is null)
                return new(FeeItemStatus.Invalid, Message: "Chưa có giao dịch nào của mã này để gửi lại.");
            input = new(last.ExternalId, last.Gateway, last.AccountNumber, last.TransactionDate, last.Content,
                last.TransferType, last.Amount, last.ReferenceCode, last.RawPayload);
        }
        else
        {
            if (await repo.CountTransactionsAsync(prefix, ct) >= DemoBank.MaxTransfersPerIntent)
                return new(FeeItemStatus.Invalid, Message:
                    $"Mã này đã có {DemoBank.MaxTransfersPerIntent} giao dịch demo. Hãy tạo mã thanh toán mới.");
            input = NewDemoTransfer(intent, kind, prefix);
        }

        var result = await ReceiveAsync(input, ct);
        var amount = PaymentService.Money(input.Amount);
        var message = result.Outcome switch
        {
            BankReceiveOutcome.DaKhop =>
                $"Ngân hàng demo đã chuyển {amount} đ. Hệ thống khớp mã {intent.Reference} và ghi nhận lần nộp {result.ReceiptNumber}.",
            BankReceiveOutcome.Trung =>
                $"Ngân hàng gửi lại giao dịch {input.ExternalId}. Hệ thống nhận ra giao dịch trùng nên bỏ qua, không ghi thêm lần nộp.",
            _ =>
                $"Ngân hàng demo đã chuyển {amount} đ nhưng hệ thống không tự ghi: {result.Reason} " +
                "Giao dịch nằm trong hàng đợi đối soát của Kế toán."
        };
        return new(FeeItemStatus.Success,
            new DemoTransferResponse(result.Outcome, message, input.Amount, input.Content, result.ReceiptNumber));
    }

    private BankTransactionInput NewDemoTransfer(PaymentIntentEntity intent, DemoTransferKind kind, string prefix)
    {
        var now = clock.GetUtcNow();
        var amount = kind switch
        {
            DemoTransferKind.Thieu => Math.Max(1, decimal.Floor(intent.Amount / 2)),
            DemoTransferKind.Thua => intent.Amount + 10_000m,
            _ => intent.Amount
        };
        var content = kind == DemoTransferKind.SaiNoiDung ? "Chuyen tien phi chung cu" : intent.TransferContent;
        var externalId = prefix + Guid.NewGuid().ToString("N")[..12];
        var referenceCode = "FT" + now.ToString("yyMMddHHmmssfff", System.Globalization.CultureInfo.InvariantCulture);

        // Payload theo dạng webhook SePay để sau này thay nguồn không phải đổi bộ khớp
        var payload = JsonSerializer.Serialize(new
        {
            id = externalId,
            gateway = DemoBank.Gateway,
            transactionDate = now.ToString("yyyy-MM-dd HH:mm:ss", System.Globalization.CultureInfo.InvariantCulture),
            accountNumber = DemoBank.AccountNumber,
            content,
            transferType = "in",
            transferAmount = amount,
            referenceCode
        });
        return new(externalId, DemoBank.Gateway, DemoBank.AccountNumber, now, content, "in", amount, referenceCode, payload);
    }

    // Mã của hộ khác trả như không tồn tại, để không dò hay giả lập thanh toán thay hộ khác được
    private async Task<PaymentIntentEntity?> FindDemoIntentAsync(int userId, string reference, CancellationToken ct)
    {
        var normalized = reference.Trim().ToUpperInvariant();
        if (!PaymentReference.IsWellFormed(normalized))
            return null;

        var householdId = await repo.GetHouseholdIdOfUserAsync(userId, ct);
        if (householdId is null)
            return null;

        await repo.ExpireOverdueAsync(clock.GetUtcNow(), ct);
        var intent = await repo.FindIntentAsync([normalized], ct);
        return intent?.HouseholdId == householdId ? intent : null;
    }

    private async Task<BankReceiveResult> QueueAsync(int transactionId, int? intentId, string reason, CancellationToken ct)
    {
        // Đọc lại: bước ghi khớp (nếu đã chạy) bỏ theo dõi mọi entity
        var transaction = (await repo.GetTransactionAsync(transactionId, ct))!;
        transaction.IntentId = intentId;
        transaction.MatchNote = reason;
        await repo.SaveChangesAsync(ct);
        return new(BankReceiveOutcome.ChoDoiSoat, reason, null);
    }
}

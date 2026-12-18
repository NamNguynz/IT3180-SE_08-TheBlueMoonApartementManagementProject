using System.Data;
using BlueMoonApartementManagementConsole.Data;
using BlueMoonApartementManagementConsole.Models.Entities;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace BlueMoonApartementManagementConsole.Repositories;

public enum IntentSaveResult { Saved, ReferenceTaken, PendingExists }

public enum MatchSaveResult { Saved, AlreadyHandled, IntentChanged, ExceedsDue, Conflict }

/// <summary>Mã thanh toán QR và giao dịch ngân hàng (PBI-020). Số phải thu/đã nộp đọc qua IPaymentRepository.</summary>
public interface IOnlinePaymentRepository
{
    Task<int?> GetHouseholdIdOfUserAsync(int userId, CancellationToken ct = default);

    /// <summary>Chuyển các mã đang chờ đã quá hạn sang "Hết hạn" (cập nhật thẳng trong DB).</summary>
    Task ExpireOverdueAsync(DateTimeOffset now, CancellationToken ct = default);

    /// <summary>Hủy mã đang chờ cùng hộ, cùng kỳ (nếu có) rồi thêm mã mới, trong một transaction.</summary>
    Task<IntentSaveResult> AddIntentReplacingPendingAsync(PaymentIntentEntity intent, CancellationToken ct = default);

    Task<PaymentIntentEntity?> GetIntentAsync(int intentId, CancellationToken ct = default);
    Task<PaymentIntentEntity?> FindIntentAsync(IReadOnlyCollection<string> references, CancellationToken ct = default);
    Task<List<PaymentIntentEntity>> GetPendingIntentsAsync(int householdId, CancellationToken ct = default);
    Task<List<PaymentIntentEntity>> GetRecentIntentsAsync(int take, CancellationToken ct = default);

    /// <summary>Lý do chưa khớp của giao dịch mới nhất còn trong hàng đợi gắn với mã này.</summary>
    Task<string?> GetLatestUnmatchedNoteAsync(int intentId, CancellationToken ct = default);

    /// <summary>Lưu giao dịch ngân hàng; false nếu mã giao dịch ngân hàng (ExternalId) đã có, tức ngân hàng gửi trùng.</summary>
    Task<bool> AddTransactionAsync(BankTransactionEntity transaction, CancellationToken ct = default);

    Task<int> CountTransactionsAsync(string externalIdPrefix, CancellationToken ct = default);
    Task<BankTransactionEntity?> GetLastTransactionAsync(string externalIdPrefix, CancellationToken ct = default);

    /// <summary>Giao dịch kèm mã thanh toán, lần nộp và người xử lý; được theo dõi để cập nhật.</summary>
    Task<BankTransactionEntity?> GetTransactionAsync(int transactionId, CancellationToken ct = default);

    Task<List<BankTransactionEntity>> GetTransactionsAsync(BankTransactionStatus? status, int take, CancellationToken ct = default);

    /// <summary>
    /// Ghi lần nộp từ một giao dịch và đánh dấu giao dịch "Đã khớp" (và mã thanh toán "Đã thanh toán" nếu có),
    /// tất cả trong một transaction Serializable: đọc lại trạng thái giao dịch, mã và tổng đã nộp ngay trước khi ghi.
    /// </summary>
    Task<MatchSaveResult> SaveMatchAsync(
        int transactionId, int? intentId, bool requirePendingIntent, PaymentEntity payment, decimal amountDue,
        int? reviewerId, string? reviewNote, DateTimeOffset now, CancellationToken ct = default);

    Task SaveChangesAsync(CancellationToken ct = default);
}

public sealed class OnlinePaymentRepository(AppDbContext db) : IOnlinePaymentRepository
{
    public Task<int?> GetHouseholdIdOfUserAsync(int userId, CancellationToken ct = default) =>
        db.Residents.Where(r => r.UserId == userId).Select(r => (int?)r.HouseholdId).FirstOrDefaultAsync(ct);

    public Task ExpireOverdueAsync(DateTimeOffset now, CancellationToken ct = default) =>
        db.PaymentIntents
            .Where(i => i.Status == PaymentIntentStatus.ChoThanhToan && i.ExpiresAt <= now)
            .ExecuteUpdateAsync(s => s.SetProperty(i => i.Status, PaymentIntentStatus.HetHan), ct);

    public async Task<IntentSaveResult> AddIntentReplacingPendingAsync(PaymentIntentEntity intent, CancellationToken ct = default)
    {
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        await db.PaymentIntents
            .Where(i => i.HouseholdId == intent.HouseholdId && i.BillingPeriodId == intent.BillingPeriodId
                        && i.Status == PaymentIntentStatus.ChoThanhToan)
            .ExecuteUpdateAsync(s => s.SetProperty(i => i.Status, PaymentIntentStatus.Huy), ct);

        db.PaymentIntents.Add(intent);
        try
        {
            await db.SaveChangesAsync(ct);
            await transaction.CommitAsync(ct);
            return IntentSaveResult.Saved;
        }
        catch (DbUpdateException exception) when (UniqueViolation(exception) is { } constraint)
        {
            // Bỏ theo dõi để lần lưu sau không chèn lại; transaction chưa commit nên việc hủy mã cũ cũng bị hoàn tác
            db.Entry(intent).State = EntityState.Detached;
            return constraint == "ux_payment_intents_one_pending"
                ? IntentSaveResult.PendingExists
                : IntentSaveResult.ReferenceTaken;
        }
    }

    public Task<PaymentIntentEntity?> GetIntentAsync(int intentId, CancellationToken ct = default) =>
        IntentsWithDetails().FirstOrDefaultAsync(i => i.Id == intentId, ct);

    public Task<PaymentIntentEntity?> FindIntentAsync(IReadOnlyCollection<string> references, CancellationToken ct = default) =>
        IntentsWithDetails()
            .Where(i => references.Contains(i.Reference))
            .OrderByDescending(i => i.Id)
            .FirstOrDefaultAsync(ct);

    public Task<List<PaymentIntentEntity>> GetPendingIntentsAsync(int householdId, CancellationToken ct = default) =>
        IntentsWithDetails()
            .Where(i => i.HouseholdId == householdId && i.Status == PaymentIntentStatus.ChoThanhToan)
            .OrderBy(i => i.Id)
            .ToListAsync(ct);

    public Task<List<PaymentIntentEntity>> GetRecentIntentsAsync(int take, CancellationToken ct = default) =>
        IntentsWithDetails()
            .OrderByDescending(i => i.CreatedAt)
            .ThenByDescending(i => i.Id)
            .Take(take)
            .ToListAsync(ct);

    public Task<string?> GetLatestUnmatchedNoteAsync(int intentId, CancellationToken ct = default) =>
        db.BankTransactions.AsNoTracking()
            .Where(b => b.IntentId == intentId && b.Status == BankTransactionStatus.ChuaKhop)
            .OrderByDescending(b => b.Id)
            .Select(b => b.MatchNote)
            .FirstOrDefaultAsync(ct);

    public async Task<bool> AddTransactionAsync(BankTransactionEntity transaction, CancellationToken ct = default)
    {
        db.BankTransactions.Add(transaction);
        try
        {
            await db.SaveChangesAsync(ct);
            return true;
        }
        catch (DbUpdateException exception) when (UniqueViolation(exception) is not null)
        {
            db.Entry(transaction).State = EntityState.Detached;
            return false;
        }
    }

    public Task<int> CountTransactionsAsync(string externalIdPrefix, CancellationToken ct = default) =>
        db.BankTransactions.CountAsync(b => b.ExternalId.StartsWith(externalIdPrefix), ct);

    public Task<BankTransactionEntity?> GetLastTransactionAsync(string externalIdPrefix, CancellationToken ct = default) =>
        db.BankTransactions.AsNoTracking()
            .Where(b => b.ExternalId.StartsWith(externalIdPrefix))
            .OrderByDescending(b => b.Id)
            .FirstOrDefaultAsync(ct);

    public Task<BankTransactionEntity?> GetTransactionAsync(int transactionId, CancellationToken ct = default) =>
        TransactionsWithDetails().FirstOrDefaultAsync(b => b.Id == transactionId, ct);

    public Task<List<BankTransactionEntity>> GetTransactionsAsync(
        BankTransactionStatus? status, int take, CancellationToken ct = default) =>
        TransactionsWithDetails()
            .AsNoTracking()
            .Where(b => status == null || b.Status == status)
            .OrderByDescending(b => b.ReceivedAt)
            .ThenByDescending(b => b.Id)
            .Take(take)
            .ToListAsync(ct);

    public async Task<MatchSaveResult> SaveMatchAsync(
        int transactionId, int? intentId, bool requirePendingIntent, PaymentEntity payment, decimal amountDue,
        int? reviewerId, string? reviewNote, DateTimeOffset now, CancellationToken ct = default)
    {
        // Bỏ các entity đã đọc trước đó: nếu còn theo dõi, EF trả lại bản cũ trong bộ nhớ thay vì trạng thái mới nhất trong DB,
        // và hai Kế toán khớp cùng một giao dịch có thể cùng thấy "Chưa khớp". Người gọi phải đọc lại sau khi gọi hàm này.
        db.ChangeTracker.Clear();

        await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct);
        try
        {
            var bank = await db.BankTransactions.FirstOrDefaultAsync(b => b.Id == transactionId, ct);
            if (bank is null || bank.Status != BankTransactionStatus.ChuaKhop)
                return MatchSaveResult.AlreadyHandled;

            PaymentIntentEntity? intent = null;
            if (intentId is not null)
            {
                intent = await db.PaymentIntents.FirstAsync(i => i.Id == intentId, ct);
                var closable = intent.Status == PaymentIntentStatus.ChoThanhToan
                               || (!requirePendingIntent && intent.Status == PaymentIntentStatus.HetHan);
                if (!closable)
                {
                    if (requirePendingIntent)
                        return MatchSaveResult.IntentChanged;
                    intent = null; // khớp tay: mã đã dùng hoặc đã hủy thì giữ nguyên, chỉ ghi lần nộp
                }
            }

            var paid = await db.Payments
                .Where(p => p.BillingPeriodId == payment.BillingPeriodId && p.HouseholdId == payment.HouseholdId)
                .SumAsync(p => (decimal?)p.Amount, ct) ?? 0;
            if (paid + payment.Amount > amountDue)
                return MatchSaveResult.ExceedsDue;

            db.Payments.Add(payment);
            await db.SaveChangesAsync(ct);

            bank.Status = BankTransactionStatus.DaKhop;
            bank.PaymentId = payment.Id;
            if (intentId is not null)
                bank.IntentId = intentId;
            bank.ReviewedById = reviewerId;
            bank.ReviewNote = reviewNote;
            bank.ReviewedAt = reviewerId is null ? null : now;
            if (intent is not null)
            {
                intent.Status = PaymentIntentStatus.DaThanhToan;
                intent.PaymentId = payment.Id;
            }
            await db.SaveChangesAsync(ct);
            await transaction.CommitAsync(ct);
            return MatchSaveResult.Saved;
        }
        catch (Exception exception) when (IsSerializationFailure(exception))
        {
            // Bỏ mọi thay đổi đang theo dõi để lần lưu sau (ví dụ ghi nhật ký) không chèn lại lần nộp bị hủy
            db.ChangeTracker.Clear();
            return MatchSaveResult.Conflict;
        }
    }

    public Task SaveChangesAsync(CancellationToken ct = default) => db.SaveChangesAsync(ct);

    private IQueryable<PaymentIntentEntity> IntentsWithDetails() =>
        db.PaymentIntents.AsNoTracking()
            .Include(i => i.BillingPeriod)
            .Include(i => i.Household).ThenInclude(h => h.Apartment)
            .Include(i => i.CreatedBy);

    private IQueryable<BankTransactionEntity> TransactionsWithDetails() =>
        db.BankTransactions
            .Include(b => b.Intent).ThenInclude(i => i!.Household).ThenInclude(h => h.Apartment)
            .Include(b => b.Intent).ThenInclude(i => i!.BillingPeriod)
            .Include(b => b.Payment).ThenInclude(p => p!.Household).ThenInclude(h => h.Apartment)
            .Include(b => b.Payment).ThenInclude(p => p!.BillingPeriod)
            .Include(b => b.ReviewedBy);

    private static string? UniqueViolation(Exception exception)
    {
        for (Exception? current = exception; current is not null; current = current.InnerException)
        {
            if (current is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation } postgres)
                return postgres.ConstraintName ?? string.Empty;
        }
        return null;
    }

    private static bool IsSerializationFailure(Exception exception)
    {
        for (Exception? current = exception; current is not null; current = current.InnerException)
        {
            if (current is PostgresException { SqlState: PostgresErrorCodes.SerializationFailure })
                return true;
        }
        return false;
    }
}

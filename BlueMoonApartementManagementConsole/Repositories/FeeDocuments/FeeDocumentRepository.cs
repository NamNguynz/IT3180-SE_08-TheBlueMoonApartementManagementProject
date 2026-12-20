using BlueMoonApartementManagementConsole.Data;
using BlueMoonApartementManagementConsole.Models.Entities;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace BlueMoonApartementManagementConsole.Repositories;

/// <summary>Nhân khẩu gắn với tài khoản cư dân: hộ và tình trạng cư trú (để áp quy tắc người đã chuyển đi).</summary>
public sealed record ResidentOfUser(int ResidentId, int HouseholdId, ResidenceStatus ResidenceStatus);

/// <summary>Một kỳ thu có khoản phải thu của hộ, kèm ngày tính phí.</summary>
public sealed record HouseholdPeriodRow(int BillingPeriodId, DateOnly ChargeDate);

/// <summary>Giấy báo phí và biên nhận (PBI-021): đọc số liệu kỳ thu, ghi lại giấy báo đã gửi lên cổng cư dân.</summary>
public interface IFeeDocumentRepository
{
    Task<BillingPeriodEntity?> GetPeriodAsync(int periodId, CancellationToken ct = default);

    /// <summary>Các dòng phải thu (số tiền &gt; 0) của kỳ, của một hộ hoặc mọi hộ, kèm khoản thu, hộ, căn hộ, tòa.</summary>
    Task<List<ReceivableEntity>> GetReceivablesAsync(int periodId, int? householdId, CancellationToken ct = default);

    /// <summary>Các lần nộp của kỳ, của một hộ hoặc mọi hộ, kèm hộ, căn hộ, người ghi nhận.</summary>
    Task<List<PaymentEntity>> GetPaymentsAsync(int periodId, int? householdId, CancellationToken ct = default);

    Task<PaymentEntity?> GetPaymentAsync(int paymentId, CancellationToken ct = default);

    /// <summary>Hộ đã được gửi giấy báo của kỳ → lúc gửi.</summary>
    Task<Dictionary<int, DateTimeOffset>> GetSentNoticesAsync(int periodId, CancellationToken ct = default);

    /// <summary>
    /// Thêm các thông báo và giấy báo đã gửi trong một transaction. Trả false (không lưu gì) nếu một hộ trong số đó
    /// vừa được người khác gửi giấy báo cùng kỳ (index unique kỳ + hộ).
    /// </summary>
    Task<bool> AddNoticesAsync(IReadOnlyList<FeeNoticeEntity> notices, CancellationToken ct = default);

    Task<ResidentOfUser?> GetResidentOfUserAsync(int userId, CancellationToken ct = default);

    /// <summary>Ngày chuyển đi (biến động "Chuyển đi" gần nhất) của nhân khẩu; null nếu không có.</summary>
    Task<DateOnly?> GetMoveOutDateAsync(int residentId, CancellationToken ct = default);

    Task<List<HouseholdPeriodRow>> GetHouseholdPeriodsAsync(int householdId, CancellationToken ct = default);

    Task<List<PaymentEntity>> GetHouseholdPaymentsAsync(int householdId, CancellationToken ct = default);
}

public sealed class FeeDocumentRepository(AppDbContext db) : IFeeDocumentRepository
{
    public Task<BillingPeriodEntity?> GetPeriodAsync(int periodId, CancellationToken ct = default) =>
        db.BillingPeriods.AsNoTracking().FirstOrDefaultAsync(p => p.Id == periodId, ct);

    public Task<List<ReceivableEntity>> GetReceivablesAsync(int periodId, int? householdId, CancellationToken ct = default) =>
        db.Receivables.AsNoTracking()
            .Include(r => r.BillingPeriodItem).ThenInclude(i => i.FeeItem)
            .Include(r => r.Household).ThenInclude(h => h.Apartment).ThenInclude(a => a.Building)
            .Where(r => r.BillingPeriodItem.BillingPeriodId == periodId && (householdId == null || r.HouseholdId == householdId))
            // Giống bảng kê ở trang Ghi nhận thanh toán: dòng 0 đ không phải thu
            .Where(r => r.Amount > 0)
            .ToListAsync(ct);

    public Task<List<PaymentEntity>> GetPaymentsAsync(int periodId, int? householdId, CancellationToken ct = default) =>
        PaymentsWithDetails()
            .Where(p => p.BillingPeriodId == periodId && (householdId == null || p.HouseholdId == householdId))
            .OrderBy(p => p.Id)
            .ToListAsync(ct);

    public Task<PaymentEntity?> GetPaymentAsync(int paymentId, CancellationToken ct = default) =>
        PaymentsWithDetails().FirstOrDefaultAsync(p => p.Id == paymentId, ct);

    public Task<Dictionary<int, DateTimeOffset>> GetSentNoticesAsync(int periodId, CancellationToken ct = default) =>
        db.FeeNotices.AsNoTracking()
            .Where(n => n.BillingPeriodId == periodId)
            .ToDictionaryAsync(n => n.HouseholdId, n => n.SentAt, ct);

    public async Task<bool> AddNoticesAsync(IReadOnlyList<FeeNoticeEntity> notices, CancellationToken ct = default)
    {
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        db.FeeNotices.AddRange(notices);
        try
        {
            await db.SaveChangesAsync(ct);
            await transaction.CommitAsync(ct);
            return true;
        }
        catch (DbUpdateException exception) when (IsUniqueViolation(exception))
        {
            // Transaction chưa commit nên các thông báo vừa thêm cũng bị hoàn tác; bỏ theo dõi để không chèn lại
            foreach (var notice in notices)
            {
                db.Entry(notice.Notification).State = EntityState.Detached;
                db.Entry(notice).State = EntityState.Detached;
            }
            return false;
        }
    }

    public Task<ResidentOfUser?> GetResidentOfUserAsync(int userId, CancellationToken ct = default) =>
        db.Residents.AsNoTracking()
            .Where(r => r.UserId == userId)
            .Select(r => new ResidentOfUser(r.Id, r.HouseholdId, r.ResidenceStatus))
            .FirstOrDefaultAsync(ct);

    public Task<DateOnly?> GetMoveOutDateAsync(int residentId, CancellationToken ct = default) =>
        db.ResidentChanges.AsNoTracking()
            .Where(c => c.ResidentId == residentId && c.Type == ResidentChangeType.ChuyenDi)
            .OrderByDescending(c => c.FromDate)
            .Select(c => (DateOnly?)c.FromDate)
            .FirstOrDefaultAsync(ct);

    public Task<List<HouseholdPeriodRow>> GetHouseholdPeriodsAsync(int householdId, CancellationToken ct = default) =>
        db.Receivables.AsNoTracking()
            .Where(r => r.HouseholdId == householdId && r.Amount > 0)
            .Select(r => new { r.BillingPeriodItem.BillingPeriodId, r.BillingPeriodItem.BillingPeriod.ChargeDate })
            .Distinct()
            .Select(p => new HouseholdPeriodRow(p.BillingPeriodId, p.ChargeDate))
            .ToListAsync(ct);

    public Task<List<PaymentEntity>> GetHouseholdPaymentsAsync(int householdId, CancellationToken ct = default) =>
        db.Payments.AsNoTracking()
            .Where(p => p.HouseholdId == householdId)
            .OrderByDescending(p => p.Id)
            .ToListAsync(ct);

    private IQueryable<PaymentEntity> PaymentsWithDetails() =>
        db.Payments.AsNoTracking()
            .Include(p => p.BillingPeriod)
            .Include(p => p.Household).ThenInclude(h => h.Apartment).ThenInclude(a => a.Building)
            .Include(p => p.RecordedBy);

    private static bool IsUniqueViolation(Exception exception)
    {
        for (Exception? current = exception; current is not null; current = current.InnerException)
        {
            if (current is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation })
                return true;
        }
        return false;
    }
}

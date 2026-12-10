using BlueMoonApartementManagementConsole.Data;
using BlueMoonApartementManagementConsole.Models.Entities;
using Microsoft.EntityFrameworkCore;

namespace BlueMoonApartementManagementConsole.Repositories;

public interface IDebtRepository
{
    Task<bool> PeriodExistsAsync(int periodId, CancellationToken ct = default);

    /// <summary>Số phải thu theo (kỳ, hộ); periodId null thì lấy mọi kỳ.</summary>
    Task<List<DebtDueRow>> GetDuesAsync(int? periodId, CancellationToken ct = default);

    Task<List<DebtPaidRow>> GetPaidAsync(int? periodId, CancellationToken ct = default);
    Task<List<ReminderSummaryRow>> GetReminderSummariesAsync(int? periodId, CancellationToken ct = default);

    /// <summary>Các lần nhắc một hộ trong một kỳ, mới nhất trước, kèm người nhắc.</summary>
    Task<List<DebtReminderEntity>> GetRemindersAsync(int periodId, int householdId, CancellationToken ct = default);

    Task AddRemindersAsync(IEnumerable<DebtReminderEntity> reminders, CancellationToken ct = default);
    Task SaveChangesAsync(CancellationToken ct = default);
}

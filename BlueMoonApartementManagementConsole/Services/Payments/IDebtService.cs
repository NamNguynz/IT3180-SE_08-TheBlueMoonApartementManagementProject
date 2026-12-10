using BlueMoonApartementManagementConsole.Models;
using BlueMoonApartementManagementConsole.Models.DTOs;
using BlueMoonApartementManagementConsole.Models.Entities;
using BlueMoonApartementManagementConsole.Repositories;

namespace BlueMoonApartementManagementConsole.Services;

public interface IDebtService
{
    /// <summary>Danh sách công nợ; periodId khác null thì chỉ một kỳ (null nếu kỳ không tồn tại).</summary>
    Task<DebtListResponse?> GetDebtsAsync(int? periodId, CancellationToken ct = default);

    Task<IReadOnlyList<ReminderResponse>> GetRemindersAsync(int periodId, int householdId, CancellationToken ct = default);

    Task<FeeItemOperationResult<IReadOnlyList<ReminderResponse>>> RecordRemindersAsync(
        int actorId, string actorName, RecordRemindersRequest request, CancellationToken ct = default);
}

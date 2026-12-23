using BlueMoonApartementManagementConsole.Models.DTOs;

namespace BlueMoonApartementManagementConsole.Services;

/// <summary>Quỹ bảo trì riêng: số liệu thu/chi theo quỹ, phiếu chi và xuất Excel.</summary>
public interface IMaintenanceService
{
    Task<MaintenanceOverviewResponse> GetOverviewAsync(CancellationToken ct = default);
    Task<IReadOnlyList<MaintenanceExpenseResponse>> GetExpensesAsync(CancellationToken ct = default);
    Task<ProfileOperationResult<MaintenanceExpenseResponse>> AddExpenseAsync(
        int actorId, string actorName, MaintenanceExpenseSaveRequest request, PaymentProofUpload? proof,
        CancellationToken ct = default);
    Task<(Stream Stream, string ContentType)?> GetProofAsync(int expenseId, CancellationToken ct = default);
    Task<byte[]> ExportExcelAsync(CancellationToken ct = default);
}

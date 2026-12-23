using BlueMoonApartementManagementConsole.Data;
using BlueMoonApartementManagementConsole.Models.Entities;
using Microsoft.EntityFrameworkCore;

namespace BlueMoonApartementManagementConsole.Repositories;

/// <summary>Một dòng phải thu của khoản bảo trì, kèm quỹ (tòa) để tổng hợp.</summary>
public sealed record MaintenanceReceivableRow(
    int FeeItemId, int? BuildingId, int BillingPeriodId, int HouseholdId, decimal Amount);

/// <summary>Số tiền của một hộ trong một kỳ (phải thu hoặc đã nộp).</summary>
public sealed record PeriodHouseholdAmountRow(int BillingPeriodId, int HouseholdId, decimal Amount);

/// <summary>Truy vấn quỹ bảo trì: phải thu bảo trì, thanh toán theo hộ/kỳ và phiếu chi.</summary>
public interface IMaintenanceRepository
{
    Task<List<MaintenanceReceivableRow>> GetMaintenanceReceivablesAsync(CancellationToken ct = default);
    Task<List<PeriodHouseholdAmountRow>> GetDueByHouseholdAsync(CancellationToken ct = default);
    Task<List<PeriodHouseholdAmountRow>> GetPaidByHouseholdAsync(CancellationToken ct = default);
    Task<List<MaintenanceExpenseEntity>> GetExpensesAsync(CancellationToken ct = default);
    Task<MaintenanceExpenseEntity?> GetExpenseAsync(int id, CancellationToken ct = default);
    Task AddExpenseAsync(MaintenanceExpenseEntity expense, CancellationToken ct = default);
    Task SaveChangesAsync(CancellationToken ct = default);
}

public sealed class MaintenanceRepository(AppDbContext db) : IMaintenanceRepository
{
    public Task<List<MaintenanceReceivableRow>> GetMaintenanceReceivablesAsync(CancellationToken ct = default) =>
        db.Receivables.AsNoTracking()
            .Where(r => r.BillingPeriodItem.FeeItem.FeeType == FeeType.BaoTriRieng)
            .Select(r => new MaintenanceReceivableRow(
                r.BillingPeriodItem.FeeItemId,
                r.BillingPeriodItem.FeeItem.BuildingId,
                r.BillingPeriodItem.BillingPeriodId,
                r.HouseholdId,
                r.Amount))
            .ToListAsync(ct);

    public Task<List<PeriodHouseholdAmountRow>> GetDueByHouseholdAsync(CancellationToken ct = default) =>
        db.Receivables.AsNoTracking()
            .GroupBy(r => new { r.BillingPeriodItem.BillingPeriodId, r.HouseholdId })
            .Select(g => new PeriodHouseholdAmountRow(
                g.Key.BillingPeriodId, g.Key.HouseholdId, g.Sum(x => x.Amount)))
            .ToListAsync(ct);

    public Task<List<PeriodHouseholdAmountRow>> GetPaidByHouseholdAsync(CancellationToken ct = default) =>
        db.Payments.AsNoTracking()
            .GroupBy(p => new { p.BillingPeriodId, p.HouseholdId })
            .Select(g => new PeriodHouseholdAmountRow(
                g.Key.BillingPeriodId, g.Key.HouseholdId, g.Sum(x => x.Amount)))
            .ToListAsync(ct);

    public Task<List<MaintenanceExpenseEntity>> GetExpensesAsync(CancellationToken ct = default) =>
        db.MaintenanceExpenses.AsNoTracking()
            .Include(e => e.Building)
            .Include(e => e.RecordedBy)
            .OrderByDescending(e => e.SpentAt)
            .ThenByDescending(e => e.Id)
            .ToListAsync(ct);

    public Task<MaintenanceExpenseEntity?> GetExpenseAsync(int id, CancellationToken ct = default) =>
        db.MaintenanceExpenses.AsNoTracking()
            .Include(e => e.Building)
            .FirstOrDefaultAsync(e => e.Id == id, ct);

    public async Task AddExpenseAsync(MaintenanceExpenseEntity expense, CancellationToken ct = default) =>
        await db.MaintenanceExpenses.AddAsync(expense, ct);

    public Task SaveChangesAsync(CancellationToken ct = default) => db.SaveChangesAsync(ct);
}

using BlueMoonApartementManagementConsole.Infrastructure.FileStorage;
using BlueMoonApartementManagementConsole.Models.DTOs;
using BlueMoonApartementManagementConsole.Models.Entities;
using BlueMoonApartementManagementConsole.Repositories;
using ClosedXML.Excel;

namespace BlueMoonApartementManagementConsole.Services;

public sealed class MaintenanceService(
    IMaintenanceRepository repo,
    IBuildingRepository buildings,
    IPaymentProofStore proofs,
    IAuditService audit,
    TimeProvider clock) : IMaintenanceService
{
    private const string WholeBuildingFund = "Toàn chung cư";

    public async Task<MaintenanceOverviewResponse> GetOverviewAsync(CancellationToken ct = default)
    {
        var receivables = await repo.GetMaintenanceReceivablesAsync(ct);
        var dueByHousehold = (await repo.GetDueByHouseholdAsync(ct))
            .ToDictionary(r => (r.BillingPeriodId, r.HouseholdId), r => r.Amount);
        var paidByHousehold = (await repo.GetPaidByHouseholdAsync(ct))
            .ToDictionary(r => (r.BillingPeriodId, r.HouseholdId), r => r.Amount);
        var expenses = await repo.GetExpensesAsync(ct);
        var names = (await buildings.GetAllAsync(ct)).ToDictionary(b => b.Id, b => b.Name);

        // Dictionary không nhận key null, nên dùng 0 làm khóa cho quỹ "toàn chung cư" (Id tòa bắt đầu từ 1).
        var collected = new Dictionary<int, decimal>();
        foreach (var group in receivables.GroupBy(r => (r.BillingPeriodId, r.HouseholdId)))
        {
            var totalDue = dueByHousehold.GetValueOrDefault(group.Key);
            var paid = paidByHousehold.GetValueOrDefault(group.Key);
            var ratio = totalDue > 0 ? Math.Min(paid / totalDue, 1m) : 0m;
            foreach (var row in group)
                collected[row.BuildingId ?? 0] = collected.GetValueOrDefault(row.BuildingId ?? 0)
                    + Math.Round(row.Amount * ratio, 0);
        }

        var due = receivables.GroupBy(r => r.BuildingId ?? 0).ToDictionary(g => g.Key, g => g.Sum(r => r.Amount));
        var spent = expenses.GroupBy(e => e.BuildingId ?? 0).ToDictionary(g => g.Key, g => g.Sum(e => e.Amount));
        var expenseCount = expenses.GroupBy(e => e.BuildingId ?? 0).ToDictionary(g => g.Key, g => g.Count());

        var funds = due.Keys.Union(collected.Keys).Union(spent.Keys)
            .OrderBy(key => key)
            .Select(key =>
            {
                int? buildingId = key == 0 ? null : key;
                var fundDue = due.GetValueOrDefault(key);
                var fundCollected = collected.GetValueOrDefault(key);
                var fundSpent = spent.GetValueOrDefault(key);
                return new MaintenanceFundRow(
                    buildingId,
                    buildingId is int id && names.TryGetValue(id, out var name) ? name : WholeBuildingFund,
                    fundDue, fundCollected, fundSpent, fundCollected - fundSpent,
                    expenseCount.GetValueOrDefault(key));
            })
            .ToList();

        return new MaintenanceOverviewResponse(funds,
            funds.Sum(f => f.Due), funds.Sum(f => f.Collected),
            funds.Sum(f => f.Spent), funds.Sum(f => f.Balance));
    }

    public async Task<IReadOnlyList<MaintenanceExpenseResponse>> GetExpensesAsync(CancellationToken ct = default) =>
        (await repo.GetExpensesAsync(ct)).Select(Map).ToList();

    public async Task<ProfileOperationResult<MaintenanceExpenseResponse>> AddExpenseAsync(
        int actorId, string actorName, MaintenanceExpenseSaveRequest request, PaymentProofUpload? proof,
        CancellationToken ct = default)
    {
        var description = request.Description?.Trim() ?? string.Empty;
        if (description.Length == 0)
            return new(ProfileStatus.Invalid, Message: "Nội dung chi là bắt buộc.");
        if (request.Amount <= 0)
            return new(ProfileStatus.Invalid, Message: "Số tiền chi phải lớn hơn 0.");
        if (request.SpentAt == default)
            return new(ProfileStatus.Invalid, Message: "Ngày chi là bắt buộc.");
        if (request.SpentAt > DateOnly.FromDateTime(clock.GetLocalNow().DateTime))
            return new(ProfileStatus.Invalid, Message: "Ngày chi không được sau hôm nay.");

        BuildingEntity? building = null;
        if (request.BuildingId is int buildingId)
        {
            building = (await buildings.GetAllAsync(ct)).FirstOrDefault(b => b.Id == buildingId);
            if (building is null)
                return new(ProfileStatus.Invalid, Message: "Tòa nhà không tồn tại.");
        }

        string? proofName = null;
        if (proof is not null)
        {
            var error = PaymentProofRules.Validate(proof);
            if (error is not null)
                return new(ProfileStatus.Invalid, Message: error);
            proofName = await proofs.SaveAsync(proof, ct);
        }

        var expense = new MaintenanceExpenseEntity
        {
            BuildingId = request.BuildingId,
            Building = building,
            Amount = request.Amount,
            SpentAt = request.SpentAt,
            Description = description,
            VendorName = string.IsNullOrWhiteSpace(request.VendorName) ? null : request.VendorName.Trim(),
            ProofImagePath = proofName,
            RecordedById = actorId,
            RecordedAt = clock.GetUtcNow()
        };

        try
        {
            await repo.AddExpenseAsync(expense, ct);
            await repo.SaveChangesAsync(ct);
        }
        catch
        {
            // DB lỗi thì xóa ảnh vừa lưu để không bỏ lại file mồ côi.
            if (proofName is not null) await proofs.DeleteAsync(proofName, ct);
            throw;
        }

        await audit.LogAsync(AuditAction.CreateMaintenanceExpense, actorName, actorId, expense.Id.ToString(),
            $"Ghi chi quỹ bảo trì {request.Amount:N0} đ ngày {request.SpentAt:dd/MM/yyyy}", ct);

        return new(ProfileStatus.Success, Map(expense) with { RecordedBy = actorName });
    }

    public async Task<(Stream Stream, string ContentType)?> GetProofAsync(
        int expenseId, CancellationToken ct = default)
    {
        var expense = await repo.GetExpenseAsync(expenseId, ct);
        if (expense?.ProofImagePath is null)
            return null;
        return await proofs.OpenAsync(expense.ProofImagePath, ct);
    }

    public async Task<byte[]> ExportExcelAsync(CancellationToken ct = default)
    {
        var overview = await GetOverviewAsync(ct);
        var expenses = await GetExpensesAsync(ct);

        using var workbook = new XLWorkbook();

        var fund = workbook.Worksheets.Add("Quỹ bảo trì");
        string[] fundHeaders = ["Quỹ", "Phải thu", "Đã thu", "Đã chi", "Tồn quỹ", "Số phiếu chi"];
        for (var i = 0; i < fundHeaders.Length; i++) fund.Cell(1, i + 1).Value = fundHeaders[i];
        for (var r = 0; r < overview.Funds.Count; r++)
        {
            var row = overview.Funds[r];
            var line = r + 2;
            fund.Cell(line, 1).Value = row.FundName;
            fund.Cell(line, 2).Value = row.Due;
            fund.Cell(line, 3).Value = row.Collected;
            fund.Cell(line, 4).Value = row.Spent;
            fund.Cell(line, 5).Value = row.Balance;
            fund.Cell(line, 6).Value = row.ExpenseCount;
        }
        var totalLine = overview.Funds.Count + 2;
        fund.Cell(totalLine, 1).Value = "Tổng";
        fund.Cell(totalLine, 2).Value = overview.TotalDue;
        fund.Cell(totalLine, 3).Value = overview.TotalCollected;
        fund.Cell(totalLine, 4).Value = overview.TotalSpent;
        fund.Cell(totalLine, 5).Value = overview.TotalBalance;
        fund.Range(1, 1, 1, fundHeaders.Length).Style.Font.Bold = true;
        fund.Range(totalLine, 1, totalLine, fundHeaders.Length).Style.Font.Bold = true;
        fund.Columns().AdjustToContents();

        var expenseSheet = workbook.Worksheets.Add("Chi bảo trì");
        string[] expenseHeaders = ["Ngày chi", "Quỹ", "Số tiền", "Nội dung", "Nhà cung cấp", "Người ghi", "Thời điểm ghi"];
        for (var i = 0; i < expenseHeaders.Length; i++) expenseSheet.Cell(1, i + 1).Value = expenseHeaders[i];
        for (var r = 0; r < expenses.Count; r++)
        {
            var row = expenses[r];
            var line = r + 2;
            var spent = expenseSheet.Cell(line, 1);
            spent.Value = row.SpentAt.ToDateTime(TimeOnly.MinValue);
            spent.Style.DateFormat.Format = "dd/MM/yyyy";
            expenseSheet.Cell(line, 2).Value = row.FundName;
            expenseSheet.Cell(line, 3).Value = row.Amount;
            expenseSheet.Cell(line, 4).Value = row.Description;
            expenseSheet.Cell(line, 5).Value = row.VendorName ?? string.Empty;
            expenseSheet.Cell(line, 6).Value = row.RecordedBy;
            var recorded = expenseSheet.Cell(line, 7);
            recorded.Value = row.RecordedAt.ToOffset(TimeSpan.FromHours(7)).DateTime;
            recorded.Style.DateFormat.Format = "dd/MM/yyyy HH:mm";
        }
        expenseSheet.Range(1, 1, 1, expenseHeaders.Length).Style.Font.Bold = true;
        expenseSheet.Columns().AdjustToContents();

        using var stream = new MemoryStream();
        workbook.SaveAs(stream);
        return stream.ToArray();
    }

    private static MaintenanceExpenseResponse Map(MaintenanceExpenseEntity expense) =>
        new(expense.Id,
            expense.BuildingId,
            expense.Building?.Name ?? WholeBuildingFund,
            expense.Amount,
            expense.SpentAt,
            expense.Description,
            expense.VendorName,
            expense.ProofImagePath is null ? null : $"/api/bao-tri/chi/{expense.Id}/anh",
            expense.RecordedBy?.Username ?? string.Empty,
            expense.RecordedAt);
}

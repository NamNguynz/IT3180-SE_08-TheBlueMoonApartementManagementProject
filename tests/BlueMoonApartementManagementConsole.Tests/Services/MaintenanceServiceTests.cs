using BlueMoonApartementManagementConsole.Infrastructure.FileStorage;
using BlueMoonApartementManagementConsole.Models.DTOs;
using BlueMoonApartementManagementConsole.Models.Entities;
using BlueMoonApartementManagementConsole.Repositories;
using BlueMoonApartementManagementConsole.Services;
using BlueMoonApartementManagementConsole.Tests.Fakes;
using ClosedXML.Excel;
using Microsoft.Extensions.Time.Testing;

namespace BlueMoonApartementManagementConsole.Tests.Services;

/// <summary>
/// Quỹ bảo trì: phân bổ tiền đã nộp theo tỉ lệ, gộp quỹ theo tòa/toàn chung cư và ghi phiếu chi.
/// </summary>
public class MaintenanceServiceTests
{
    private readonly FakeMaintenanceRepository _repo = new();
    private readonly FakeBuildingRepository _buildings = new();
    private readonly FakePaymentProofStore _proofs = new();
    private readonly FakeAuditService _audit = new();
    private readonly FakeTimeProvider _clock = new(new DateTimeOffset(2026, 12, 23, 8, 0, 0, TimeSpan.Zero));
    private readonly MaintenanceService _service;

    public MaintenanceServiceTests()
    {
        _service = new MaintenanceService(_repo, _buildings, _proofs, _audit, _clock);
        _buildings.Items.Add(new BuildingEntity { Id = 1, Name = "Tòa A" });
    }

    [Fact]
    public async Task Overview_AllocatesPaymentsByRatio_AndSplitsFundsByBuilding()
    {
        _repo.Receivables.Add(new(1, 1, 1, 1, 100_000m));
        _repo.Receivables.Add(new(2, null, 1, 1, 100_000m));
        _repo.Due.Add(new(1, 1, 200_000m));
        _repo.Paid.Add(new(1, 1, 100_000m)); // nộp một nửa
        _repo.Expenses.Add(new MaintenanceExpenseEntity { Id = 1, BuildingId = 1, Amount = 30_000m });
        _repo.Expenses.Add(new MaintenanceExpenseEntity { Id = 2, BuildingId = null, Amount = 20_000m });

        var result = await _service.GetOverviewAsync();

        Assert.Equal(200_000m, result.TotalDue);
        Assert.Equal(100_000m, result.TotalCollected);
        Assert.Equal(50_000m, result.TotalSpent);
        Assert.Equal(50_000m, result.TotalBalance);

        var buildingFund = Assert.Single(result.Funds, f => f.BuildingId == 1);
        Assert.Equal("Tòa A", buildingFund.FundName);
        Assert.Equal(100_000m, buildingFund.Due);
        Assert.Equal(50_000m, buildingFund.Collected);
        Assert.Equal(30_000m, buildingFund.Spent);
        Assert.Equal(20_000m, buildingFund.Balance);
        Assert.Equal(1, buildingFund.ExpenseCount);

        var wholeFund = Assert.Single(result.Funds, f => f.BuildingId is null);
        Assert.Equal("Toàn chung cư", wholeFund.FundName);
        Assert.Equal(50_000m, wholeFund.Collected);
        Assert.Equal(30_000m, wholeFund.Balance);
    }

    [Fact]
    public async Task AddExpense_SavesAndAudits()
    {
        var result = await _service.AddExpenseAsync(7, "admin", new MaintenanceExpenseSaveRequest
        {
            BuildingId = 1, Amount = 123_000m, SpentAt = new DateOnly(2026, 12, 20),
            Description = "Sửa mái", VendorName = "Công ty X"
        }, null);

        Assert.Equal(ProfileStatus.Success, result.Status);
        var expense = Assert.Single(_repo.Expenses);
        Assert.Equal(123_000m, expense.Amount);
        Assert.Equal("Tòa A", result.Data!.FundName);
        Assert.Null(result.Data.ProofImageUrl);
        Assert.Contains(_audit.Entries, e => e.Action == AuditAction.CreateMaintenanceExpense);
    }

    [Fact]
    public async Task AddExpense_WithProof_ReturnsProofUrl()
    {
        var proof = new PaymentProofUpload("anh.jpg", "image/jpeg", 3, new MemoryStream([1, 2, 3]));

        var result = await _service.AddExpenseAsync(7, "admin", new MaintenanceExpenseSaveRequest
        {
            Amount = 10_000m, SpentAt = new DateOnly(2026, 12, 20), Description = "Thay khóa"
        }, proof);

        Assert.Equal(ProfileStatus.Success, result.Status);
        Assert.Equal("/api/bao-tri/chi/1/anh", result.Data!.ProofImageUrl);
        Assert.Single(_proofs.Saved);
    }

    [Theory]
    [InlineData(0, "Sửa mái", false)]
    [InlineData(10_000, "", false)]
    [InlineData(10_000, "Sửa mái", true)] // ngày chi trong tương lai
    public async Task AddExpense_InvalidData_IsRejected(decimal amount, string description, bool future)
    {
        var result = await _service.AddExpenseAsync(7, "admin", new MaintenanceExpenseSaveRequest
        {
            Amount = amount,
            SpentAt = future ? new DateOnly(2027, 1, 1) : new DateOnly(2026, 12, 20),
            Description = description
        }, null);

        Assert.Equal(ProfileStatus.Invalid, result.Status);
        Assert.Empty(_repo.Expenses);
    }

    [Fact]
    public async Task ExportExcel_ContainsFundAndExpenseSheets()
    {
        _repo.Receivables.Add(new(1, 1, 1, 1, 100_000m));
        _repo.Due.Add(new(1, 1, 100_000m));
        _repo.Paid.Add(new(1, 1, 100_000m));
        _repo.Expenses.Add(new MaintenanceExpenseEntity
        {
            Id = 1, BuildingId = 1, Amount = 30_000m, SpentAt = new DateOnly(2026, 12, 20),
            Description = "Sửa mái", VendorName = "Công ty X",
            RecordedBy = new AppUserEntity { Username = "admin" }
        });

        var bytes = await _service.ExportExcelAsync();

        using var stream = new MemoryStream(bytes);
        using var workbook = new XLWorkbook(stream);

        var fund = workbook.Worksheet("Quỹ bảo trì");
        Assert.Equal("Quỹ", fund.Cell(1, 1).GetString());
        Assert.Equal("Tòa A", fund.Cell(2, 1).GetString());
        Assert.Equal(100_000m, fund.Cell(2, 2).GetValue<decimal>());
        Assert.Equal(70_000m, fund.Cell(2, 5).GetValue<decimal>()); // tồn quỹ

        var expenseSheet = workbook.Worksheet("Chi bảo trì");
        Assert.Equal("Ngày chi", expenseSheet.Cell(1, 1).GetString());
        Assert.Equal("Sửa mái", expenseSheet.Cell(2, 4).GetString());
        Assert.Equal(30_000m, expenseSheet.Cell(2, 3).GetValue<decimal>());
    }

    private sealed class FakeMaintenanceRepository : IMaintenanceRepository
    {
        public List<MaintenanceReceivableRow> Receivables { get; } = [];
        public List<PeriodHouseholdAmountRow> Due { get; } = [];
        public List<PeriodHouseholdAmountRow> Paid { get; } = [];
        public List<MaintenanceExpenseEntity> Expenses { get; } = [];
        private int _nextId = 1;

        public Task<List<MaintenanceReceivableRow>> GetMaintenanceReceivablesAsync(CancellationToken ct = default) =>
            Task.FromResult(Receivables);

        public Task<List<PeriodHouseholdAmountRow>> GetDueByHouseholdAsync(CancellationToken ct = default) =>
            Task.FromResult(Due);

        public Task<List<PeriodHouseholdAmountRow>> GetPaidByHouseholdAsync(CancellationToken ct = default) =>
            Task.FromResult(Paid);

        public Task<List<MaintenanceExpenseEntity>> GetExpensesAsync(CancellationToken ct = default) =>
            Task.FromResult(Expenses);

        public Task<MaintenanceExpenseEntity?> GetExpenseAsync(int id, CancellationToken ct = default) =>
            Task.FromResult(Expenses.FirstOrDefault(e => e.Id == id));

        public Task AddExpenseAsync(MaintenanceExpenseEntity expense, CancellationToken ct = default)
        {
            expense.Id = _nextId++;
            Expenses.Add(expense);
            return Task.CompletedTask;
        }

        public Task SaveChangesAsync(CancellationToken ct = default) => Task.CompletedTask;
    }

    private sealed class FakeBuildingRepository : IBuildingRepository
    {
        public List<BuildingEntity> Items { get; } = [];

        public Task<IReadOnlyList<BuildingEntity>> GetAllAsync(CancellationToken ct = default) =>
            Task.FromResult<IReadOnlyList<BuildingEntity>>(Items);

        public Task<bool> NameExistsAsync(string name, CancellationToken ct = default) =>
            Task.FromResult(Items.Any(b => b.Name == name));

        public Task AddAsync(BuildingEntity entity, CancellationToken ct = default)
        {
            Items.Add(entity);
            return Task.CompletedTask;
        }

        public Task SaveChangesAsync(CancellationToken ct = default) => Task.CompletedTask;
    }

    private sealed class FakePaymentProofStore : IPaymentProofStore
    {
        public List<string> Saved { get; } = [];

        public Task<string> SaveAsync(PaymentProofUpload upload, CancellationToken ct = default)
        {
            Saved.Add(upload.FileName);
            return Task.FromResult("anh.jpg");
        }

        public Task<(Stream Stream, string ContentType)?> OpenAsync(string storedName, CancellationToken ct = default) =>
            Task.FromResult<(Stream Stream, string ContentType)?>(null);

        public Task DeleteAsync(string storedName, CancellationToken ct = default) => Task.CompletedTask;
    }
}

using System.ComponentModel.DataAnnotations;

namespace BlueMoonApartementManagementConsole.Models.DTOs;

/// <summary>Một quỹ bảo trì (theo tòa hoặc toàn chung cư) và số liệu thu/chi.</summary>
public sealed record MaintenanceFundRow(
    int? BuildingId,
    string FundName,
    decimal Due,
    decimal Collected,
    decimal Spent,
    decimal Balance,
    int ExpenseCount);

public sealed record MaintenanceOverviewResponse(
    IReadOnlyList<MaintenanceFundRow> Funds,
    decimal TotalDue,
    decimal TotalCollected,
    decimal TotalSpent,
    decimal TotalBalance);

/// <summary>Một phiếu chi bảo trì đã ghi.</summary>
public sealed record MaintenanceExpenseResponse(
    int Id,
    int? BuildingId,
    string FundName,
    decimal Amount,
    DateOnly SpentAt,
    string Description,
    string? VendorName,
    string? ProofImageUrl,
    string RecordedBy,
    DateTimeOffset RecordedAt);

public sealed record MaintenanceExpenseSaveRequest
{
    /// <summary>Tòa nhà của quỹ; để trống = quỹ toàn chung cư.</summary>
    public int? BuildingId { get; init; }

    [Range(typeof(decimal), "1", "1000000000000")]
    public decimal Amount { get; init; }

    public DateOnly SpentAt { get; init; }

    [Required, StringLength(500)]
    public required string Description { get; init; }

    [StringLength(150)]
    public string? VendorName { get; init; }
}

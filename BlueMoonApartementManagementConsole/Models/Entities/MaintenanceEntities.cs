namespace BlueMoonApartementManagementConsole.Models.Entities;

/// <summary>
/// Phiếu chi từ quỹ bảo trì riêng (không duyệt 2 cấp). Đã ghi thì giữ lại để đối chiếu số dư quỹ,
/// cùng nguyên tắc với các bản ghi thu tiền.
/// </summary>
public sealed class MaintenanceExpenseEntity
{
    public int Id { get; set; }

    /// <summary>Tòa nhà của quỹ; null = quỹ toàn chung cư.</summary>
    public int? BuildingId { get; set; }
    public BuildingEntity? Building { get; set; }

    public decimal Amount { get; set; }
    public DateOnly SpentAt { get; set; }

    public string Description { get; set; } = string.Empty;
    public string? VendorName { get; set; }

    /// <summary>Tên file chứng từ do IPaymentProofStore trả về; null nếu không đính kèm.</summary>
    public string? ProofImagePath { get; set; }

    public int RecordedById { get; set; }
    public AppUserEntity RecordedBy { get; set; } = null!;
    public DateTimeOffset RecordedAt { get; set; }
}

namespace BlueMoonApartementManagementConsole.Models.Entities;

/// <summary>
/// Một đợt đóng góp tự nguyện (PBI-012, AC-008, AC-009), ví dụ "Ủng hộ đồng bào bão lụt 2026".
/// Đợt không tạo khoản phải thu cho hộ nào: hộ nào đóng thì ghi một lần đóng góp (ContributionEntity),
/// hộ không đóng thì không nợ gì. Tạo xong không sửa, không xóa, giống kỳ thu.
/// </summary>
public class ContributionCampaignEntity
{
    public int Id { get; set; }
    public string Name { get; set; } = string.Empty;

    /// <summary>Nội dung, mục đích của đợt.</summary>
    public string? Description { get; set; }

    /// <summary>Thời gian nhận đóng góp, tính theo ngày Việt Nam, gồm cả hai đầu.</summary>
    public DateOnly StartDate { get; set; }
    public DateOnly EndDate { get; set; }

    /// <summary>Số tiền mong muốn quyên góp; null nếu đợt không đặt mục tiêu.</summary>
    public decimal? TargetAmount { get; set; }

    public int CreatedById { get; set; }
    public AppUserEntity CreatedBy { get; set; } = null!;
    public DateTimeOffset CreatedAt { get; set; }

    public List<ContributionEntity> Contributions { get; set; } = [];
}

/// <summary>
/// Một lần hộ đóng góp vào đợt. Đã ghi thì không sửa, không xóa, như lần nộp tiền (PBI-016).
/// Số biên nhận là "DG-" + Id (6 chữ số), không lưu riêng.
/// </summary>
public class ContributionEntity
{
    public int Id { get; set; }
    public int CampaignId { get; set; }
    public ContributionCampaignEntity Campaign { get; set; } = null!;
    public int HouseholdId { get; set; }
    public HouseholdEntity Household { get; set; } = null!;

    /// <summary>Số tiền, đồng nguyên, lớn hơn 0. Không có trần vì không có số phải thu.</summary>
    public decimal Amount { get; set; }

    /// <summary>Thời điểm nhận tiền; phải nằm trong thời gian của đợt.</summary>
    public DateTimeOffset ContributedAt { get; set; }

    public PaymentMethod Method { get; set; }

    /// <summary>Mã giao dịch hoặc nội dung chuyển khoản; bắt buộc khi chuyển khoản.</summary>
    public string? Reference { get; set; }

    public string? ContributorName { get; set; }
    public string? Note { get; set; }

    /// <summary>
    /// Tên file ảnh minh chứng (tên ngẫu nhiên do hệ thống tạo). Bắt buộc khi Kế toán/BQT ghi tay;
    /// để trống được cho lần đóng góp về qua QR sau này (PBI-020), nên cột cho phép null.
    /// </summary>
    public string? ProofImagePath { get; set; }

    public int RecordedById { get; set; }
    public AppUserEntity RecordedBy { get; set; } = null!;
    public DateTimeOffset RecordedAt { get; set; }
}

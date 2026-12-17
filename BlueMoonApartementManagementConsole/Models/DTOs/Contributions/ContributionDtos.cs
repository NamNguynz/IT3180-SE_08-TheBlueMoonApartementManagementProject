using System.ComponentModel.DataAnnotations;

namespace BlueMoonApartementManagementConsole.Models.DTOs;

/// <summary>Tình trạng của đợt theo ngày hôm nay (giờ Việt Nam); tính lại mỗi lần đọc, không lưu.</summary>
public enum ContributionCampaignStatus
{
    SapDienRa,
    DangDienRa,
    DaKetThuc
}

/// <summary>BQT tạo đợt đóng góp tự nguyện (PBI-012).</summary>
public sealed record CreateContributionCampaignRequest
{
    [StringLength(200)]
    public string? Name { get; init; }

    [StringLength(1000)]
    public string? Description { get; init; }

    public DateOnly? StartDate { get; init; }
    public DateOnly? EndDate { get; init; }

    /// <summary>Không bắt buộc; có thì phải là số đồng nguyên lớn hơn 0.</summary>
    public decimal? TargetAmount { get; init; }
}

/// <summary>Một dòng của danh sách đợt, kèm kết quả đóng góp.</summary>
public sealed record ContributionCampaignResponse(
    int Id,
    string Name,
    string? Description,
    DateOnly StartDate,
    DateOnly EndDate,
    decimal? TargetAmount,
    ContributionCampaignStatus Status,
    decimal TotalAmount,
    int ContributionCount,
    int HouseholdCount,
    string CreatedBy,
    DateTimeOffset CreatedAt);

/// <summary>Chi tiết một đợt: thông tin đợt và mọi lần đóng góp, mới nhất trước.</summary>
public sealed record ContributionCampaignDetailResponse(
    ContributionCampaignResponse Campaign,
    IReadOnlyList<ContributionResponse> Contributions);

/// <summary>Kế toán hoặc BQT ghi nhận một lần hộ đóng góp (gửi dạng form kèm file proofImage).</summary>
public sealed record RecordContributionRequest
{
    [Range(1, int.MaxValue)]
    public int HouseholdId { get; init; }

    public decimal Amount { get; init; }

    public DateTimeOffset ContributedAt { get; init; }

    // Nullable để thiếu phương thức thì bị từ chối, không lặng lẽ nhận giá trị enum đầu tiên
    public PaymentMethod? Method { get; init; }

    [StringLength(200)]
    public string? Reference { get; init; }

    [StringLength(100)]
    public string? ContributorName { get; init; }

    [StringLength(500)]
    public string? Note { get; init; }
}

public sealed record ContributionResponse(
    int Id,
    string ReceiptNumber,
    int HouseholdId,
    string HouseholdNumber,
    string ApartmentCode,
    decimal Amount,
    DateTimeOffset ContributedAt,
    PaymentMethod Method,
    string? Reference,
    string? ContributorName,
    string? Note,
    string? ProofImageUrl,
    string RecordedBy,
    DateTimeOffset RecordedAt);

/// <summary>Kết quả ghi nhận: lần đóng góp vừa lưu và đợt sau khi cộng thêm.</summary>
public sealed record RecordContributionResponse(
    ContributionResponse Contribution,
    ContributionCampaignDetailResponse Campaign);

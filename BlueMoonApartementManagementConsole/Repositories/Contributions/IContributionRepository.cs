using BlueMoonApartementManagementConsole.Models.Entities;

namespace BlueMoonApartementManagementConsole.Repositories;

/// <summary>Một đợt kèm kết quả đóng góp, tính bằng một truy vấn (SUM/COUNT trên SQL).</summary>
public sealed record ContributionCampaignRow(
    int Id,
    string Name,
    string? Description,
    DateOnly StartDate,
    DateOnly EndDate,
    decimal? TargetAmount,
    string CreatedBy,
    DateTimeOffset CreatedAt,
    decimal TotalAmount,
    int ContributionCount,
    int HouseholdCount);

/// <summary>Hộ được chọn khi ghi nhận đóng góp.</summary>
public sealed record ContributionHouseholdRow(int Id, string HouseholdNumber, string ApartmentCode);

public interface IContributionRepository
{
    /// <summary>Đã có đợt cùng tên chưa (không phân biệt hoa thường).</summary>
    Task<bool> NameExistsAsync(string name, CancellationToken ct = default);

    /// <summary>Lưu đợt mới; trả false nếu vừa có đợt khác cùng tên (unique index).</summary>
    Task<bool> AddCampaignAsync(ContributionCampaignEntity campaign, CancellationToken ct = default);

    Task<List<ContributionCampaignRow>> GetCampaignsAsync(CancellationToken ct = default);
    Task<ContributionCampaignRow?> GetCampaignAsync(int campaignId, CancellationToken ct = default);

    /// <summary>Các lần đóng góp của đợt, mới nhất trước, kèm hộ, căn hộ và người ghi.</summary>
    Task<List<ContributionEntity>> GetContributionsAsync(int campaignId, CancellationToken ct = default);

    Task<ContributionHouseholdRow?> GetHouseholdAsync(int householdId, CancellationToken ct = default);
    Task AddContributionAsync(ContributionEntity contribution, CancellationToken ct = default);
    Task<string?> GetProofPathAsync(int contributionId, CancellationToken ct = default);
}

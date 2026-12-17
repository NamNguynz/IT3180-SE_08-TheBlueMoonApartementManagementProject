using BlueMoonApartementManagementConsole.Models.DTOs;

namespace BlueMoonApartementManagementConsole.Services;

public interface IContributionService
{
    Task<IReadOnlyList<ContributionCampaignResponse>> GetCampaignsAsync(CancellationToken ct = default);
    Task<ContributionCampaignDetailResponse?> GetCampaignAsync(int campaignId, CancellationToken ct = default);

    Task<FeeItemOperationResult<ContributionCampaignResponse>> CreateCampaignAsync(
        int actorId, string actorName, CreateContributionCampaignRequest request, CancellationToken ct = default);

    Task<FeeItemOperationResult<RecordContributionResponse>> RecordAsync(
        int actorId, string actorName, int campaignId, RecordContributionRequest request,
        PaymentProofUpload? proof, CancellationToken ct = default);

    Task<(Stream Stream, string ContentType)?> GetProofAsync(int contributionId, CancellationToken ct = default);
}

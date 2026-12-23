using BlueMoonApartementManagementConsole.Models.DTOs;

namespace BlueMoonApartementManagementConsole.Services;

/// <summary>Cổng cư dân: xem hộ của mình và yêu cầu liên kết tài khoản với nhân khẩu; BQT duyệt yêu cầu.</summary>
public interface IResidentPortalService
{
    Task<ResidentHouseholdResponse?> GetMyHouseholdAsync(int userId, CancellationToken ct = default);
    Task<ResidentHomeResponse?> GetMyHomeAsync(int userId, CancellationToken ct = default);
    Task<ProfileOperationResult<ResidentClaimResponse>> SubmitLinkClaimAsync(
        int userId, string actorName, SubmitResidentClaimRequest request, CancellationToken ct = default);
    Task<ProfileOperationResult<ResidentClaimResponse>> SubmitNewResidentClaimAsync(
        int userId, string actorName, SubmitNewResidentClaimRequest request, CancellationToken ct = default);
    Task<IReadOnlyList<ResidentClaimResponse>> GetMyClaimsAsync(int userId, CancellationToken ct = default);
    Task<IReadOnlyList<ResidentDueResponse>> GetMyDuesAsync(int userId, CancellationToken ct = default);
    Task<IReadOnlyList<ResidentPaymentResponse>> GetMyPaymentHistoryAsync(int userId, CancellationToken ct = default);
    Task<IReadOnlyList<ResidentClaimResponse>> GetPendingClaimsAsync(CancellationToken ct = default);
    Task<ProfileOperationResult<ResidentClaimResponse>> ApproveAsync(
        int actorId, string actorName, int claimId, ReviewResidentClaimRequest request, CancellationToken ct = default);
    Task<ProfileOperationResult<ResidentClaimResponse>> RejectAsync(
        int actorId, string actorName, int claimId, ReviewResidentClaimRequest request, CancellationToken ct = default);
}

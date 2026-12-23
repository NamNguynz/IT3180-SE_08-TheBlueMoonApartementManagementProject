using BlueMoonApartementManagementConsole.Infrastructure.FileStorage;
using BlueMoonApartementManagementConsole.Models.DTOs;

namespace BlueMoonApartementManagementConsole.Services;

public interface ICommunityService
{
    Task<IReadOnlyList<HouseholdChoiceResponse>> GetHouseholdChoicesAsync(CancellationToken ct = default);
    Task<IReadOnlyList<NotificationResponse>> GetNotificationsAsync(
        int userId, bool isBqt, CancellationToken ct = default);
    /// <summary>Số thông báo chưa đọc của người dùng, cho badge ở sidebar và chuông thông báo.</summary>
    Task<int> GetUnreadNotificationCountAsync(int userId, bool isBqt, CancellationToken ct = default);
    Task<CommunityResult<NotificationResponse>> CreateNotificationAsync(
        int actorId, NotificationCreateRequest request, CancellationToken ct = default);
    Task<CommunityResult<bool>> MarkNotificationReadAsync(
        int userId, bool isBqt, int notificationId, CancellationToken ct = default);
    Task<IReadOnlyList<ComplaintResponse>> GetComplaintsAsync(
        int userId, bool isBqt, CancellationToken ct = default);
    Task<CommunityResult<ComplaintResponse>> CreateComplaintAsync(
        int userId, ComplaintCreateRequest request, IReadOnlyList<ComplaintAttachmentUpload> attachments,
        CancellationToken ct = default);
    Task<CommunityResult<ComplaintResponse>> ReviewComplaintAsync(
        int actorId, int complaintId, ComplaintReviewRequest request, CancellationToken ct = default);
    Task<(Stream Stream, string ContentType)?> OpenComplaintAttachmentAsync(
        int userId, bool isBqt, int complaintId, string storedName, CancellationToken ct = default);
    Task<IReadOnlyList<VoteCampaignResponse>> GetVoteCampaignsAsync(
        int userId, bool isBqt, CancellationToken ct = default);
    Task<CommunityResult<VoteCampaignResponse>> CreateVoteCampaignAsync(
        int actorId, VoteCampaignCreateRequest request, CancellationToken ct = default);
    Task<CommunityResult<VoteCampaignResponse>> SubmitBallotAsync(
        int userId, int campaignId, BallotCreateRequest request, CancellationToken ct = default);
    Task<CommunityResult<VoteCampaignResponse>> CloseVoteCampaignAsync(
        int campaignId, CancellationToken ct = default);
    Task<IReadOnlyList<FacilityItemResponse>> GetFacilityItemsAsync(CancellationToken ct = default);
    Task<CommunityResult<FacilityItemResponse>> SaveFacilityItemAsync(
        int itemId, FacilityItemSaveRequest request, CancellationToken ct = default);
    Task<CommunityResult<FacilityItemResponse>> SaveMaintenanceTaskAsync(
        int itemId, MaintenanceTaskSaveRequest request, CancellationToken ct = default);
}

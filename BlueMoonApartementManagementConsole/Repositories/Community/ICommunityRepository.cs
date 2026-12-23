using BlueMoonApartementManagementConsole.Models.Entities;

namespace BlueMoonApartementManagementConsole.Repositories;

public interface ICommunityRepository
{
    Task<ResidentEntity?> GetResidentForUserAsync(int userId, CancellationToken ct = default);
    Task<bool> HouseholdExistsAsync(int householdId, CancellationToken ct = default);
    Task<List<HouseholdEntity>> GetHouseholdChoicesAsync(CancellationToken ct = default);
    Task<List<NotificationEntity>> GetNotificationsAsync(int? householdId, bool includeAll, CancellationToken ct = default);
    Task<int> CountUnreadNotificationsAsync(
        int? householdId, bool includeAll, int userId, CancellationToken ct = default);
    Task<List<int>> GetReadNotificationIdsAsync(int userId, IReadOnlyCollection<int> notificationIds, CancellationToken ct = default);
    Task<NotificationEntity?> GetNotificationAsync(int notificationId, CancellationToken ct = default);
    Task<bool> AddNotificationReadAsync(NotificationReadEntity read, CancellationToken ct = default);
    Task AddNotificationAsync(NotificationEntity notification, CancellationToken ct = default);
    Task AddNotificationsAsync(IReadOnlyCollection<NotificationEntity> notifications, CancellationToken ct = default);
    Task<List<ComplaintEntity>> GetComplaintsAsync(
        int? householdId, bool includeAll, int? createdById, CancellationToken ct = default);
    Task<ComplaintEntity?> GetComplaintAsync(int complaintId, CancellationToken ct = default);
    Task AddComplaintAsync(ComplaintEntity complaint, CancellationToken ct = default);
    Task<List<VoteCampaignEntity>> GetVoteCampaignsAsync(bool includeUnpublished, CancellationToken ct = default);
    Task<VoteCampaignEntity?> GetVoteCampaignAsync(int campaignId, CancellationToken ct = default);
    Task AddVoteCampaignAsync(VoteCampaignEntity campaign, CancellationToken ct = default);
    Task<BallotEntity?> GetBallotAsync(int campaignId, int householdId, CancellationToken ct = default);
    Task<bool> AddBallotAsync(BallotEntity ballot, CancellationToken ct = default);
    Task<List<FacilityItemEntity>> GetFacilityItemsAsync(CancellationToken ct = default);
    Task<FacilityItemEntity?> GetFacilityItemAsync(int itemId, CancellationToken ct = default);
    Task<bool> SaveFacilityItemAsync(FacilityItemEntity item, CancellationToken ct = default);
    Task SaveChangesAsync(CancellationToken ct = default);
}

using BlueMoonApartementManagementConsole.Data;
using BlueMoonApartementManagementConsole.Models.Entities;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace BlueMoonApartementManagementConsole.Repositories;

public sealed class CommunityRepository(AppDbContext db) : ICommunityRepository
{
    public Task<ResidentEntity?> GetResidentForUserAsync(int userId, CancellationToken ct = default) =>
        db.Residents.AsNoTracking()
            .Include(r => r.Household)
            .FirstOrDefaultAsync(r => r.UserId == userId, ct);

    public Task<bool> HouseholdExistsAsync(int householdId, CancellationToken ct = default) =>
        db.Households.AnyAsync(h => h.Id == householdId, ct);

    public Task<List<HouseholdEntity>> GetHouseholdChoicesAsync(CancellationToken ct = default) =>
        db.Households.AsNoTracking()
            .OrderBy(h => h.HouseholdNumber)
            .Select(h => new HouseholdEntity { Id = h.Id, HouseholdNumber = h.HouseholdNumber })
            .ToListAsync(ct);

    public Task<List<NotificationEntity>> GetNotificationsAsync(
        int? householdId, bool includeAll, CancellationToken ct = default) =>
        db.Notifications.AsNoTracking()
            .Include(n => n.Household)
            .Include(n => n.CreatedBy)
            .Where(n => includeAll
                || n.Audience == NotificationAudience.AllResidents
                || (householdId != null && n.HouseholdId == householdId))
            .OrderByDescending(n => n.PublishedAt)
            .ThenByDescending(n => n.Id)
            .ToListAsync(ct);

    public Task<List<int>> GetReadNotificationIdsAsync(
        int userId, IReadOnlyCollection<int> notificationIds, CancellationToken ct = default) =>
        db.NotificationReads.AsNoTracking()
            .Where(r => r.UserId == userId && notificationIds.Contains(r.NotificationId))
            .Select(r => r.NotificationId)
            .ToListAsync(ct);

    /// <summary>Đếm thông báo người dùng thấy được mà chưa đọc (cùng bộ lọc với danh sách thông báo).</summary>
    public Task<int> CountUnreadNotificationsAsync(
        int? householdId, bool includeAll, int userId, CancellationToken ct = default) =>
        db.Notifications.AsNoTracking()
            .Where(n => includeAll
                || n.Audience == NotificationAudience.AllResidents
                || (householdId != null && n.HouseholdId == householdId))
            .Where(n => !db.NotificationReads.Any(r => r.NotificationId == n.Id && r.UserId == userId))
            .CountAsync(ct);

    public Task<NotificationEntity?> GetNotificationAsync(int notificationId, CancellationToken ct = default) =>
        db.Notifications.AsNoTracking()
            .Include(n => n.Household)
            .Include(n => n.CreatedBy)
            .FirstOrDefaultAsync(n => n.Id == notificationId, ct);

    public async Task<bool> AddNotificationReadAsync(NotificationReadEntity read, CancellationToken ct = default)
    {
        db.NotificationReads.Add(read);
        try
        {
            await db.SaveChangesAsync(ct);
            return true;
        }
        catch (DbUpdateException ex) when (ex.InnerException is PostgresException
               {
                   SqlState: PostgresErrorCodes.UniqueViolation,
                   ConstraintName: "IX_notification_reads_NotificationId_UserId"
               })
        {
            db.Entry(read).State = EntityState.Detached;
            return false;
        }
    }

    public async Task AddNotificationAsync(NotificationEntity notification, CancellationToken ct = default)
    {
        db.Notifications.Add(notification);
        await db.SaveChangesAsync(ct);
    }

    public async Task AddNotificationsAsync(
        IReadOnlyCollection<NotificationEntity> notifications, CancellationToken ct = default)
    {
        db.Notifications.AddRange(notifications);
        await db.SaveChangesAsync(ct);
    }

    public Task<List<ComplaintEntity>> GetComplaintsAsync(
        int? householdId, bool includeAll, int? createdById, CancellationToken ct = default) =>
        db.Complaints.AsNoTracking()
            .Include(c => c.Household)
            .Include(c => c.CreatedBy)
            .Where(c => includeAll
                || (householdId != null && c.HouseholdId == householdId
                    && (createdById == null || c.CreatedById == createdById)))
            .OrderByDescending(c => c.CreatedAt)
            .ThenByDescending(c => c.Id)
            .ToListAsync(ct);

    public Task<ComplaintEntity?> GetComplaintAsync(int complaintId, CancellationToken ct = default) =>
        db.Complaints.Include(c => c.Household).Include(c => c.CreatedBy)
            .FirstOrDefaultAsync(c => c.Id == complaintId, ct);

    public async Task AddComplaintAsync(ComplaintEntity complaint, CancellationToken ct = default)
    {
        db.Complaints.Add(complaint);
        await db.SaveChangesAsync(ct);
    }

    public Task<List<VoteCampaignEntity>> GetVoteCampaignsAsync(
        bool includeUnpublished, CancellationToken ct = default) =>
        db.VoteCampaigns.AsNoTracking()
            .Include(c => c.Options)
            .Include(c => c.Ballots)
            .Where(c => includeUnpublished || c.PublishedAt != null)
            .OrderByDescending(c => c.StartsAt)
            .ThenByDescending(c => c.Id)
            .ToListAsync(ct);

    public Task<VoteCampaignEntity?> GetVoteCampaignAsync(int campaignId, CancellationToken ct = default) =>
        db.VoteCampaigns
            .Include(c => c.Options)
            .FirstOrDefaultAsync(c => c.Id == campaignId, ct);

    public async Task AddVoteCampaignAsync(VoteCampaignEntity campaign, CancellationToken ct = default)
    {
        db.VoteCampaigns.Add(campaign);
        await db.SaveChangesAsync(ct);
    }

    public Task<BallotEntity?> GetBallotAsync(
        int campaignId, int householdId, CancellationToken ct = default) =>
        db.Ballots.AsNoTracking()
            .FirstOrDefaultAsync(b => b.CampaignId == campaignId && b.HouseholdId == householdId, ct);

    public async Task<bool> AddBallotAsync(BallotEntity ballot, CancellationToken ct = default)
    {
        db.Ballots.Add(ballot);
        try
        {
            await db.SaveChangesAsync(ct);
            return true;
        }
        catch (DbUpdateException ex) when (ex.InnerException is PostgresException
               {
                   SqlState: PostgresErrorCodes.UniqueViolation,
                   ConstraintName: "IX_ballots_CampaignId_HouseholdId"
               })
        {
            db.Entry(ballot).State = EntityState.Detached;
            return false;
        }
    }

    public Task<List<FacilityItemEntity>> GetFacilityItemsAsync(CancellationToken ct = default) =>
        db.FacilityItems.AsNoTracking()
            .Include(i => i.MaintenanceHistories).ThenInclude(h => h.ChangedBy)
            .OrderBy(i => i.Code)
            .ToListAsync(ct);

    public Task<FacilityItemEntity?> GetFacilityItemAsync(int itemId, CancellationToken ct = default) =>
        db.FacilityItems.Include(i => i.MaintenanceHistories).ThenInclude(h => h.ChangedBy)
            .FirstOrDefaultAsync(i => i.Id == itemId, ct);

    public async Task<bool> SaveFacilityItemAsync(FacilityItemEntity item, CancellationToken ct = default)
    {
        if (item.Id == 0)
            db.FacilityItems.Add(item);

        try
        {
            await db.SaveChangesAsync(ct);
            return true;
        }
        catch (DbUpdateException ex) when (ex.InnerException is PostgresException
               {
                   SqlState: PostgresErrorCodes.UniqueViolation,
                   ConstraintName: "IX_facility_items_Code"
               })
        {
            db.Entry(item).State = EntityState.Detached;
            return false;
        }
    }

    public Task SaveChangesAsync(CancellationToken ct = default) => db.SaveChangesAsync(ct);
}

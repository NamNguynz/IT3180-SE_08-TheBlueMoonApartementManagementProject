using BlueMoonApartementManagementConsole.Infrastructure.FileStorage;
using BlueMoonApartementManagementConsole.Models;
using BlueMoonApartementManagementConsole.Models.DTOs;
using BlueMoonApartementManagementConsole.Models.Entities;
using BlueMoonApartementManagementConsole.Repositories;
using BlueMoonApartementManagementConsole.Services;
using BlueMoonApartementManagementConsole.Tests.Fakes;
using Microsoft.Extensions.Time.Testing;

namespace BlueMoonApartementManagementConsole.Tests.Services;

public sealed class CommunityServiceTests
{
    [Fact]
    public async Task SubmitBallot_AllowsOneBallotPerHouseholdForEachCampaign()
    {
        var now = new DateTimeOffset(2026, 12, 15, 10, 0, 0, TimeSpan.Zero);
        var repository = new CommunityRepositoryFake();
        repository.Residents[11] = Resident(11, 1, ResidentRelationship.ChuHo);
        repository.Residents[12] = Resident(12, 1, ResidentRelationship.Con);
        repository.Campaigns.Add(Campaign(now));
        repository.Campaigns.Add(Campaign(now, 8));
        var service = CreateService(repository, now);

        var first = await service.SubmitBallotAsync(11, 7, new BallotCreateRequest(70));
        var duplicate = await service.SubmitBallotAsync(11, 7, new BallotCreateRequest(70));
        var otherResident = await service.SubmitBallotAsync(12, 7, new BallotCreateRequest(70));
        var differentCampaign = await service.SubmitBallotAsync(11, 8, new BallotCreateRequest(80));

        Assert.Equal(CommunityResultStatus.Success, first.Status);
        Assert.Equal(CommunityResultStatus.Conflict, duplicate.Status);
        Assert.Equal(CommunityResultStatus.Forbidden, otherResident.Status);
        Assert.Equal(CommunityResultStatus.Success, differentCampaign.Status);
        Assert.Single(repository.Campaigns[0].Ballots);
        Assert.Equal(11, repository.Campaigns[0].Ballots.Single().ResidentId);
        Assert.Single(repository.Campaigns[1].Ballots);
        Assert.Equal(8, repository.Campaigns[1].Ballots.Single().CampaignId);
    }

    [Fact]
    public async Task GetVoteCampaigns_HidesResultsUntilCampaignCloses()
    {
        var now = new DateTimeOffset(2026, 12, 15, 10, 0, 0, TimeSpan.Zero);
        var repository = new CommunityRepositoryFake();
        repository.Residents[11] = Resident(11, 1, ResidentRelationship.ChuHo);
        var campaign = Campaign(now);
        campaign.Ballots.Add(new BallotEntity
        {
            CampaignId = campaign.Id,
            OptionId = 70,
            HouseholdId = 3,
            ResidentId = 11,
            SubmittedAt = now.AddMinutes(-1)
        });
        repository.Campaigns.Add(campaign);
        var service = CreateService(repository, now);

        var open = (await service.GetVoteCampaignsAsync(11, false)).Single();
        campaign.ClosedAt = now;
        var closed = (await service.GetVoteCampaignsAsync(11, false)).Single();

        Assert.Null(open.TotalVotes);
        Assert.All(open.Options, option => Assert.Null(option.Votes));
        Assert.Equal(1, closed.TotalVotes);
        Assert.Equal(1, closed.Options.Single(option => option.Id == 70).Votes);
    }

    [Fact]
    public async Task CreateComplaint_ExplainsWhenAccountIsNotLinkedToAResident()
    {
        var repository = new CommunityRepositoryFake();
        var service = CreateService(repository, DateTimeOffset.UtcNow);
        var request = new ComplaintCreateRequest
        {
            Type = "Phản ánh",
            Content = "Nội dung kiểm tra"
        };

        var result = await service.CreateComplaintAsync(99, request, []);

        Assert.Equal(CommunityResultStatus.Forbidden, result.Status);
        Assert.Equal("Tài khoản chưa được liên kết với nhân khẩu đang cư trú.", result.Message);
    }

    [Fact]
    public async Task BoardNotice_IsCountedAndReadableOnlyByBqt()
    {
        var now = new DateTimeOffset(2026, 12, 15, 10, 0, 0, TimeSpan.Zero);
        var repository = new CommunityRepositoryFake();
        repository.Residents[11] = Resident(11, 1, ResidentRelationship.ChuHo);
        repository.Notifications.Add(new NotificationEntity
        {
            Id = 1,
            Title = "Việc cần BQT xử lý",
            Content = "Nội dung",
            Audience = NotificationAudience.ManagementBoard,
            PublishedAt = now,
            CreatedById = 1
        });
        var service = CreateService(repository, now);

        var residentCount = await service.GetUnreadNotificationCountAsync(11, isBqt: false);
        var boardCount = await service.GetUnreadNotificationCountAsync(11, isBqt: true);
        var residentRead = await service.MarkNotificationReadAsync(11, isBqt: false, notificationId: 1);
        var boardRead = await service.MarkNotificationReadAsync(11, isBqt: true, notificationId: 1);

        Assert.Equal(0, residentCount);
        Assert.Equal(1, boardCount);
        Assert.Equal(CommunityResultStatus.NotFound, residentRead.Status);
        Assert.Equal(CommunityResultStatus.Success, boardRead.Status);
        Assert.Single(repository.Reads);
    }

    [Fact]
    public void ComplaintAttachments_RejectUnsupportedFormatsAndOversizedFiles()
    {
        using var content = new MemoryStream([1]);
        var unsupported = new ComplaintAttachmentUpload("payload.html", "text/html", 1, content);
        var oversized = new ComplaintAttachmentUpload(
            "evidence.pdf", "application/pdf", ComplaintAttachmentStore.MaxFileBytes + 1, content);
        var accepted = new ComplaintAttachmentUpload("evidence.pdf", "application/pdf", 1, content);

        Assert.NotNull(ComplaintAttachmentStore.Validate(unsupported));
        Assert.NotNull(ComplaintAttachmentStore.Validate(oversized));
        Assert.Null(ComplaintAttachmentStore.Validate(accepted));
    }

    [Fact]
    public async Task CreateVoteCampaign_NotifiesAllResidents()
    {
        var now = new DateTimeOffset(2026, 12, 15, 10, 0, 0, TimeSpan.Zero);
        var notifications = new FakeNotificationPublisher();
        var service = CreateService(new CommunityRepositoryFake(), now, notifications);

        var result = await service.CreateVoteCampaignAsync(1, new VoteCampaignCreateRequest(
            "Sơn lại hành lang", "Mô tả", now.AddHours(1), now.AddDays(2), ["Đồng ý", "Không đồng ý"]));

        Assert.Equal(CommunityResultStatus.Success, result.Status);
        var notice = Assert.Single(notifications.Published);
        Assert.Equal(NotificationAudience.AllResidents, notice.Audience);
        Assert.Null(notice.HouseholdId);
        Assert.Contains("Sơn lại hành lang", notice.Content);
        Assert.Equal(1, notice.ActorId);
    }

    [Fact]
    public async Task ReviewComplaint_WithReply_NotifiesComplaintHousehold()
    {
        var now = new DateTimeOffset(2026, 12, 15, 10, 0, 0, TimeSpan.Zero);
        var repository = new CommunityRepositoryFake();
        repository.Complaints.Add(new ComplaintEntity
        {
            Id = 3,
            Code = "PA-20261215-01",
            HouseholdId = 7,
            Household = new HouseholdEntity { Id = 7, HouseholdNumber = "HK-0007" },
            CreatedById = 11,
            Type = "Phản ánh",
            Content = "Thang máy hỏng",
            Status = ComplaintStatus.Received,
            CreatedAt = now,
            UpdatedAt = now
        });
        var notifications = new FakeNotificationPublisher();
        var service = CreateService(repository, now, notifications);

        var result = await service.ReviewComplaintAsync(
            1, 3, new ComplaintReviewRequest(ComplaintStatus.Resolved, "Đã sửa thang máy"));

        Assert.Equal(CommunityResultStatus.Success, result.Status);
        var notice = Assert.Single(notifications.Published);
        Assert.Equal(NotificationAudience.Household, notice.Audience);
        Assert.Equal(7, notice.HouseholdId);
        Assert.Contains("PA-20261215-01", notice.Title);
    }

    [Fact]
    public async Task ReviewComplaint_WithoutNewReplyOrConclusion_DoesNotNotify()
    {
        var now = new DateTimeOffset(2026, 12, 15, 10, 0, 0, TimeSpan.Zero);
        var repository = new CommunityRepositoryFake();
        repository.Complaints.Add(new ComplaintEntity
        {
            Id = 3,
            Code = "PA-20261215-01",
            HouseholdId = 7,
            Household = new HouseholdEntity { Id = 7, HouseholdNumber = "HK-0007" },
            CreatedById = 11,
            Type = "Phản ánh",
            Content = "Thang máy hỏng",
            Status = ComplaintStatus.InProgress,
            Reply = "Đang kiểm tra",
            CreatedAt = now,
            UpdatedAt = now
        });
        var notifications = new FakeNotificationPublisher();
        var service = CreateService(repository, now, notifications);

        var result = await service.ReviewComplaintAsync(
            1, 3, new ComplaintReviewRequest(ComplaintStatus.InProgress, "Đang kiểm tra"));

        Assert.Equal(CommunityResultStatus.Success, result.Status);
        Assert.Empty(notifications.Published);
    }

    private static CommunityService CreateService(
        CommunityRepositoryFake repository, DateTimeOffset now,
        FakeNotificationPublisher? notifications = null)
    {
        var clock = new FakeTimeProvider(now);
        return new CommunityService(
            repository, new ComplaintAttachmentStoreFake(), notifications ?? new FakeNotificationPublisher(), clock);
    }

    private static ResidentEntity Resident(int id, int householdId, ResidentRelationship relationship) =>
        new()
        {
            Id = id,
            HouseholdId = householdId,
            UserId = id,
            Relationship = relationship,
            ResidenceStatus = ResidenceStatus.ThuongTru
        };

    private static VoteCampaignEntity Campaign(DateTimeOffset now, int id = 7) =>
        new()
        {
            Id = id,
            Title = "Biểu quyết",
            StartsAt = now.AddHours(-1),
            EndsAt = now.AddHours(1),
            PublishedAt = now.AddHours(-2),
            Options =
            [
                new VoteOptionEntity { Id = id * 10, CampaignId = id, Label = "Đồng ý" },
                new VoteOptionEntity { Id = id * 10 + 1, CampaignId = id, Label = "Không đồng ý" }
            ]
        };

    private sealed class ComplaintAttachmentStoreFake : IComplaintAttachmentStore
    {
        public Task<string> SaveAsync(ComplaintAttachmentUpload upload, CancellationToken ct = default) =>
            Task.FromResult("attachment.pdf");

        public Task<(Stream Stream, string ContentType)?> OpenAsync(string storedName, CancellationToken ct = default) =>
            Task.FromResult<(Stream Stream, string ContentType)?>(null);

        public Task DeleteAsync(string storedName, CancellationToken ct = default) => Task.CompletedTask;
    }

    private sealed class CommunityRepositoryFake : ICommunityRepository
    {
        public Dictionary<int, ResidentEntity> Residents { get; } = [];
        public List<VoteCampaignEntity> Campaigns { get; } = [];
        public List<NotificationEntity> Notifications { get; } = [];
        public List<NotificationReadEntity> Reads { get; } = [];
        public List<ComplaintEntity> Complaints { get; } = [];

        public Task<ResidentEntity?> GetResidentForUserAsync(int userId, CancellationToken ct = default) =>
            Task.FromResult(Residents.TryGetValue(userId, out var resident) ? resident : null);

        public Task<bool> HouseholdExistsAsync(int householdId, CancellationToken ct = default) =>
            Task.FromResult(false);

        public Task<List<HouseholdEntity>> GetHouseholdChoicesAsync(CancellationToken ct = default) =>
            Task.FromResult(new List<HouseholdEntity>());

        public Task<List<NotificationEntity>> GetNotificationsAsync(
            int? householdId, bool includeAll, CancellationToken ct = default) =>
            Task.FromResult(Notifications.Where(n => includeAll
                || n.Audience == NotificationAudience.AllResidents
                || (householdId != null && n.HouseholdId == householdId)).ToList());

        public Task<int> CountUnreadNotificationsAsync(
            int? householdId, bool includeAll, int userId, CancellationToken ct = default) =>
            Task.FromResult(Notifications.Count(n => (includeAll
                    || n.Audience == NotificationAudience.AllResidents
                    || (householdId != null && n.HouseholdId == householdId))
                && !Reads.Any(r => r.NotificationId == n.Id && r.UserId == userId)));

        public Task<List<int>> GetReadNotificationIdsAsync(
            int userId, IReadOnlyCollection<int> notificationIds, CancellationToken ct = default) =>
            Task.FromResult(Reads.Where(r => r.UserId == userId && notificationIds.Contains(r.NotificationId))
                .Select(r => r.NotificationId).ToList());

        public Task<NotificationEntity?> GetNotificationAsync(int notificationId, CancellationToken ct = default) =>
            Task.FromResult(Notifications.FirstOrDefault(n => n.Id == notificationId));

        public Task<bool> AddNotificationReadAsync(NotificationReadEntity read, CancellationToken ct = default)
        {
            Reads.Add(read);
            return Task.FromResult(true);
        }

        public Task AddNotificationAsync(NotificationEntity notification, CancellationToken ct = default)
        {
            if (notification.Id == 0) notification.Id = Notifications.Count + 1;
            Notifications.Add(notification);
            return Task.CompletedTask;
        }

        public Task AddNotificationsAsync(
            IReadOnlyCollection<NotificationEntity> notifications, CancellationToken ct = default)
        {
            foreach (var notification in notifications)
            {
                if (notification.Id == 0) notification.Id = Notifications.Count + 1;
                Notifications.Add(notification);
            }
            return Task.CompletedTask;
        }

        public Task<List<ComplaintEntity>> GetComplaintsAsync(
            int? householdId, bool includeAll, int? createdById, CancellationToken ct = default) =>
            Task.FromResult(new List<ComplaintEntity>());

        public Task<ComplaintEntity?> GetComplaintAsync(int complaintId, CancellationToken ct = default) =>
            Task.FromResult(Complaints.FirstOrDefault(c => c.Id == complaintId));

        public Task AddComplaintAsync(ComplaintEntity complaint, CancellationToken ct = default) =>
            Task.CompletedTask;

        public Task<List<VoteCampaignEntity>> GetVoteCampaignsAsync(
            bool includeUnpublished, CancellationToken ct = default) =>
            Task.FromResult(Campaigns.Where(c => includeUnpublished || c.PublishedAt is not null).ToList());

        public Task<VoteCampaignEntity?> GetVoteCampaignAsync(int campaignId, CancellationToken ct = default) =>
            Task.FromResult(Campaigns.FirstOrDefault(c => c.Id == campaignId));

        public Task AddVoteCampaignAsync(VoteCampaignEntity campaign, CancellationToken ct = default)
        {
            Campaigns.Add(campaign);
            return Task.CompletedTask;
        }

        public Task<BallotEntity?> GetBallotAsync(
            int campaignId, int householdId, CancellationToken ct = default) =>
            Task.FromResult(Campaigns.FirstOrDefault(c => c.Id == campaignId)?.Ballots
                .FirstOrDefault(b => b.HouseholdId == householdId));

        public Task<bool> AddBallotAsync(BallotEntity ballot, CancellationToken ct = default)
        {
            var campaign = Campaigns.First(c => c.Id == ballot.CampaignId);
            if (campaign.Ballots.Any(b => b.HouseholdId == ballot.HouseholdId))
                return Task.FromResult(false);
            campaign.Ballots.Add(ballot);
            return Task.FromResult(true);
        }

        public Task<List<FacilityItemEntity>> GetFacilityItemsAsync(CancellationToken ct = default) =>
            Task.FromResult(new List<FacilityItemEntity>());

        public Task<FacilityItemEntity?> GetFacilityItemAsync(int itemId, CancellationToken ct = default) =>
            Task.FromResult<FacilityItemEntity?>(null);

        public Task<bool> SaveFacilityItemAsync(FacilityItemEntity item, CancellationToken ct = default) =>
            Task.FromResult(true);

        public Task SaveChangesAsync(CancellationToken ct = default) => Task.CompletedTask;
    }
}

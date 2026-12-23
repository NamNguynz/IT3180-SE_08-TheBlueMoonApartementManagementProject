using System.Text.Json;
using BlueMoonApartementManagementConsole.Infrastructure.FileStorage;
using BlueMoonApartementManagementConsole.Models;
using BlueMoonApartementManagementConsole.Models.DTOs;
using BlueMoonApartementManagementConsole.Models.Entities;
using BlueMoonApartementManagementConsole.Repositories;

namespace BlueMoonApartementManagementConsole.Services;

public sealed class CommunityService(
    ICommunityRepository repo,
    IComplaintAttachmentStore attachments,
    INotificationPublisher notifications,
    TimeProvider clock) : ICommunityService
{
    public async Task<IReadOnlyList<HouseholdChoiceResponse>> GetHouseholdChoicesAsync(
        CancellationToken ct = default) =>
        (await repo.GetHouseholdChoicesAsync(ct))
            .Select(h => new HouseholdChoiceResponse(h.Id, h.HouseholdNumber))
            .ToList();

    public async Task<IReadOnlyList<NotificationResponse>> GetNotificationsAsync(
        int userId, bool isBqt, CancellationToken ct = default)
    {
        var resident = isBqt ? null : await repo.GetResidentForUserAsync(userId, ct);
        int? householdId = resident is { ResidenceStatus: not ResidenceStatus.DaChuyenDi }
            ? resident.HouseholdId
            : null;
        var notices = await repo.GetNotificationsAsync(householdId, isBqt, ct);
        var readIds = await repo.GetReadNotificationIdsAsync(userId, notices.Select(n => n.Id).ToArray(), ct);
        var readSet = readIds.ToHashSet();
        return notices.Select(n => Map(n, readSet.Contains(n.Id))).ToList();
    }

    public async Task<int> GetUnreadNotificationCountAsync(
        int userId, bool isBqt, CancellationToken ct = default)
    {
        var resident = isBqt ? null : await repo.GetResidentForUserAsync(userId, ct);
        int? householdId = resident is { ResidenceStatus: not ResidenceStatus.DaChuyenDi }
            ? resident.HouseholdId
            : null;
        return await repo.CountUnreadNotificationsAsync(householdId, isBqt, userId, ct);
    }

    public async Task<CommunityResult<NotificationResponse>> CreateNotificationAsync(
        int actorId, NotificationCreateRequest request, CancellationToken ct = default)
    {
        var title = request.Title?.Trim() ?? string.Empty;
        var content = request.Content?.Trim() ?? string.Empty;
        if (title.Length == 0 || content.Length == 0)
            return CommunityResult<NotificationResponse>.Invalid("Tiêu đề và nội dung thông báo là bắt buộc.");
        if (!Enum.IsDefined(request.Audience))
            return CommunityResult<NotificationResponse>.Invalid("Đối tượng nhận thông báo không hợp lệ.");
        if (request.Audience == NotificationAudience.Household
            && (request.HouseholdId is null || !await repo.HouseholdExistsAsync(request.HouseholdId.Value, ct)))
            return CommunityResult<NotificationResponse>.Invalid("Vui lòng chọn hộ nhận thông báo hợp lệ.");
        if (request.Audience == NotificationAudience.AllResidents && request.HouseholdId is not null)
            return CommunityResult<NotificationResponse>.Invalid("Thông báo toàn cư dân không nhận hộ đích.");

        var notice = new NotificationEntity
        {
            Title = title,
            Content = content,
            Audience = request.Audience,
            HouseholdId = request.HouseholdId,
            PublishedAt = clock.GetUtcNow(),
            CreatedById = actorId
        };
        await repo.AddNotificationAsync(notice, ct);
        var saved = await repo.GetNotificationAsync(notice.Id, ct)
            ?? throw new InvalidOperationException("Thông báo đã lưu nhưng không thể tải lại.");
        return CommunityResult<NotificationResponse>.Success(Map(saved, false));
    }

    public async Task<CommunityResult<bool>> MarkNotificationReadAsync(
        int userId, bool isBqt, int notificationId, CancellationToken ct = default)
    {
        var notice = await repo.GetNotificationAsync(notificationId, ct);
        if (notice is null)
            return CommunityResult<bool>.NotFound("Không tìm thấy thông báo.");

        var resident = isBqt ? null : await repo.GetResidentForUserAsync(userId, ct);
        // BQT thấy mọi thông báo trong danh sách quản trị nên cũng đánh dấu đọc được mọi thông báo.
        var visible = isBqt
            || notice.Audience == NotificationAudience.AllResidents
            || (resident is { ResidenceStatus: not ResidenceStatus.DaChuyenDi }
                && resident.HouseholdId == notice.HouseholdId);
        if (!visible)
            return CommunityResult<bool>.NotFound("Không tìm thấy thông báo.");

        var inserted = await repo.AddNotificationReadAsync(new NotificationReadEntity
        {
            NotificationId = notice.Id,
            UserId = userId,
            ReadAt = clock.GetUtcNow()
        }, ct);
        return CommunityResult<bool>.Success(inserted);
    }

    public async Task<IReadOnlyList<ComplaintResponse>> GetComplaintsAsync(
        int userId, bool isBqt, CancellationToken ct = default)
    {
        var resident = isBqt ? null : await repo.GetResidentForUserAsync(userId, ct);
        if (!isBqt && (resident is null || resident.ResidenceStatus == ResidenceStatus.DaChuyenDi))
            return [];

        var rows = await repo.GetComplaintsAsync(
            isBqt ? null : resident!.HouseholdId, isBqt, isBqt ? null : userId, ct);
        return rows.Select(Map).ToList();
    }

    public async Task<CommunityResult<ComplaintResponse>> CreateComplaintAsync(
        int userId, ComplaintCreateRequest request, IReadOnlyList<ComplaintAttachmentUpload> uploads,
        CancellationToken ct = default)
    {
        var type = request.Type?.Trim() ?? string.Empty;
        var content = request.Content?.Trim() ?? string.Empty;
        if (type.Length == 0 || content.Length == 0)
            return CommunityResult<ComplaintResponse>.Invalid("Loại phản ánh và nội dung là bắt buộc.");
        if (uploads.Count > ComplaintAttachmentStore.MaxFiles)
            return CommunityResult<ComplaintResponse>.Invalid("Mỗi phản ánh được đính kèm tối đa 3 tệp.");
        foreach (var upload in uploads)
        {
            var error = ComplaintAttachmentStore.Validate(upload);
            if (error is not null)
                return CommunityResult<ComplaintResponse>.Invalid(error);
        }

        var resident = await repo.GetResidentForUserAsync(userId, ct);
        if (resident is null || resident.ResidenceStatus == ResidenceStatus.DaChuyenDi)
            return CommunityResult<ComplaintResponse>.Forbidden("Tài khoản chưa được liên kết với nhân khẩu đang cư trú.");

        var savedNames = new List<string>(uploads.Count);
        var committed = false;
        try
        {
            foreach (var upload in uploads)
                savedNames.Add(await attachments.SaveAsync(upload, ct));

            var now = clock.GetUtcNow();
            // Chỉ gán khóa HouseholdId, không gán đối tượng Household: resident đọc bằng AsNoTracking nên EF coi hộ là
            // bản ghi mới và chèn lại, gây lỗi trùng khóa PK_households.
            var complaint = new ComplaintEntity
            {
                Code = $"PA-{now:yyyyMMdd}-{Guid.NewGuid():N}"[..32],
                HouseholdId = resident.HouseholdId,
                CreatedById = userId,
                Type = type,
                Content = content,
                AttachmentsJson = JsonSerializer.Serialize(savedNames),
                Status = ComplaintStatus.Received,
                CreatedAt = now,
                UpdatedAt = now
            };
            await repo.AddComplaintAsync(complaint, ct);
            committed = true;
            var saved = await repo.GetComplaintAsync(complaint.Id, ct)
                ?? throw new InvalidOperationException("Phản ánh đã lưu nhưng không thể tải lại.");
            return CommunityResult<ComplaintResponse>.Success(Map(saved));
        }
        finally
        {
            if (!committed)
            {
                foreach (var storedName in savedNames)
                    await attachments.DeleteAsync(storedName, ct);
            }
        }
    }

    public async Task<CommunityResult<ComplaintResponse>> ReviewComplaintAsync(
        int actorId, int complaintId, ComplaintReviewRequest request, CancellationToken ct = default)
    {
        if (!Enum.IsDefined(request.Status))
            return CommunityResult<ComplaintResponse>.Invalid("Trạng thái phản ánh không hợp lệ.");

        var complaint = await repo.GetComplaintAsync(complaintId, ct);
        if (complaint is null)
            return CommunityResult<ComplaintResponse>.NotFound("Không tìm thấy phản ánh.");

        var previousStatus = complaint.Status;
        var previousReply = complaint.Reply;
        complaint.Status = request.Status;
        complaint.Reply = string.IsNullOrWhiteSpace(request.Reply) ? null : request.Reply.Trim();
        complaint.UpdatedAt = clock.GetUtcNow();
        await repo.SaveChangesAsync(ct);

        // Cư dân biết khi phản ánh được trả lời (nội dung phản hồi mới) hoặc được kết luận (giải quyết/từ chối).
        var answered = complaint.Reply is not null
            && !string.Equals(previousReply, complaint.Reply, StringComparison.Ordinal);
        var concluded = complaint.Status != previousStatus
            && complaint.Status is ComplaintStatus.Resolved or ComplaintStatus.Rejected;
        if (answered || concluded)
        {
            await notifications.NotifyHouseholdAsync(
                complaint.HouseholdId,
                $"Phản ánh {complaint.Code} đã được Ban quản trị xử lý",
                answered
                    ? $"Ban quản trị đã trả lời phản ánh {complaint.Code}. Xem chi tiết ở mục Phản ánh, khiếu nại trên cổng cư dân."
                    : $"Phản ánh {complaint.Code} đã được kết luận. Xem chi tiết ở mục Phản ánh, khiếu nại trên cổng cư dân.",
                actorId, ct);
        }

        return CommunityResult<ComplaintResponse>.Success(Map(complaint));
    }

    public async Task<(Stream Stream, string ContentType)?> OpenComplaintAttachmentAsync(
        int userId, bool isBqt, int complaintId, string storedName, CancellationToken ct = default)
    {
        var complaint = await repo.GetComplaintAsync(complaintId, ct);
        if (complaint is null || (!isBqt && complaint.CreatedById != userId))
            return null;

        var names = DeserializeAttachments(complaint.AttachmentsJson);
        if (!names.Contains(storedName, StringComparer.Ordinal))
            return null;
        return await attachments.OpenAsync(storedName, ct);
    }

    public async Task<IReadOnlyList<VoteCampaignResponse>> GetVoteCampaignsAsync(
        int userId, bool isBqt, CancellationToken ct = default)
    {
        var now = clock.GetUtcNow();
        var resident = isBqt ? null : await repo.GetResidentForUserAsync(userId, ct);
        var householdId = resident?.HouseholdId;
        var eligible = resident is not null
            && resident.Relationship == ResidentRelationship.ChuHo
            && resident.ResidenceStatus != ResidenceStatus.DaChuyenDi;

        var campaigns = await repo.GetVoteCampaignsAsync(isBqt, ct);
        return campaigns.Select(c =>
        {
            var isClosed = c.ClosedAt is not null || now >= c.EndsAt;
            var showResults = isBqt || isClosed;
            var hasVoted = householdId is not null && c.Ballots.Any(b => b.HouseholdId == householdId);
            var canVote = eligible && c.PublishedAt is not null && !isClosed
                && now >= c.StartsAt && now < c.EndsAt && !hasVoted;
            return Map(c, hasVoted, canVote, showResults, isClosed);
        }).ToList();
    }

    public async Task<CommunityResult<VoteCampaignResponse>> CreateVoteCampaignAsync(
        int actorId, VoteCampaignCreateRequest request, CancellationToken ct = default)
    {
        var title = request.Title?.Trim() ?? string.Empty;
        var description = request.Description?.Trim() ?? string.Empty;
        var options = request.Options?
            .Select(o => o?.Trim() ?? string.Empty)
            .Where(o => o.Length > 0)
            .ToList() ?? [];
        if (title.Length == 0)
            return CommunityResult<VoteCampaignResponse>.Invalid("Tiêu đề chiến dịch là bắt buộc.");
        if (request.EndsAt <= request.StartsAt)
            return CommunityResult<VoteCampaignResponse>.Invalid("Thời điểm kết thúc phải sau thời điểm bắt đầu.");
        if (options.Count < 2 || options.Count > 10)
            return CommunityResult<VoteCampaignResponse>.Invalid("Chiến dịch cần từ 2 đến 10 phương án.");
        if (options.Distinct(StringComparer.OrdinalIgnoreCase).Count() != options.Count)
            return CommunityResult<VoteCampaignResponse>.Invalid("Các phương án không được trùng nhau.");

        var now = clock.GetUtcNow();
        var campaign = new VoteCampaignEntity
        {
            Title = title,
            Description = description,
            StartsAt = request.StartsAt,
            EndsAt = request.EndsAt,
            PublishedAt = now,
            CreatedById = actorId,
            Options = options.Select(label => new VoteOptionEntity { Label = label }).ToList()
        };
        await repo.AddVoteCampaignAsync(campaign, ct);

        await notifications.NotifyAllResidentsAsync(
            "Chiến dịch biểu quyết mới",
            $"Chiến dịch \"{title}\" đã được phát hành. Chủ hộ vào mục Biểu quyết trên cổng cư dân để xem phương án và bỏ phiếu.",
            actorId, ct);

        return CommunityResult<VoteCampaignResponse>.Success(Map(campaign, false, false, true, false));
    }

    public async Task<CommunityResult<VoteCampaignResponse>> SubmitBallotAsync(
        int userId, int campaignId, BallotCreateRequest request, CancellationToken ct = default)
    {
        var resident = await repo.GetResidentForUserAsync(userId, ct);
        if (resident is null || resident.Relationship != ResidentRelationship.ChuHo
            || resident.ResidenceStatus == ResidenceStatus.DaChuyenDi)
            return CommunityResult<VoteCampaignResponse>.Forbidden("Chỉ chủ hộ đã liên kết với tài khoản mới được bỏ phiếu.");

        var campaign = await repo.GetVoteCampaignAsync(campaignId, ct);
        if (campaign is null || campaign.PublishedAt is null)
            return CommunityResult<VoteCampaignResponse>.NotFound("Không tìm thấy chiến dịch biểu quyết.");
        var now = clock.GetUtcNow();
        if (campaign.ClosedAt is not null || now < campaign.StartsAt || now >= campaign.EndsAt)
            return CommunityResult<VoteCampaignResponse>.Conflict("Chiến dịch chưa mở hoặc đã đóng.");
        if (!campaign.Options.Any(o => o.Id == request.OptionId))
            return CommunityResult<VoteCampaignResponse>.Invalid("Phương án biểu quyết không hợp lệ.");
        if (await repo.GetBallotAsync(campaignId, resident.HouseholdId, ct) is not null)
            return CommunityResult<VoteCampaignResponse>.Conflict("Hộ gia đình đã bỏ phiếu cho chiến dịch này.");

        var ballot = new BallotEntity
        {
            CampaignId = campaign.Id,
            OptionId = request.OptionId,
            HouseholdId = resident.HouseholdId,
            ResidentId = resident.Id,
            SubmittedAt = now
        };
        if (!await repo.AddBallotAsync(ballot, ct))
            return CommunityResult<VoteCampaignResponse>.Conflict("Hộ gia đình đã bỏ phiếu cho chiến dịch này.");

        return CommunityResult<VoteCampaignResponse>.Success(
            Map(campaign, true, false, false, false));
    }

    public async Task<CommunityResult<VoteCampaignResponse>> CloseVoteCampaignAsync(
        int campaignId, CancellationToken ct = default)
    {
        var campaign = await repo.GetVoteCampaignAsync(campaignId, ct);
        if (campaign is null || campaign.PublishedAt is null)
            return CommunityResult<VoteCampaignResponse>.NotFound("Không tìm thấy chiến dịch biểu quyết.");
        if (campaign.ClosedAt is not null)
            return CommunityResult<VoteCampaignResponse>.Conflict("Chiến dịch đã được đóng.");

        campaign.ClosedAt = clock.GetUtcNow();
        await repo.SaveChangesAsync(ct);
        var results = await repo.GetVoteCampaignsAsync(true, ct);
        var saved = results.First(c => c.Id == campaignId);
        return CommunityResult<VoteCampaignResponse>.Success(Map(saved, false, false, true, true));
    }

    public async Task<IReadOnlyList<FacilityItemResponse>> GetFacilityItemsAsync(
        CancellationToken ct = default) =>
        (await repo.GetFacilityItemsAsync(ct)).Select(Map).ToList();

    public async Task<CommunityResult<FacilityItemResponse>> SaveFacilityItemAsync(
        int itemId, FacilityItemSaveRequest request, CancellationToken ct = default)
    {
        var code = request.Code?.Trim().ToUpperInvariant() ?? string.Empty;
        var name = request.Name?.Trim() ?? string.Empty;
        if (code.Length == 0 || name.Length == 0)
            return CommunityResult<FacilityItemResponse>.Invalid("Mã và tên hạng mục là bắt buộc.");
        if (!Enum.IsDefined(request.Status))
            return CommunityResult<FacilityItemResponse>.Invalid("Trạng thái hạng mục không hợp lệ.");

        FacilityItemEntity item;
        if (itemId == 0)
        {
            item = new FacilityItemEntity();
        }
        else
        {
            var existing = await repo.GetFacilityItemAsync(itemId, ct);
            if (existing is null)
                return CommunityResult<FacilityItemResponse>.NotFound("Không tìm thấy hạng mục CSVC.");
            item = existing;
        }
        item.Code = code;
        item.Name = name;
        item.Status = request.Status;
        item.Note = string.IsNullOrWhiteSpace(request.Note) ? null : request.Note.Trim();
        if (!await repo.SaveFacilityItemAsync(item, ct))
            return CommunityResult<FacilityItemResponse>.Conflict("Mã hạng mục đã được sử dụng.");
        return CommunityResult<FacilityItemResponse>.Success(Map(item));
    }

    public async Task<CommunityResult<FacilityItemResponse>> SaveMaintenanceTaskAsync(
        int itemId, MaintenanceTaskSaveRequest request, CancellationToken ct = default)
    {
        if (!Enum.IsDefined(request.Status))
            return CommunityResult<FacilityItemResponse>.Invalid("Trạng thái bảo trì không hợp lệ.");
        var item = await repo.GetFacilityItemAsync(itemId, ct);
        if (item is null)
            return CommunityResult<FacilityItemResponse>.NotFound("Không tìm thấy hạng mục CSVC.");

        var task = new MaintenanceTaskEntity
        {
            Status = request.Status,
            Assignee = string.IsNullOrWhiteSpace(request.Assignee) ? null : request.Assignee.Trim(),
            Note = string.IsNullOrWhiteSpace(request.Note) ? null : request.Note.Trim(),
            UpdatedAt = clock.GetUtcNow()
        };
        item.MaintenanceTasks.Add(task);
        if (request.Status == MaintenanceStatus.Open)
            item.Status = FacilityStatus.NeedsMaintenance;
        else if (request.Status == MaintenanceStatus.InProgress)
            item.Status = FacilityStatus.UnderMaintenance;
        else if (request.Status == MaintenanceStatus.Completed)
            item.Status = FacilityStatus.Operational;

        await repo.SaveChangesAsync(ct);
        return CommunityResult<FacilityItemResponse>.Success(Map(item));
    }

    private static NotificationResponse Map(NotificationEntity notice, bool isRead) =>
        new(notice.Id, notice.Title, notice.Content, notice.Audience,
            notice.Household?.HouseholdNumber, notice.PublishedAt, notice.CreatedBy.Username, isRead);

    private static ComplaintResponse Map(ComplaintEntity complaint) =>
        new(complaint.Id, complaint.Code, complaint.Household.HouseholdNumber, complaint.CreatedBy?.Username ?? string.Empty,
            complaint.Type, complaint.Content, DeserializeAttachments(complaint.AttachmentsJson)
                .Select(name => $"/api/cong-dong/phan-anh/{complaint.Id}/tep/{name}").ToList(),
            complaint.Status, complaint.Reply, complaint.CreatedAt, complaint.UpdatedAt);

    private static List<string> DeserializeAttachments(string json) =>
        JsonSerializer.Deserialize<List<string>>(json) ?? [];

    private static VoteCampaignResponse Map(
        VoteCampaignEntity campaign, bool hasVoted, bool canVote, bool showResults, bool isClosed)
    {
        var options = campaign.Options
            .OrderBy(o => o.Id)
            .Select(o => new VoteOptionResponse(
                o.Id,
                o.Label,
                showResults ? campaign.Ballots.Count(b => b.OptionId == o.Id) : null))
            .ToList();
        return new(campaign.Id, campaign.Title, campaign.Description, campaign.StartsAt,
            campaign.EndsAt, campaign.ClosedAt, isClosed, hasVoted, canVote,
            showResults ? campaign.Ballots.Count : null, options);
    }

    private static FacilityItemResponse Map(FacilityItemEntity item) =>
        new(item.Id, item.Code, item.Name, item.Status, item.Note,
            item.MaintenanceTasks.OrderByDescending(t => t.UpdatedAt)
                .Select(t => new MaintenanceTaskResponse(
                    t.Id, t.Status, t.Assignee, t.Note, t.UpdatedAt))
                .ToList());
}

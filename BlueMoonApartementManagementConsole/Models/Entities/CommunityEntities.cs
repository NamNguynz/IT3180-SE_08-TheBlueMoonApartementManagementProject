using BlueMoonApartementManagementConsole.Models;

namespace BlueMoonApartementManagementConsole.Models.Entities;

public enum NotificationAudience
{
    AllResidents,
    Household,
    // Việc cần Ban quản trị xử lý (duyệt hồ sơ, cấp quyền...): chỉ BQT thấy
    ManagementBoard
}

public enum ComplaintStatus
{
    Received,
    InProgress,
    Resolved,
    Rejected
}

public enum FacilityStatus
{
    Operational,
    NeedsMaintenance,
    UnderMaintenance,
    OutOfService
}

public sealed class NotificationEntity
{
    public int Id { get; set; }
    public string Title { get; set; } = string.Empty;
    public string Content { get; set; } = string.Empty;
    public NotificationAudience Audience { get; set; }
    public int? HouseholdId { get; set; }
    public DateTimeOffset PublishedAt { get; set; }
    public int CreatedById { get; set; }
    public HouseholdEntity? Household { get; set; }
    public AppUserEntity CreatedBy { get; set; } = null!;
    public ICollection<NotificationReadEntity> Reads { get; set; } = new List<NotificationReadEntity>();
}

public sealed class NotificationReadEntity
{
    public int Id { get; set; }
    public int NotificationId { get; set; }
    public int UserId { get; set; }
    public DateTimeOffset ReadAt { get; set; }
    public NotificationEntity Notification { get; set; } = null!;
    public AppUserEntity User { get; set; } = null!;
}

public sealed class ComplaintEntity
{
    public int Id { get; set; }
    public string Code { get; set; } = string.Empty;
    public int HouseholdId { get; set; }
    public int CreatedById { get; set; }
    public string Type { get; set; } = string.Empty;
    public string Content { get; set; } = string.Empty;
    public string AttachmentsJson { get; set; } = "[]";
    public ComplaintStatus Status { get; set; } = ComplaintStatus.Received;
    public string? Reply { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }
    public HouseholdEntity Household { get; set; } = null!;
    public AppUserEntity CreatedBy { get; set; } = null!;
}

public sealed class VoteCampaignEntity
{
    public int Id { get; set; }
    public string Title { get; set; } = string.Empty;
    public string Description { get; set; } = string.Empty;
    public DateTimeOffset StartsAt { get; set; }
    public DateTimeOffset EndsAt { get; set; }
    public DateTimeOffset? PublishedAt { get; set; }
    public DateTimeOffset? ClosedAt { get; set; }
    public int CreatedById { get; set; }
    public AppUserEntity CreatedBy { get; set; } = null!;
    public ICollection<VoteOptionEntity> Options { get; set; } = new List<VoteOptionEntity>();
    public ICollection<BallotEntity> Ballots { get; set; } = new List<BallotEntity>();
}

public sealed class VoteOptionEntity
{
    public int Id { get; set; }
    public int CampaignId { get; set; }
    public string Label { get; set; } = string.Empty;
    public VoteCampaignEntity Campaign { get; set; } = null!;
    public ICollection<BallotEntity> Ballots { get; set; } = new List<BallotEntity>();
}

public sealed class BallotEntity
{
    public int Id { get; set; }
    public int CampaignId { get; set; }
    public int OptionId { get; set; }
    public int HouseholdId { get; set; }
    public int ResidentId { get; set; }
    public DateTimeOffset SubmittedAt { get; set; }
    public VoteCampaignEntity Campaign { get; set; } = null!;
    public VoteOptionEntity Option { get; set; } = null!;
    public HouseholdEntity Household { get; set; } = null!;
    public ResidentEntity Resident { get; set; } = null!;
}

public sealed class FacilityItemEntity
{
    public int Id { get; set; }
    public string Code { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public FacilityStatus Status { get; set; }
    public string? Note { get; set; }

    /// <summary>Thời điểm khai báo hạng mục.</summary>
    public DateTimeOffset DeclaredAt { get; set; }

    public int CreatedById { get; set; }
    public AppUserEntity CreatedBy { get; set; } = null!;

    public ICollection<FacilityMaintenanceHistoryEntity> MaintenanceHistories { get; set; }
        = new List<FacilityMaintenanceHistoryEntity>();
}

/// <summary>Một mốc lịch sử: khai báo hạng mục (FromStatus = null) hoặc đổi trạng thái.</summary>
public sealed class FacilityMaintenanceHistoryEntity
{
    public int Id { get; set; }
    public int ItemId { get; set; }
    public FacilityStatus? FromStatus { get; set; }
    public FacilityStatus ToStatus { get; set; }
    public string? Note { get; set; }
    public DateTimeOffset ChangedAt { get; set; }
    public int ChangedById { get; set; }
    public AppUserEntity ChangedBy { get; set; } = null!;
    public FacilityItemEntity Item { get; set; } = null!;
}

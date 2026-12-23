using System.ComponentModel.DataAnnotations;
using BlueMoonApartementManagementConsole.Models.Entities;
using Microsoft.AspNetCore.Http;

namespace BlueMoonApartementManagementConsole.Models.DTOs;

public sealed record NotificationCreateRequest(
    [param: Required, StringLength(150, MinimumLength = 1)] string Title,
    [param: Required, StringLength(5000, MinimumLength = 1)] string Content,
    NotificationAudience Audience,
    int? HouseholdId);

public sealed record HouseholdChoiceResponse(int Id, string HouseholdNumber);

/// <summary>Số thông báo chưa đọc của tài khoản đang đăng nhập (badge ở sidebar).</summary>
public sealed record UnreadNotificationCountResponse(int Count);

public sealed record NotificationResponse(
    int Id,
    string Title,
    string Content,
    NotificationAudience Audience,
    string? HouseholdNumber,
    DateTimeOffset PublishedAt,
    string CreatedBy,
    bool IsRead);

public sealed class ComplaintCreateRequest
{
    [Required, StringLength(50, MinimumLength = 1)]
    public string Type { get; set; } = string.Empty;

    [Required, StringLength(4000, MinimumLength = 1)]
    public string Content { get; set; } = string.Empty;

    public List<IFormFile> Attachments { get; set; } = [];
}

public sealed record ComplaintReviewRequest(
    ComplaintStatus Status,
    [param: StringLength(2000)] string? Reply);

public sealed record ComplaintResponse(
    int Id,
    string Code,
    string HouseholdNumber,
    string CreatedBy,
    string Type,
    string Content,
    IReadOnlyList<string> Attachments,
    ComplaintStatus Status,
    string? Reply,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt);

public sealed record VoteCampaignCreateRequest(
    [param: Required, StringLength(150, MinimumLength = 1)] string Title,
    [param: StringLength(3000)] string? Description,
    DateTimeOffset StartsAt,
    DateTimeOffset EndsAt,
    [param: MinLength(2)] IReadOnlyList<string> Options);

public sealed record BallotCreateRequest(int OptionId);

public sealed record VoteOptionResponse(int Id, string Label, int? Votes);

public sealed record VoteCampaignResponse(
    int Id,
    string Title,
    string Description,
    DateTimeOffset StartsAt,
    DateTimeOffset EndsAt,
    DateTimeOffset? ClosedAt,
    bool IsClosed,
    bool HasVoted,
    bool CanVote,
    int? TotalVotes,
    IReadOnlyList<VoteOptionResponse> Options);

public sealed record FacilityItemSaveRequest(
    [param: Required, StringLength(30, MinimumLength = 1)] string Code,
    [param: Required, StringLength(150, MinimumLength = 1)] string Name,
    FacilityStatus Status,
    [param: StringLength(1000)] string? Note);

public sealed record MaintenanceTaskSaveRequest(
    MaintenanceStatus Status,
    [param: StringLength(100)] string? Assignee,
    [param: StringLength(2000)] string? Note);

public sealed record MaintenanceTaskResponse(
    int Id,
    MaintenanceStatus Status,
    string? Assignee,
    string? Note,
    DateTimeOffset UpdatedAt);

public sealed record FacilityItemResponse(
    int Id,
    string Code,
    string Name,
    FacilityStatus Status,
    string? Note,
    IReadOnlyList<MaintenanceTaskResponse> MaintenanceTasks);

public enum CommunityResultStatus
{
    Success,
    Invalid,
    NotFound,
    Conflict,
    Forbidden
}

public sealed record CommunityResult<T>(
    CommunityResultStatus Status,
    T? Data = default,
    string? Message = null)
{
    public static CommunityResult<T> Success(T data) => new(CommunityResultStatus.Success, data);
    public static CommunityResult<T> Invalid(string message) => new(CommunityResultStatus.Invalid, Message: message);
    public static CommunityResult<T> NotFound(string message) => new(CommunityResultStatus.NotFound, Message: message);
    public static CommunityResult<T> Conflict(string message) => new(CommunityResultStatus.Conflict, Message: message);
    public static CommunityResult<T> Forbidden(string message) => new(CommunityResultStatus.Forbidden, Message: message);
}

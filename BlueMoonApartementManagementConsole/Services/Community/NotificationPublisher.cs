using BlueMoonApartementManagementConsole.Models.Entities;
using BlueMoonApartementManagementConsole.Repositories;

namespace BlueMoonApartementManagementConsole.Services;

public sealed class NotificationPublisher(ICommunityRepository repo, TimeProvider clock)
    : INotificationPublisher
{
    public Task NotifyManagementBoardAsync(
        string title, string content, int actorId, CancellationToken ct = default) =>
        PublishAsync(NotificationAudience.ManagementBoard, null, title, content, actorId, ct);

    public Task NotifyHouseholdAsync(
        int householdId, string title, string content, int actorId, CancellationToken ct = default) =>
        PublishAsync(NotificationAudience.Household, householdId, title, content, actorId, ct);

    public Task NotifyAllResidentsAsync(
        string title, string content, int actorId, CancellationToken ct = default) =>
        PublishAsync(NotificationAudience.AllResidents, null, title, content, actorId, ct);

    private Task PublishAsync(
        NotificationAudience audience, int? householdId,
        string title, string content, int actorId, CancellationToken ct) =>
        repo.AddNotificationAsync(new NotificationEntity
        {
            Title = title,
            Content = content,
            Audience = audience,
            HouseholdId = householdId,
            PublishedAt = clock.GetUtcNow(),
            CreatedById = actorId
        }, ct);
}

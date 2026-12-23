using BlueMoonApartementManagementConsole.Models.Entities;
using BlueMoonApartementManagementConsole.Services;

namespace BlueMoonApartementManagementConsole.Tests.Fakes;

/// <summary>Ghi lại các thông báo tự động đã phát để test khẳng định nội dung/đối tượng.</summary>
public sealed class FakeNotificationPublisher : INotificationPublisher
{
    public List<PublishedNotification> Published { get; } = [];

    public Task NotifyManagementBoardAsync(
        string title, string content, int actorId, CancellationToken ct = default) =>
        Publish(NotificationAudience.ManagementBoard, null, title, content, actorId);

    public Task NotifyHouseholdAsync(
        int householdId, string title, string content, int actorId, CancellationToken ct = default) =>
        Publish(NotificationAudience.Household, householdId, title, content, actorId);

    public Task NotifyHouseholdsAsync(
        IReadOnlyCollection<int> householdIds, string title, string content, int actorId,
        CancellationToken ct = default)
    {
        foreach (var householdId in householdIds.Distinct())
            Publish(NotificationAudience.Household, householdId, title, content, actorId);
        return Task.CompletedTask;
    }

    public Task NotifyAllResidentsAsync(
        string title, string content, int actorId, CancellationToken ct = default) =>
        Publish(NotificationAudience.AllResidents, null, title, content, actorId);

    private Task Publish(
        NotificationAudience audience, int? householdId,
        string title, string content, int actorId)
    {
        Published.Add(new PublishedNotification(audience, householdId, title, content, actorId));
        return Task.CompletedTask;
    }
}

public sealed record PublishedNotification(
    NotificationAudience Audience,
    int? HouseholdId,
    string Title,
    string Content,
    int ActorId);

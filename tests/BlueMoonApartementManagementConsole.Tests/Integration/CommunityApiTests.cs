using System.Net;
using System.Net.Http.Json;
using BlueMoonApartementManagementConsole.Models.DTOs;
using BlueMoonApartementManagementConsole.Models.Entities;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace BlueMoonApartementManagementConsole.Tests.Integration;

[Collection(SequentialDatabaseCollection.Name)]
public sealed class CommunityApiTests(BlueMoonAppFactory factory) : IClassFixture<BlueMoonAppFactory>
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter() }
    };

    [SkippableFact]
    public async Task PublishedNotificationFacilityAndMaintenanceRemainAvailableOnSubsequentRequests()
    {
        Skip.If(BlueMoonAppFactory.ConnectionString is null, BlueMoonAppFactory.SkipReason);
        using var admin = await factory.CreateSignedInAdminClientAsync();
        var marker = Guid.NewGuid().ToString("N");

        var notification = await admin.PostAsJsonAsync("/api/cong-dong/thong-bao",
            new NotificationCreateRequest($"G7 {marker}", "Thông báo kiểm tra reload.", NotificationAudience.AllResidents, null));
        Assert.True(notification.StatusCode == HttpStatusCode.OK,
            $"Notification create returned {(int)notification.StatusCode}: {await notification.Content.ReadAsStringAsync()}");
        var published = await notification.Content.ReadFromJsonAsync<NotificationResponse>(Json);
        Assert.Equal("admin", published!.CreatedBy);

        var notifications = await admin.GetFromJsonAsync<List<NotificationResponse>>("/api/cong-dong/thong-bao", Json);
        Assert.Contains(notifications!, n => n.Title == $"G7 {marker}");

        var facility = await admin.PostAsJsonAsync("/api/cong-dong/co-so-vat-chat",
            new FacilityItemSaveRequest($"G7_{marker[..12]}", "Hạng mục kiểm tra reload.",
                FacilityStatus.Operational, "Khai báo mới"));
        Assert.True(facility.StatusCode == HttpStatusCode.OK,
            $"Facility create returned {(int)facility.StatusCode}: {await facility.Content.ReadAsStringAsync()}");
        var created = await facility.Content.ReadFromJsonAsync<FacilityItemResponse>(Json);
        var first = Assert.Single(created!.MaintenanceHistories);
        Assert.Null(first.FromStatus);
        Assert.Equal(FacilityStatus.Operational, first.ToStatus);
        Assert.Equal(created.DeclaredAt, first.ChangedAt);

        var updated = await admin.PutAsJsonAsync($"/api/cong-dong/co-so-vat-chat/{created.Id}",
            new FacilityItemSaveRequest($"G7_{marker[..12]}", "Hạng mục kiểm tra reload.",
                FacilityStatus.NeedsMaintenance, "Cần kiểm tra thang máy"));
        Assert.Equal(HttpStatusCode.OK, updated.StatusCode);

        var afterUpdate = await admin.GetFromJsonAsync<List<FacilityItemResponse>>("/api/cong-dong/co-so-vat-chat", Json);
        var persistedFacility = Assert.Single(afterUpdate!, item => item.Id == created.Id);
        Assert.Equal(FacilityStatus.NeedsMaintenance, persistedFacility.Status);
        var history = persistedFacility.MaintenanceHistories;
        Assert.Equal(2, history.Count);
        Assert.Null(history[0].FromStatus);
        Assert.Equal(FacilityStatus.Operational, history[0].ToStatus);
        Assert.Equal(persistedFacility.DeclaredAt, history[0].ChangedAt);
        Assert.Equal(FacilityStatus.Operational, history[1].FromStatus);
        Assert.Equal(FacilityStatus.NeedsMaintenance, history[1].ToStatus);
        Assert.Equal("Cần kiểm tra thang máy", history[1].Note);
        Assert.True(history[1].ChangedAt >= history[0].ChangedAt);
    }

    [SkippableFact]
    public async Task VoteCampaignCanBeClosedAndResultsPersistAcrossRequests()
    {
        Skip.If(BlueMoonAppFactory.ConnectionString is null, BlueMoonAppFactory.SkipReason);
        using var admin = await factory.CreateSignedInAdminClientAsync();
        var now = DateTimeOffset.UtcNow;
        var title = $"G7 biểu quyết {Guid.NewGuid():N}";
        var created = await admin.PostAsJsonAsync("/api/cong-dong/bieu-quyet",
            new VoteCampaignCreateRequest(title, "Kiểm tra lưu trạng thái.", now.AddMinutes(-1), now.AddHours(1),
                ["Phương án A", "Phương án B"]));
        Assert.True(created.StatusCode == HttpStatusCode.OK,
            $"Campaign create returned {(int)created.StatusCode}: {await created.Content.ReadAsStringAsync()}");

        var campaigns = await admin.GetFromJsonAsync<List<VoteCampaignResponse>>("/api/cong-dong/bieu-quyet", Json);
        var campaign = Assert.Single(campaigns!, item => item.Title == title);
        Assert.False(campaign.IsClosed);

        var close = await admin.PostAsync($"/api/cong-dong/bieu-quyet/{campaign.Id}/dong", null);
        Assert.True(close.StatusCode == HttpStatusCode.OK,
            $"Campaign close returned {(int)close.StatusCode}: {await close.Content.ReadAsStringAsync()}");
        var afterClose = await admin.GetFromJsonAsync<List<VoteCampaignResponse>>("/api/cong-dong/bieu-quyet", Json);
        var persisted = Assert.Single(afterClose!, item => item.Id == campaign.Id);
        Assert.True(persisted.IsClosed);
        Assert.Equal(0, persisted.TotalVotes);
    }
}

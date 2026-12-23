using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using BlueMoonApartementManagementConsole.Data;
using BlueMoonApartementManagementConsole.Infrastructure.FileStorage;
using BlueMoonApartementManagementConsole.Models.DTOs;
using BlueMoonApartementManagementConsole.Models.Entities;
using BlueMoonApartementManagementConsole.Tests.Integration.Acceptance;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace BlueMoonApartementManagementConsole.Tests.Integration;

/// <summary>
/// Test tích hợp phản ánh, khiếu nại (PBI-035, PBI-036) trên PostgreSQL thật: cư dân gửi, Ban quản trị trả lời, cư dân xem lại.
/// Dữ liệu giả có tiền tố riêng, xóa khi test xong. Cần BLUEMOON_TEST_CONNECTION, nếu không các test bị skip.
/// </summary>
[Collection(SequentialDatabaseCollection.Name)]
[Trait("PBI", "PBI-035")]
public sealed class ComplaintApiTests(BlueMoonAppFactory factory) : IClassFixture<BlueMoonAppFactory>, IAsyncLifetime
{
    private const string ComplaintsUrl = "/api/cong-dong/phan-anh";

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter() }
    };

    private static readonly byte[] PngBytes = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 0x01, 0x02];

    private readonly TestAccounts _accounts = new(factory);
    private readonly string _prefix = "PA" + Guid.NewGuid().ToString("N")[..8].ToUpperInvariant();

    public Task InitializeAsync() => Task.CompletedTask;

    public async Task DisposeAsync()
    {
        if (BlueMoonAppFactory.ConnectionString is null) return;

        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var files = scope.ServiceProvider.GetRequiredService<IComplaintAttachmentStore>();

            // Phản ánh giữ khóa tới hộ và tài khoản nên xóa trước; tệp đính kèm nằm ngoài database, phải xóa riêng
            var complaints = db.Complaints.Where(c => c.Household.HouseholdNumber.StartsWith(_prefix));
            foreach (var attachmentsJson in await complaints.Select(c => c.AttachmentsJson).ToListAsync())
            {
                foreach (var storedName in JsonSerializer.Deserialize<List<string>>(attachmentsJson)!)
                    await files.DeleteAsync(storedName);
            }
            await complaints.ExecuteDeleteAsync();
            await db.Notifications.Where(n => n.Household!.HouseholdNumber.StartsWith(_prefix)).ExecuteDeleteAsync();
            await db.Apartments.Where(a => a.Code.StartsWith(_prefix)).ExecuteDeleteAsync();
        }
        await _accounts.CleanupAsync();
    }

    // ===== Test =====

    [SkippableTheory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ResidentSubmitsComplaint_IsSavedOnce_WithoutDuplicatingHousehold(bool withAttachment)
    {
        SkipIfNoDatabase();
        var admin = await factory.CreateSignedInAdminClientAsync();
        var account = await _accounts.SeedAsync("cudan_pa", UserRole.CU_DAN);
        var householdId = await CreateHouseholdAsync(admin, "A", account.Id);
        var resident = await LoginAsync(account, UserRole.CU_DAN);

        var created = await ReadAsync<ComplaintResponse>(
            await SubmitAsync(resident, "Đèn hành lang tầng 5 hỏng.", withAttachment));

        Assert.StartsWith("PA-", created.Code);
        Assert.Equal((ComplaintStatus.Received, $"{_prefix}-A", (string?)null),
            (created.Status, created.HouseholdNumber, created.Reply));
        Assert.Equal(withAttachment ? 1 : 0, created.Attachments.Count);

        // Đọc lại bằng request khác: cư dân và Ban quản trị cùng thấy đúng một phản ánh
        var mine = await ReadAsync<List<ComplaintResponse>>(await resident.GetAsync(ComplaintsUrl));
        Assert.Equal(created.Code, Assert.Single(mine).Code);
        var all = await ReadAsync<List<ComplaintResponse>>(await admin.GetAsync(ComplaintsUrl));
        Assert.Single(all, c => c.Code == created.Code);

        if (withAttachment)
        {
            var file = await resident.GetAsync(created.Attachments[0]);
            Assert.Equal((HttpStatusCode.OK, "image/png"), (file.StatusCode, file.Content.Headers.ContentType?.MediaType));
            Assert.Equal(PngBytes, await file.Content.ReadAsByteArrayAsync());
        }

        // Lỗi cũ: gắn cả đối tượng hộ vào phản ánh làm EF chèn lại hộ và nhân khẩu (trùng PK_households, lỗi 500)
        await using var scope = factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        Assert.Equal((householdId, account.Id), await db.Complaints.Where(c => c.Id == created.Id)
            .Select(c => new ValueTuple<int, int>(c.HouseholdId, c.CreatedById)).SingleAsync());
        Assert.Equal(1, await db.Households.CountAsync(h => h.HouseholdNumber.StartsWith(_prefix)));
        Assert.Equal(1, await db.Residents.CountAsync(r => r.HouseholdId == householdId));
    }

    [SkippableFact]
    public async Task ManagementReply_ReachesTheResident_AndStaysHiddenFromOtherHouseholds()
    {
        SkipIfNoDatabase();
        var admin = await factory.CreateSignedInAdminClientAsync();
        var account = await _accounts.SeedAsync("cudan_pa_a", UserRole.CU_DAN);
        var neighbourAccount = await _accounts.SeedAsync("cudan_pa_b", UserRole.CU_DAN);
        await CreateHouseholdAsync(admin, "A", account.Id);
        await CreateHouseholdAsync(admin, "B", neighbourAccount.Id);
        var resident = await LoginAsync(account, UserRole.CU_DAN);
        var neighbour = await LoginAsync(neighbourAccount, UserRole.CU_DAN);
        var complaint = await ReadAsync<ComplaintResponse>(
            await SubmitAsync(resident, "Thang máy số 2 kêu to.", withAttachment: true));

        await ReadAsync<ComplaintResponse>(await admin.PutAsJsonAsync(
            $"{ComplaintsUrl}/{complaint.Id}", new ComplaintReviewRequest(ComplaintStatus.Resolved, "Đã sửa thang máy."), Json));

        var seen = Assert.Single(await ReadAsync<List<ComplaintResponse>>(await resident.GetAsync(ComplaintsUrl)));
        Assert.Equal((ComplaintStatus.Resolved, "Đã sửa thang máy."), (seen.Status, seen.Reply));
        var notifications = await ReadAsync<List<NotificationResponse>>(await resident.GetAsync("/api/cong-dong/thong-bao"));
        Assert.Contains(notifications, n => n.Title.Contains(complaint.Code));

        // Hộ khác không thấy phản ánh, không tải được tệp đính kèm
        Assert.Empty(await ReadAsync<List<ComplaintResponse>>(await neighbour.GetAsync(ComplaintsUrl)));
        Assert.Equal(HttpStatusCode.NotFound, (await neighbour.GetAsync(complaint.Attachments[0])).StatusCode);
    }

    // ===== Hàm hỗ trợ =====

    private static void SkipIfNoDatabase() =>
        Skip.If(BlueMoonAppFactory.ConnectionString is null, BlueMoonAppFactory.SkipReason);

    private Task<HttpClient> LoginAsync(AppUserEntity user, UserRole role) =>
        ServicesTestSupport.LoginAsync(factory, user, role, TestAccounts.Password);

    private static async Task<T> ReadAsync<T>(HttpResponseMessage response, HttpStatusCode expected = HttpStatusCode.OK)
    {
        Assert.True(response.StatusCode == expected,
            $"Mong đợi {(int)expected}, nhận {(int)response.StatusCode}: {await response.Content.ReadAsStringAsync()}");
        return (await response.Content.ReadFromJsonAsync<T>(Json))!;
    }

    private static Task<HttpResponseMessage> SubmitAsync(HttpClient resident, string content, bool withAttachment)
    {
        var form = new MultipartFormDataContent
        {
            { new StringContent("Cơ sở vật chất"), "Type" },
            { new StringContent(content), "Content" }
        };
        if (withAttachment)
        {
            var file = new ByteArrayContent(PngBytes);
            file.Headers.ContentType = new MediaTypeHeaderValue("image/png");
            form.Add(file, "Attachments", "hien-truong.png");
        }
        return resident.PostAsync(ComplaintsUrl, form);
    }

    /// <summary>Tạo căn hộ có một chủ hộ, gắn sẵn tài khoản cư dân (bước duyệt liên kết đã có test riêng).</summary>
    private async Task<int> CreateHouseholdAsync(HttpClient admin, string suffix, int residentUserId)
    {
        var apartment = await ReadAsync<ApartmentProfileResponse>(await admin.PostAsJsonAsync("/api/can-ho", new CreateApartmentRequest
        {
            Code = $"{_prefix}-{suffix}",
            BuildingId = await TestBuilding.IdAsync(admin, "Tòa test phản ánh"),
            Type = ApartmentType.CanHo,
            Floor = 5,
            Area = 50m,
            BedroomCount = 2,
            Status = ApartmentStatus.DangChoThue
        }, Json), HttpStatusCode.Created);

        var household = await ReadAsync<HouseholdProfileResponse>(await admin.PostAsJsonAsync(
            $"/api/ho-gia-dinh/can-ho/{apartment.Id}", new CreateHouseholdRequest
            {
                HouseholdNumber = $"{_prefix}-{suffix}",
                HouseNumber = $"{_prefix}-{suffix}",
                RegisteredAt = new DateTimeOffset(2024, 1, 2, 0, 0, 0, TimeSpan.Zero),
                Residents = [new ResidentProfileRequest
                {
                    FullName = "Phạm Thị Phản Ánh",
                    DateOfBirth = new DateTimeOffset(1988, 7, 8, 0, 0, 0, TimeSpan.Zero),
                    Gender = "Nữ",
                    Relationship = ResidentRelationship.ChuHo
                }]
            }, Json), HttpStatusCode.Created);

        await using var scope = factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var linked = await db.Residents.Where(r => r.HouseholdId == household.Id)
            .ExecuteUpdateAsync(s => s.SetProperty(r => r.UserId, (int?)residentUserId));
        Assert.Equal(1, linked);
        return household.Id;
    }
}

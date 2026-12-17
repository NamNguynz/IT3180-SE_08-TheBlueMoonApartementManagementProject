using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using BlueMoonApartementManagementConsole.Data;
using BlueMoonApartementManagementConsole.Models.DTOs;
using BlueMoonApartementManagementConsole.Models.Entities;
using BlueMoonApartementManagementConsole.Tests.Integration.Acceptance;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace BlueMoonApartementManagementConsole.Tests.Integration;

/// <summary>
/// Test tích hợp đợt đóng góp tự nguyện (PBI-012) trên PostgreSQL thật: BQT tạo đợt, Kế toán ghi nhận đóng góp
/// qua API như trang Đợt đóng góp; đợt không sinh khoản phải thu; tiền đóng góp vào cột Khoản tự nguyện của báo cáo thu chi.
/// Dữ liệu giả có tiền tố riêng, xóa khi test xong. Cần BLUEMOON_TEST_CONNECTION, nếu không các test bị skip.
/// </summary>
[Collection(SequentialDatabaseCollection.Name)]
[Trait("PBI", "PBI-012")]
public class ContributionApiTests(BlueMoonAppFactory factory) : IClassFixture<BlueMoonAppFactory>, IAsyncLifetime
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter() }
    };

    private readonly TestAccounts _accounts = new(factory);
    private readonly string _tag = "DG" + Guid.NewGuid().ToString("N")[..6].ToUpperInvariant();

    // Quy tắc thời gian của đợt và báo cáo đều tính theo ngày Việt Nam, kể cả khi máy chạy test để giờ UTC
    private static DateOnly VietnamToday =>
        DateOnly.FromDateTime(DateTimeOffset.UtcNow.ToOffset(TimeSpan.FromHours(7)).DateTime);

    public Task InitializeAsync() => Task.CompletedTask;

    public async Task DisposeAsync()
    {
        if (BlueMoonAppFactory.ConnectionString is null) return;

        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            // Lần đóng góp giữ khóa tới đợt, hộ và tài khoản ghi; đợt giữ khóa tới tài khoản tạo
            await db.Contributions.Where(c => c.Campaign.Name.StartsWith(_tag)).ExecuteDeleteAsync();
            await db.ContributionCampaigns.Where(c => c.Name.StartsWith(_tag)).ExecuteDeleteAsync();
            await db.Apartments.Where(a => a.Code.StartsWith(_tag)).ExecuteDeleteAsync();
        }
        await _accounts.CleanupAsync();
    }

    [SkippableFact]
    public async Task BqtCreatesCampaign_AccountantRecords_NoReceivables_AndIncomeReportShowsVoluntary()
    {
        SkipIfNoDatabase();
        var roles = await ServicesTestSupport.SeedRolesAsync(_accounts, "dg");
        var bqt = await LoginAsync(roles.Bqt, UserRole.BQT);
        var accountant = await LoginAsync(roles.Accountant, UserRole.KE_TOAN);
        var householdId = await CreateHouseholdAsync(await factory.CreateSignedInAdminClientAsync());

        var receivablesBefore = await CountAsync(db => db.Receivables.CountAsync());
        var periodsBefore = await CountAsync(db => db.BillingPeriods.CountAsync());
        var voluntaryBefore = await VoluntaryIncomeTodayAsync(bqt);

        // AC-008: BQT tạo đợt hợp lệ thì lưu; đợt không sinh khoản phải thu hay kỳ thu nào
        var campaign = await ReadAsync<ContributionCampaignResponse>(
            await CreateCampaignAsync(bqt, _tag + " Ủng hộ bão lụt", target: 10_000_000m), HttpStatusCode.Created);
        Assert.Equal(ContributionCampaignStatus.DangDienRa, campaign.Status);
        Assert.Equal(receivablesBefore, await CountAsync(db => db.Receivables.CountAsync()));
        Assert.Equal(periodsBefore, await CountAsync(db => db.BillingPeriods.CountAsync()));

        // Kế toán ghi nhận được; BQT cũng ghi nhận được (G5: cả hai đều ghi)
        var first = await ReadAsync<RecordContributionResponse>(
            await RecordAsync(accountant, campaign.Id, householdId, 300_000m, PaymentMethod.TienMat), HttpStatusCode.Created);
        Assert.Matches("^DG-\\d{6}$", first.Contribution.ReceiptNumber);
        var second = await ReadAsync<RecordContributionResponse>(
            await RecordAsync(bqt, campaign.Id, householdId, 200_000m, PaymentMethod.ChuyenKhoan, reference: "FT26351TEST"),
            HttpStatusCode.Created);
        Assert.Equal((500_000m, 2, 1),
            (second.Campaign.Campaign.TotalAmount, second.Campaign.Campaign.ContributionCount, second.Campaign.Campaign.HouseholdCount));

        // Ảnh minh chứng tải qua API được bảo vệ
        var proof = await accountant.GetAsync(first.Contribution.ProofImageUrl);
        Assert.Equal(HttpStatusCode.OK, proof.StatusCode);
        Assert.Equal("image/png", proof.Content.Headers.ContentType?.MediaType);

        // Danh sách đợt hiện kết quả
        var list = await ReadAsync<List<ContributionCampaignResponse>>(await accountant.GetAsync("/api/dong-gop"), HttpStatusCode.OK);
        Assert.Equal(500_000m, Assert.Single(list, c => c.Id == campaign.Id).TotalAmount);

        // Báo cáo thu chi: tiền đóng góp vào cột Khoản tự nguyện (trước đây luôn bằng 0)
        Assert.Equal(voluntaryBefore + 500_000m, await VoluntaryIncomeTodayAsync(bqt));

        await using var scope = factory.Services.CreateAsyncScope();
        var logs = await scope.ServiceProvider.GetRequiredService<AppDbContext>().AuditLogs
            .Where(l => l.Action == AuditAction.RecordContribution && l.Target == first.Contribution.Id.ToString())
            .CountAsync();
        Assert.Equal(1, logs);
    }

    [SkippableFact]
    public async Task InvalidInput_IsRejected_AndRolesAreEnforced()
    {
        SkipIfNoDatabase();
        var roles = await ServicesTestSupport.SeedRolesAsync(_accounts, "dg");
        var bqt = await LoginAsync(roles.Bqt, UserRole.BQT);
        var accountant = await LoginAsync(roles.Accountant, UserRole.KE_TOAN);
        var resident = await LoginAsync(roles.Resident, UserRole.CU_DAN);
        var householdId = await CreateHouseholdAsync(await factory.CreateSignedInAdminClientAsync());

        // Chỉ BQT tạo đợt; Cư dân không xem được
        Assert.Equal(HttpStatusCode.Forbidden, (await CreateCampaignAsync(accountant, _tag + " Kế toán tạo")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await resident.GetAsync("/api/dong-gop")).StatusCode);

        // AC-009: dữ liệu sai thì từ chối, không lưu
        var badDates = await ReadAsync<ApiError>(
            await CreateCampaignAsync(bqt, _tag + " Sai ngày", start: VietnamToday.AddDays(5), end: VietnamToday.AddDays(1)),
            HttpStatusCode.BadRequest);
        Assert.Equal("Ngày kết thúc không được trước ngày bắt đầu.", badDates.Message);

        var campaign = await ReadAsync<ContributionCampaignResponse>(
            await CreateCampaignAsync(bqt, _tag + " Quỹ khuyến học"), HttpStatusCode.Created);
        var duplicate = await ReadAsync<ApiError>(
            await CreateCampaignAsync(bqt, (_tag + " QUỸ KHUYẾN HỌC").ToUpperInvariant()), HttpStatusCode.Conflict);
        Assert.Contains("Đã có đợt đóng góp tên", duplicate.Message);

        // Ghi tay phải có ảnh minh chứng; chuyển khoản phải có mã giao dịch
        var noProof = await ReadAsync<ApiError>(
            await RecordAsync(accountant, campaign.Id, householdId, 100_000m, PaymentMethod.TienMat, includeProof: false),
            HttpStatusCode.BadRequest);
        Assert.Equal("Vui lòng đính kèm ảnh minh chứng khi ghi nhận đóng góp.", noProof.Message);
        var noReference = await ReadAsync<ApiError>(
            await RecordAsync(accountant, campaign.Id, householdId, 100_000m, PaymentMethod.ChuyenKhoan),
            HttpStatusCode.BadRequest);
        Assert.Equal("Chuyển khoản phải có mã giao dịch hoặc nội dung chuyển khoản để đối chiếu.", noReference.Message);
        Assert.Equal(HttpStatusCode.NotFound,
            (await RecordAsync(accountant, 999_999_999, householdId, 100_000m, PaymentMethod.TienMat)).StatusCode);

        var detail = await ReadAsync<ContributionCampaignDetailResponse>(
            await accountant.GetAsync($"/api/dong-gop/{campaign.Id}"), HttpStatusCode.OK);
        Assert.Empty(detail.Contributions);
        Assert.Equal(1, await CountAsync(db => db.ContributionCampaigns.CountAsync(c => c.Name.StartsWith(_tag))));
    }

    // ===== Hỗ trợ =====

    private static void SkipIfNoDatabase() =>
        Skip.If(BlueMoonAppFactory.ConnectionString is null, BlueMoonAppFactory.SkipReason);

    private Task<HttpClient> LoginAsync(AppUserEntity user, UserRole role) =>
        ServicesTestSupport.LoginAsync(factory, user, role, TestAccounts.Password);

    private async Task<int> CountAsync(Func<AppDbContext, Task<int>> count)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        return await count(scope.ServiceProvider.GetRequiredService<AppDbContext>());
    }

    private static Task<HttpResponseMessage> CreateCampaignAsync(HttpClient client, string name,
        DateOnly? start = null, DateOnly? end = null, decimal? target = null) =>
        client.PostAsJsonAsync("/api/dong-gop", new CreateContributionCampaignRequest
        {
            Name = name,
            Description = "Đợt test",
            StartDate = start ?? VietnamToday.AddDays(-1),
            EndDate = end ?? VietnamToday.AddDays(7),
            TargetAmount = target
        }, Json);

    private static Task<HttpResponseMessage> RecordAsync(HttpClient client, int campaignId, int householdId,
        decimal amount, PaymentMethod method, string? reference = null, bool includeProof = true)
    {
        var form = new MultipartFormDataContent
        {
            { new StringContent(householdId.ToString(CultureInfo.InvariantCulture)), "householdId" },
            { new StringContent(amount.ToString(CultureInfo.InvariantCulture)), "amount" },
            { new StringContent(DateTimeOffset.Now.AddMinutes(-10).ToString("O", CultureInfo.InvariantCulture)), "contributedAt" },
            { new StringContent(method.ToString()), "method" },
            { new StringContent(reference ?? string.Empty), "reference" },
            { new StringContent("Người đóng góp test"), "contributorName" },
            { new StringContent(string.Empty), "note" }
        };
        if (includeProof)
        {
            var proof = new ByteArrayContent(PaymentApiTestHelpers.ProofBytes);
            proof.Headers.ContentType = new MediaTypeHeaderValue("image/png");
            form.Add(proof, "proofImage", "minh-chung.png");
        }
        return client.PostAsync($"/api/dong-gop/{campaignId}/ghi-nhan", form);
    }

    /// <summary>Tổng cột Khoản tự nguyện của báo cáo thu chi hôm nay.</summary>
    private static async Task<decimal> VoluntaryIncomeTodayAsync(HttpClient client)
    {
        var today = VietnamToday.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        var report = await ReadAsync<IncomeReportResult>(
            await client.GetAsync($"/api/bao-cao/thu-chi?ky=Thang&from={today}&to={today}&page=1&pageSize=5"),
            HttpStatusCode.OK);
        return report.Rows.Items.Sum(r => r.ByFeeType[nameof(FeeType.TuNguyen)]);
    }

    private async Task<int> CreateHouseholdAsync(HttpClient admin)
    {
        var buildingId = await TestBuilding.IdAsync(admin, "Tòa test đóng góp");
        var apartment = await ReadAsync<ApartmentProfileResponse>(await admin.PostAsJsonAsync("/api/can-ho", new CreateApartmentRequest
        {
            Code = _tag + "-A",
            BuildingId = buildingId,
            Type = ApartmentType.CanHo,
            Floor = 3,
            Area = 60m,
            BedroomCount = 2,
            Status = ApartmentStatus.DangChoThue
        }, Json), HttpStatusCode.Created);

        var household = await ReadAsync<HouseholdProfileResponse>(await admin.PostAsJsonAsync(
            $"/api/ho-gia-dinh/can-ho/{apartment.Id}", new CreateHouseholdRequest
            {
                HouseholdNumber = _tag + "-A",
                HouseNumber = _tag + "-A",
                RegisteredAt = new DateTimeOffset(2024, 1, 2, 0, 0, 0, TimeSpan.Zero),
                Residents = [new ResidentProfileRequest
                {
                    FullName = "Trần Văn Góp",
                    DateOfBirth = new DateTimeOffset(1980, 5, 6, 0, 0, 0, TimeSpan.Zero),
                    Gender = "Nam",
                    Relationship = ResidentRelationship.ChuHo
                }]
            }, Json), HttpStatusCode.Created);
        return household.Id;
    }

    private static async Task<T> ReadAsync<T>(HttpResponseMessage response, HttpStatusCode expected)
    {
        var body = await response.Content.ReadAsStringAsync();
        Assert.True(response.StatusCode == expected,
            $"{response.RequestMessage?.Method} {response.RequestMessage?.RequestUri} trả {(int)response.StatusCode}: {body}");
        return JsonSerializer.Deserialize<T>(body, Json)!;
    }
}

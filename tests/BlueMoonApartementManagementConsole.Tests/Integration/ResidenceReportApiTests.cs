using System.Globalization;
using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using BlueMoonApartementManagementConsole.Data;
using BlueMoonApartementManagementConsole.Models.DTOs;
using BlueMoonApartementManagementConsole.Models.Entities;
using BlueMoonApartementManagementConsole.Tests.Integration.Acceptance;
using ClosedXML.Excel;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace BlueMoonApartementManagementConsole.Tests.Integration;

/// <summary>
/// Test tích hợp báo cáo cư trú (PBI-025, gộp PBI-045, AC-025) trên PostgreSQL thật: BQT xem thống kê biến động theo
/// ngày/tuần/tháng, file Excel và PDF có nhật ký, số CCCD bị che; Kế toán và Cư dân không xem được.
/// Biến động ghi vào tháng 3/2003 để không lẫn với biến động của test khác (ghi ở ngày hiện tại).
/// Dữ liệu giả có tiền tố riêng, xóa khi test xong. Cần BLUEMOON_TEST_CONNECTION, nếu không các test bị skip.
/// </summary>
[Collection(SequentialDatabaseCollection.Name)]
[Trait("PBI", "PBI-025")]
public class ResidenceReportApiTests(BlueMoonAppFactory factory) : IClassFixture<BlueMoonAppFactory>, IAsyncLifetime
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter() }
    };

    private static readonly DateOnly Monday = new(2003, 3, 10);

    private readonly TestAccounts _accounts = new(factory);
    private readonly string _prefix = "CT" + Guid.NewGuid().ToString("N")[..8].ToUpperInvariant() + "-";

    public Task InitializeAsync() => Task.CompletedTask;

    public async Task DisposeAsync()
    {
        if (BlueMoonAppFactory.ConnectionString is null) return;

        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            await db.ResidentChanges.Where(c => c.Resident.Household.Apartment.Code.StartsWith(_prefix)).ExecuteDeleteAsync();
            await db.Apartments.Where(a => a.Code.StartsWith(_prefix)).ExecuteDeleteAsync();
        }
        await _accounts.CleanupAsync();
    }

    // ===== Test =====

    [SkippableFact]
    public async Task Admin_SeesChangesOfTheDayWeekOrMonth_WithMaskedCccd_AndTheCurrentSnapshot()
    {
        SkipIfNoDatabase();
        var admin = await factory.CreateSignedInAdminClientAsync();
        var before = await GetReportAsync(admin, "Tuan", Monday.AddDays(2));

        var (household, headCccd) = await CreateHouseholdAsync(admin, "A");
        var headId = Assert.Single(household.Residents).Id;
        var newcomerCccd = NewCccd();
        var arrived = await RecordAsync(admin, household.Id, new RecordResidentChangeRequest
        {
            Type = ResidentChangeType.ChuyenDen,
            NewResident = Resident("Trần Thị Mới", newcomerCccd),
            FromDate = Monday,
            Place = "Hải Phòng"
        });
        var newcomerId = arrived.Residents.Single(r => r.Id != headId).Id;
        await RecordAsync(admin, household.Id, new RecordResidentChangeRequest
        {
            Type = ResidentChangeType.TamVang, ResidentId = headId,
            FromDate = Monday.AddDays(2), ToDate = Monday.AddDays(33), Place = "Nam Định"
        });
        await RecordAsync(admin, household.Id, new RecordResidentChangeRequest
        {
            Type = ResidentChangeType.ChuyenDi, ResidentId = newcomerId, FromDate = Monday.AddDays(6), Place = "Đà Nẵng"
        });
        // Thứ Hai tuần sau: ngoài tuần đang xem
        await RecordAsync(admin, household.Id, new RecordResidentChangeRequest
        {
            Type = ResidentChangeType.TroVe, ResidentId = headId, FromDate = Monday.AddDays(7)
        });

        var week = await GetReportAsync(admin, "Tuan", Monday.AddDays(2));
        Assert.Equal((Monday, Monday.AddDays(6)), (week.From, week.To));
        Assert.Equal("Tuần 10/03/2003 – 16/03/2003", week.RangeLabel);

        var mine = Mine(week);
        Assert.Equal([ResidentChangeType.ChuyenDen, ResidentChangeType.TamVang, ResidentChangeType.ChuyenDi], mine.Select(r => r.Type));
        Assert.Equal("Trần Thị Mới", mine[0].FullName);
        Assert.Equal("Hải Phòng", mine[0].Place); // nơi đi/đến được giải mã
        Assert.Equal("********" + headCccd[^4..], mine[1].IdentityNumber);
        Assert.Equal(Monday.AddDays(33), mine[1].ToDate);
        Assert.Equal("Đà Nẵng", mine[2].Place);
        Assert.DoesNotContain(week.Changes, r => r.IdentityNumber.Contains(headCccd) || r.IdentityNumber.Contains(newcomerCccd));

        Assert.Equal(1, CountDelta(before, week, ResidentChangeType.ChuyenDen));
        Assert.Equal(1, CountDelta(before, week, ResidentChangeType.TamVang));
        Assert.Equal(1, CountDelta(before, week, ResidentChangeType.ChuyenDi));
        Assert.Equal(0, CountDelta(before, week, ResidentChangeType.TroVe));
        Assert.Equal(week.ChangeCounts.Sum(c => c.Count), week.TotalChanges);

        // Hiện trạng lúc lập: chủ hộ đã trở về thường trú, người mới đã chuyển đi nên không tính
        Assert.Equal(before.Snapshot with
        {
            Households = before.Snapshot.Households + 1,
            ThuongTru = before.Snapshot.ThuongTru + 1,
            Total = before.Snapshot.Total + 1
        }, week.Snapshot);

        var day = await GetReportAsync(admin, "Ngay", Monday.AddDays(7));
        Assert.Equal(ResidentChangeType.TroVe, Assert.Single(Mine(day)).Type);

        var month = await GetReportAsync(admin, "Thang", Monday);
        Assert.Equal((new DateOnly(2003, 3, 1), new DateOnly(2003, 3, 31)), (month.From, month.To));
        Assert.Equal(4, Mine(month).Count);
    }

    [SkippableFact]
    public async Task ExcelAndPdf_MatchTheReport_MaskCccd_AndAreAudited()
    {
        SkipIfNoDatabase();
        var admin = await factory.CreateSignedInAdminClientAsync();
        var (household, _) = await CreateHouseholdAsync(admin, "B");
        var newcomerCccd = NewCccd();
        await RecordAsync(admin, household.Id, new RecordResidentChangeRequest
        {
            Type = ResidentChangeType.TamTru,
            NewResident = Resident("Phạm Thị Tạm Trú", newcomerCccd),
            FromDate = Monday.AddDays(1), ToDate = Monday.AddDays(90), Place = "Thái Bình"
        });
        var lastLogId = await _accounts.LastLogIdAsync();
        var query = $"ky=Tuan&moc={Monday.AddDays(1):yyyy-MM-dd}";

        var excel = await admin.GetAsync($"/api/bao-cao/cu-tru/excel?{query}");
        var excelBytes = await excel.Content.ReadAsByteArrayAsync();
        Assert.True(excel.StatusCode == HttpStatusCode.OK, Encoding.UTF8.GetString(excelBytes));
        Assert.Equal("application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", excel.Content.Headers.ContentType?.MediaType);
        Assert.Equal("bao-cao-cu-tru-tuan-20030310-20030316.xlsx", excel.Content.Headers.ContentDisposition?.FileName?.Trim('"'));
        Assert.Contains("no-store", excel.Headers.CacheControl?.ToString());

        using (var workbook = new XLWorkbook(new MemoryStream(excelBytes)))
        {
            var list = workbook.Worksheet("Danh sach bien dong");
            var row = list.RowsUsed().Single(r => r.Cell(8).GetString() == _prefix + "B");
            Assert.Equal("Đăng ký tạm trú", row.Cell(3).GetString());
            Assert.Equal("Phạm Thị Tạm Trú", row.Cell(4).GetString());
            Assert.Equal("********" + newcomerCccd[^4..], row.Cell(7).GetString());
            Assert.Equal("Thái Bình", row.Cell(10).GetString());
            Assert.DoesNotContain(list.CellsUsed(), c => c.GetString().Contains(newcomerCccd));
        }

        var pdf = await admin.GetAsync($"/api/bao-cao/cu-tru/pdf?{query}");
        var pdfBytes = await pdf.Content.ReadAsByteArrayAsync();
        Assert.True(pdf.StatusCode == HttpStatusCode.OK, Encoding.UTF8.GetString(pdfBytes));
        Assert.Equal("application/pdf", pdf.Content.Headers.ContentType?.MediaType);
        Assert.Equal("bao-cao-cu-tru-tuan-20030310-20030316.pdf", pdf.Content.Headers.ContentDisposition?.FileName?.Trim('"'));
        Assert.Contains("no-store", pdf.Headers.CacheControl?.ToString());
        Assert.Equal("%PDF-", Encoding.ASCII.GetString(pdfBytes, 0, 5));

        // Xem trên trang không ghi nhật ký, mỗi lần xuất file thì ghi một dòng
        await GetReportAsync(admin, "Tuan", Monday.AddDays(1));
        var logs = (await _accounts.LogsAfterAsync(lastLogId)).Where(l => l.Target == "ResidenceReport").ToList();
        Assert.Equal(2, logs.Count);
        Assert.All(logs, l => Assert.Equal(AuditAction.ExportReport, l.Action));
        Assert.All(logs, l => Assert.Equal("admin", l.Username));
        Assert.Contains(logs, l => l.Detail!.StartsWith("Xuất báo cáo cư trú (Excel) Tuần 10/03/2003 – 16/03/2003"));
        Assert.Contains(logs, l => l.Detail!.StartsWith("Xuất báo cáo cư trú (PDF) Tuần 10/03/2003 – 16/03/2003"));
        Assert.DoesNotContain(logs, l => l.Detail!.Contains("Phạm Thị") || l.Detail.Contains(newcomerCccd[^4..]));
    }

    [SkippableFact]
    public async Task OnlyBoardMembers_CanViewOrExport_AndInvalidRangesAreRejected()
    {
        SkipIfNoDatabase();
        var roles = await ServicesTestSupport.SeedRolesAsync(_accounts, "ct");
        var board = await LoginAsync(roles.Bqt, UserRole.BQT);
        var accountant = await LoginAsync(roles.Accountant, UserRole.KE_TOAN);
        var resident = await LoginAsync(roles.Resident, UserRole.CU_DAN);
        var query = $"ky=Ngay&moc={Monday:yyyy-MM-dd}";

        Assert.Equal(HttpStatusCode.OK, (await board.GetAsync($"/api/bao-cao/cu-tru?{query}")).StatusCode);
        foreach (var client in new[] { accountant, resident })
        {
            foreach (var path in new[] { "", "/excel", "/pdf" })
                Assert.Equal(HttpStatusCode.Forbidden, (await client.GetAsync($"/api/bao-cao/cu-tru{path}?{query}")).StatusCode);
        }

        var tomorrow = DateOnly.FromDateTime(DateTime.UtcNow.AddHours(7)).AddDays(1);
        var future = await ReadAsync<ApiError>(
            await board.GetAsync($"/api/bao-cao/cu-tru/pdf?ky=Ngay&moc={tomorrow:yyyy-MM-dd}"), HttpStatusCode.BadRequest);
        Assert.Equal("Mốc thời gian không được sau ngày hôm nay.", future.Message);

        // Loại kỳ ngoài enum bị model binding chặn trước khi vào service
        Assert.Equal(HttpStatusCode.BadRequest, (await board.GetAsync($"/api/bao-cao/cu-tru?ky=7&moc={Monday:yyyy-MM-dd}")).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await board.GetAsync("/api/bao-cao/cu-tru?ky=Nam")).StatusCode);
    }

    // ===== Hỗ trợ =====

    private static void SkipIfNoDatabase() =>
        Skip.If(BlueMoonAppFactory.ConnectionString is null, BlueMoonAppFactory.SkipReason);

    private Task<HttpClient> LoginAsync(AppUserEntity user, UserRole role) =>
        ServicesTestSupport.LoginAsync(factory, user, role, TestAccounts.Password);

    private List<ResidenceChangeRow> Mine(ResidenceReportResponse report) =>
        report.Changes.Where(r => r.ApartmentCode.StartsWith(_prefix)).ToList();

    private static int CountDelta(ResidenceReportResponse before, ResidenceReportResponse after, ResidentChangeType type) =>
        after.ChangeCounts.Single(c => c.Type == type).Count - before.ChangeCounts.Single(c => c.Type == type).Count;

    private static async Task<ResidenceReportResponse> GetReportAsync(HttpClient client, string ky, DateOnly moc) =>
        await ReadAsync<ResidenceReportResponse>(
            await client.GetAsync($"/api/bao-cao/cu-tru?ky={ky}&moc={moc:yyyy-MM-dd}"), HttpStatusCode.OK);

    private static async Task<HouseholdResidencyResponse> RecordAsync(HttpClient admin, int householdId, RecordResidentChangeRequest request) =>
        await ReadAsync<HouseholdResidencyResponse>(
            await admin.PostAsJsonAsync($"/api/ho-gia-dinh/{householdId}/bien-dong", request, Json), HttpStatusCode.Created);

    private static async Task<T> ReadAsync<T>(HttpResponseMessage response, HttpStatusCode expected)
    {
        var body = await response.Content.ReadAsStringAsync();
        Assert.True(response.StatusCode == expected,
            $"{response.RequestMessage?.Method} {response.RequestMessage?.RequestUri} trả {(int)response.StatusCode}: {body}");
        return JsonSerializer.Deserialize<T>(body, Json)!;
    }

    /// <summary>Số CCCD giả 12 chữ số, mỗi lần một số khác để không đụng dữ liệu của lần chạy trước.</summary>
    private static string NewCccd() =>
        "0" + Random.Shared.NextInt64(10_000_000_000, 99_999_999_999).ToString(CultureInfo.InvariantCulture);

    private static ResidentProfileRequest Resident(string name, string cccd) => new()
    {
        FullName = name,
        DateOfBirth = new DateTimeOffset(1990, 5, 17, 0, 0, 0, TimeSpan.Zero),
        Gender = "Nữ",
        IdentityNumber = cccd
    };

    private async Task<(HouseholdProfileResponse Household, string HeadCccd)> CreateHouseholdAsync(HttpClient admin, string suffix)
    {
        var buildingId = await TestBuilding.IdAsync(admin, "Tòa test báo cáo cư trú");
        var apartment = await ReadAsync<ApartmentProfileResponse>(await admin.PostAsJsonAsync("/api/can-ho", new CreateApartmentRequest
        {
            Code = _prefix + suffix,
            BuildingId = buildingId,
            Type = ApartmentType.CanHo,
            Floor = 4,
            Area = 70m,
            BedroomCount = 2,
            Status = ApartmentStatus.DangChoThue
        }, Json), HttpStatusCode.Created);

        var headCccd = NewCccd();
        var household = await ReadAsync<HouseholdProfileResponse>(await admin.PostAsJsonAsync(
            $"/api/ho-gia-dinh/can-ho/{apartment.Id}", new CreateHouseholdRequest
            {
                HouseholdNumber = _prefix + suffix,
                HouseNumber = "P" + suffix,
                RegisteredAt = new DateTimeOffset(2002, 1, 2, 0, 0, 0, TimeSpan.Zero),
                Residents = [Resident("Nguyễn Văn Chủ Hộ", headCccd) with { Relationship = ResidentRelationship.ChuHo }]
            }, Json), HttpStatusCode.Created);

        return (household, headCccd);
    }
}

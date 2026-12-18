using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using BlueMoonApartementManagementConsole.Data;
using BlueMoonApartementManagementConsole.Models.DTOs;
using BlueMoonApartementManagementConsole.Models.Entities;
using BlueMoonApartementManagementConsole.Tests.Integration.Acceptance;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace BlueMoonApartementManagementConsole.Tests.Integration;

/// <summary>
/// Chỉ số công tơ điện, nước theo hộ và tháng tiêu thụ trên app và PostgreSQL thật (PBI-040; AC-010, AC-011, AC-012, AC-013;
/// G6-3, G6-4, G6-15): chỉ số cũ lấy từ lịch sử, nhập cả lô hoặc không lưu gì, các ca từ chối, sửa chỉ số mới nhất,
/// khóa khi tháng đã vào kỳ thu hộ, phân quyền Kế toán, cổng cờ ServicesV2, ràng buộc DB.
/// Tháng tiêu thụ của test nằm ở năm 2021 (và tháng 12/2020), kỳ thu dựng thẳng trong DB; mọi dữ liệu có tiền tố riêng và bị xóa khi xong.
/// Cần PostgreSQL: đặt BLUEMOON_TEST_CONNECTION, nếu không các test sẽ bị skip.
/// </summary>
[Collection(SequentialDatabaseCollection.Name)]
[Trait("PBI", "PBI-040")]
public class UtilityUsageApiTests(BlueMoonAppFactory factory) : IClassFixture<BlueMoonAppFactory>, IAsyncLifetime
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter() }
    };

    private static DateOnly Today => DateOnly.FromDateTime(DateTime.Now);

    private readonly TestAccounts _accounts = new(factory);
    private readonly string _tag = "UR" + Guid.NewGuid().ToString("N")[..6].ToUpperInvariant();
    private readonly List<int> _periodIds = [];

    public Task InitializeAsync() => Task.CompletedTask;

    public async Task DisposeAsync()
    {
        if (BlueMoonAppFactory.ConnectionString is null) return;

        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            // Kỳ thu giữ khóa tới khoản thu và hộ; chỉ số giữ khóa tới hộ, nhà cung cấp, người nhập
            await db.BillingPeriods.Where(p => _periodIds.Contains(p.Id)).ExecuteDeleteAsync();
            await db.UtilityUsages.Where(u => u.ServiceProvider.Name.StartsWith(_tag)).ExecuteDeleteAsync();
            await db.FeeRates.Where(r => r.FeeItem.Code.StartsWith(_tag)).ExecuteDeleteAsync();
            await db.FeeItems.Where(f => f.Code.StartsWith(_tag)).ExecuteDeleteAsync();
            await db.ServiceProviders.Where(p => p.Name.StartsWith(_tag)).ExecuteDeleteAsync();
            await db.Apartments.Where(a => a.Code.StartsWith(_tag)).ExecuteDeleteAsync();
        }
        await _accounts.CleanupAsync();
    }

    // ===== Chỉ số cũ lấy từ lịch sử =====

    [Trait("Acceptance", "V2")]
    [Trait("Acceptance", "V11")]
    [SkippableFact]
    public async Task FirstReadingNeedsThePreviousOne_ThenTheNextMonthTakesItFromHistory_AndAudits()
    {
        SkipIfNoDatabase();
        var s = await StartAsync();
        var provider = await CreateProviderAsync(s.Bqt, "A", "Dien", "kWh");
        var a = await NewHouseholdAsync("-A");
        var mark = await _accounts.LastLogIdAsync();

        // Lần đầu của hộ: bắt buộc nhập chỉ số cũ
        var missing = await PostAsync(s.Accountant, provider.Id, 2021, 1, Row(a.HouseholdId, null, 130m));
        Assert.Contains("hãy nhập chỉ số cũ", await ErrorAsync(missing, HttpStatusCode.BadRequest));
        Assert.Equal(0, await UsageCountAsync());

        var january = Assert.Single(await ReadAsync<List<UtilityUsageResponse>>(
            await PostAsync(s.Accountant, provider.Id, 2021, 1, Row(a.HouseholdId, 100m, 130m))));
        Assert.Equal((a.HouseholdId, a.Code, provider.Id, 100m, 130m, 30m),
            (january.HouseholdId, january.ApartmentCode, january.ProviderId, january.PreviousReading, january.CurrentReading, january.Consumption));

        // Từ lần hai: server lấy chỉ số mới của tháng trước, không cần gửi chỉ số cũ
        var february = Assert.Single(await ReadAsync<List<UtilityUsageResponse>>(
            await PostAsync(s.Accountant, provider.Id, 2021, 2, Row(a.HouseholdId, null, 160.5m))));
        Assert.Equal((130m, 160.5m, 30.5m), (february.PreviousReading, february.CurrentReading, february.Consumption));
        var stored = await UsageAsync(a.HouseholdId, 2021, 2);
        Assert.Equal((130m, 160.5m, s.Roles.Accountant.Id), (stored.PreviousReading, stored.CurrentReading, stored.RecordedById));

        // Tháng bỏ trống ở giữa vẫn nối được: chỉ số cũ lấy từ tháng gần nhất đã nhập
        var april = Assert.Single(await ReadAsync<List<UtilityUsageResponse>>(
            await PostAsync(s.Accountant, provider.Id, 2021, 4, Row(a.HouseholdId, 160.5m, 170m))));
        Assert.Equal(9.5m, april.Consumption);

        var march = await ReadAsync<UtilityReadingsResponse>(await s.Accountant.GetAsync(ReadingsUrl(provider.Id, 2021, 3)));
        var marchRow = Assert.Single(Mine(march), r => r.HouseholdId == a.HouseholdId);
        Assert.Equal((UtilityReadingStatus.ChuaNhap, false), (marchRow.Status, marchRow.CanChange));
        Assert.Contains("tháng sau", marchRow.Reason);
        var may = await ReadAsync<UtilityReadingsResponse>(await s.Accountant.GetAsync(ReadingsUrl(provider.Id, 2021, 5)));
        var mayRow = Assert.Single(Mine(may));
        Assert.Equal(((decimal?)170m, true, UtilityReadingStatus.ChuaNhap, true, (string?)null),
            (mayRow.PreviousReading, mayRow.PreviousFromHistory, mayRow.Status, mayRow.CanChange, mayRow.Reason));

        // Nhật ký chỉ ghi nhà cung cấp, tháng và số hộ: không có chỉ số, không có mã căn
        var logs = (await _accounts.LogsAfterAsync(mark)).Where(l => l.Action == AuditAction.RecordUtilityUsage).ToList();
        Assert.All(logs, l => Assert.Equal(provider.Id.ToString(), l.Target));
        Assert.Equal(
            new[] { "01/2021", "02/2021", "04/2021" }.Select(month => $"Ghi nhận chỉ số điện của {provider.Name} tháng {month}: 1 hộ"),
            logs.Select(l => l.Detail));
    }

    [Trait("Acceptance", "V5")]
    [SkippableFact]
    public async Task ThePreviousReadingMustMatchTheHistory_WhenTheHouseholdAlreadyHasOne()
    {
        SkipIfNoDatabase();
        var s = await StartAsync();
        var provider = await CreateProviderAsync(s.Bqt, "A", "Nuoc", "m³");
        var a = await NewHouseholdAsync("-A");
        await ReadAsync<List<UtilityUsageResponse>>(await PostAsync(s.Accountant, provider.Id, 2021, 1, Row(a.HouseholdId, 10m, 25m)));

        var wrong = await PostAsync(s.Accountant, provider.Id, 2021, 2, Row(a.HouseholdId, 20m, 40m));
        var message = await ErrorAsync(wrong, HttpStatusCode.BadRequest);
        Assert.Contains("01/2021", message);
        Assert.Contains("25", message);
        Assert.Equal(1, await UsageCountAsync());

        // Gửi đúng số của lịch sử thì được
        var same = await ReadAsync<List<UtilityUsageResponse>>(await PostAsync(s.Accountant, provider.Id, 2021, 2, Row(a.HouseholdId, 25m, 40m)));
        Assert.Equal(15m, Assert.Single(same).Consumption);
    }

    // ===== Từ chối (AC-011, AC-012) =====

    [Trait("Acceptance", "V5")]
    [SkippableFact]
    public async Task InvalidRequests_AreRejected_AndNothingIsStored()
    {
        SkipIfNoDatabase();
        var s = await StartAsync();
        var electricity = await CreateProviderAsync(s.Bqt, "A", "Dien", "kWh");
        var internet = await CreateProviderAsync(s.Bqt, "I", "Internet", "gói");
        var a = await NewHouseholdAsync("-A");
        var p = electricity.Id;
        var ok = Row(a.HouseholdId, 10m, 20m);
        var next = DateTime.Now.AddMonths(1);

        var cases = new (string Case, object Body, HttpStatusCode Status)[]
        {
            ("thiếu nhà cung cấp", new { year = 2021, month = 1, readings = new[] { ok } }, HttpStatusCode.BadRequest),
            ("thiếu năm", new { providerId = p, month = 1, readings = new[] { ok } }, HttpStatusCode.BadRequest),
            ("thiếu tháng", new { providerId = p, year = 2021, readings = new[] { ok } }, HttpStatusCode.BadRequest),
            ("thiếu danh sách", new { providerId = p, year = 2021, month = 1 }, HttpStatusCode.BadRequest),
            ("danh sách rỗng", Body(p, 2021, 1), HttpStatusCode.BadRequest),
            ("tháng 13", Body(p, 2021, 13, ok), HttpStatusCode.BadRequest),
            ("năm 1999", Body(p, 1999, 1, ok), HttpStatusCode.BadRequest),
            ("tháng chưa đến", Body(p, next.Year, next.Month, ok), HttpStatusCode.BadRequest),
            ("quá 500 hộ", Body(p, 2021, 1, Enumerable.Repeat(ok, 501).ToArray()), HttpStatusCode.BadRequest),
            ("thiếu hộ", Body(p, 2021, 1, Row(null, 10m, 20m)), HttpStatusCode.BadRequest),
            ("hộ không tồn tại", Body(p, 2021, 1, Row(999_999, 10m, 20m)), HttpStatusCode.BadRequest),
            ("thiếu chỉ số mới", Body(p, 2021, 1, Row(a.HouseholdId, 10m, null)), HttpStatusCode.BadRequest),
            ("chỉ số mới âm", Body(p, 2021, 1, Row(a.HouseholdId, 0m, -1m)), HttpStatusCode.BadRequest),
            ("chỉ số cũ âm", Body(p, 2021, 1, Row(a.HouseholdId, -5m, 10m)), HttpStatusCode.BadRequest),
            ("ba chữ số thập phân", Body(p, 2021, 1, Row(a.HouseholdId, 10m, 20.123m)), HttpStatusCode.BadRequest),
            ("chỉ số quá lớn", Body(p, 2021, 1, Row(a.HouseholdId, 10m, 100_000_000m)), HttpStatusCode.BadRequest),
            ("mới nhỏ hơn cũ", Body(p, 2021, 1, Row(a.HouseholdId, 50m, 49.99m)), HttpStatusCode.BadRequest),
            ("trùng hộ trong lô", Body(p, 2021, 1, ok, ok), HttpStatusCode.BadRequest),
            ("nhà cung cấp internet", Body(internet.Id, 2021, 1, ok), HttpStatusCode.BadRequest),
            ("nhà cung cấp không tồn tại", Body(999_999, 2021, 1, ok), HttpStatusCode.NotFound)
        };
        foreach (var (label, body, status) in cases)
        {
            var response = await s.Accountant.PostAsJsonAsync("/api/dien-nuoc/chi-so", body, Json);
            Assert.True(response.StatusCode == status, $"{label}: {(int)response.StatusCode} {await response.Content.ReadAsStringAsync()}");
        }
        Assert.Equal(0, await UsageCountAsync());

        Assert.Contains("gói cố định", await ErrorAsync(
            await s.Accountant.GetAsync(ReadingsUrl(internet.Id, 2021, 1)), HttpStatusCode.BadRequest));
        Assert.Equal(HttpStatusCode.NotFound, (await s.Accountant.GetAsync(ReadingsUrl(999_999, 2021, 1))).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await s.Accountant.GetAsync("/api/dien-nuoc/chi-so")).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await s.Accountant.GetAsync(ReadingsUrl(electricity.Id, 2021, 13))).StatusCode);
    }

    [Trait("Acceptance", "V5")]
    [SkippableFact]
    public async Task ABatch_IsAllOrNothing_AndNamesEveryBadApartment()
    {
        SkipIfNoDatabase();
        var s = await StartAsync();
        var provider = await CreateProviderAsync(s.Bqt, "A", "Dien", "kWh");
        var a = await NewHouseholdAsync("-A");
        var b = await NewHouseholdAsync("-B");
        var c = await NewHouseholdAsync("-C");

        var response = await PostAsync(s.Accountant, provider.Id, 2021, 1,
            Row(a.HouseholdId, 10m, 20m), Row(b.HouseholdId, 50m, 40m), Row(c.HouseholdId, 5m, null));

        var message = await ErrorAsync(response, HttpStatusCode.BadRequest);
        Assert.Contains(b.Code, message);
        Assert.Contains(c.Code, message);
        Assert.DoesNotContain(a.Code, message);
        Assert.Contains("Chưa lưu dòng nào", message);
        Assert.Equal(0, await UsageCountAsync());

        var saved = await ReadAsync<List<UtilityUsageResponse>>(await PostAsync(s.Accountant, provider.Id, 2021, 1,
            Row(a.HouseholdId, 10m, 20m), Row(b.HouseholdId, 50m, 60m), Row(c.HouseholdId, 5m, 5m)));
        Assert.Equal(3, saved.Count);
        Assert.Equal(3, await UsageCountAsync());
        Assert.Equal(0m, saved.Single(u => u.HouseholdId == c.HouseholdId).Consumption);
    }

    [Trait("Acceptance", "V5")]
    [SkippableFact]
    public async Task ANewReadingForAMonthThatAlreadyHasOne_IsConflict_AndNothingChanges()
    {
        SkipIfNoDatabase();
        var s = await StartAsync();
        var provider = await CreateProviderAsync(s.Bqt, "A", "Dien", "kWh");
        var a = await NewHouseholdAsync("-A");
        var b = await NewHouseholdAsync("-B");
        await ReadAsync<List<UtilityUsageResponse>>(await PostAsync(s.Accountant, provider.Id, 2021, 1, Row(a.HouseholdId, 10m, 20m)));

        // Lô có một hộ đã nhập và một hộ mới: không hộ nào được lưu
        var response = await PostAsync(s.Accountant, provider.Id, 2021, 1,
            Row(a.HouseholdId, 10m, 99m), Row(b.HouseholdId, 5m, 15m));

        var message = await ErrorAsync(response, HttpStatusCode.Conflict);
        Assert.Contains(a.Code, message);
        Assert.Contains("đã có chỉ số tháng 01/2021", message);
        Assert.Equal(1, await UsageCountAsync());
        Assert.Equal(20m, (await UsageAsync(a.HouseholdId, 2021, 1)).CurrentReading);
    }

    [Trait("Acceptance", "V5")]
    [SkippableFact]
    public async Task ABackfillIsRejected_WhenTheHouseholdAlreadyHasALaterMonth()
    {
        SkipIfNoDatabase();
        var s = await StartAsync();
        var provider = await CreateProviderAsync(s.Bqt, "A", "Dien", "kWh");
        var a = await NewHouseholdAsync("-A");
        var b = await NewHouseholdAsync("-B");
        await ReadAsync<List<UtilityUsageResponse>>(await PostAsync(s.Accountant, provider.Id, 2021, 2, Row(a.HouseholdId, 100m, 130m)));

        var response = await PostAsync(s.Accountant, provider.Id, 2021, 1, Row(a.HouseholdId, 90m, 100m), Row(b.HouseholdId, 1m, 5m));

        Assert.Contains("tháng sau", await ErrorAsync(response, HttpStatusCode.BadRequest));
        Assert.Equal(1, await UsageCountAsync());
        // Hộ chưa có tháng nào sau thì nhập bù tháng này bình thường
        await ReadAsync<List<UtilityUsageResponse>>(await PostAsync(s.Accountant, provider.Id, 2021, 1, Row(b.HouseholdId, 1m, 5m)));
        Assert.Equal(2, await UsageCountAsync());
    }

    // ===== Sửa chỉ số =====

    [Trait("Acceptance", "V5")]
    [Trait("Acceptance", "V11")]
    [SkippableFact]
    public async Task OnlyTheLatestReadingOfAHouseholdCanBeEdited_AndEveryEditIsLogged()
    {
        SkipIfNoDatabase();
        var s = await StartAsync();
        var provider = await CreateProviderAsync(s.Bqt, "A", "Dien", "kWh");
        var a = await NewHouseholdAsync("-A");
        var c = await NewHouseholdAsync("-C");
        var january = Assert.Single(await ReadAsync<List<UtilityUsageResponse>>(
            await PostAsync(s.Accountant, provider.Id, 2021, 1, Row(a.HouseholdId, 100m, 130m))));
        var february = Assert.Single(await ReadAsync<List<UtilityUsageResponse>>(
            await PostAsync(s.Accountant, provider.Id, 2021, 2, Row(a.HouseholdId, null, 160m))));
        var first = Assert.Single(await ReadAsync<List<UtilityUsageResponse>>(
            await PostAsync(s.Accountant, provider.Id, 2021, 1, Row(c.HouseholdId, 50m, 60m))));
        var mark = await _accounts.LastLogIdAsync();

        // Tháng 2 là mới nhất của hộ A: sửa được
        var edited = await ReadAsync<UtilityUsageResponse>(await PutAsync(s.Accountant, february.Id, null, 170m));
        Assert.Equal((130m, 170m, 40m), (edited.PreviousReading, edited.CurrentReading, edited.Consumption));
        Assert.Equal(170m, (await UsageAsync(a.HouseholdId, 2021, 2)).CurrentReading);

        // Tháng 1 của hộ A đã có tháng sau: không sửa được
        var locked = await PutAsync(s.Accountant, january.Id, null, 140m);
        Assert.Contains("chỉ sửa được chỉ số mới nhất", await ErrorAsync(locked, HttpStatusCode.Conflict));
        Assert.Equal(130m, (await UsageAsync(a.HouseholdId, 2021, 1)).CurrentReading);

        // Chỉ số cũ phải khớp tháng trước; chỉ số mới không nhỏ hơn chỉ số cũ
        Assert.Contains("01/2021", await ErrorAsync(await PutAsync(s.Accountant, february.Id, 99m, 170m), HttpStatusCode.BadRequest));
        Assert.Contains("nhỏ hơn", await ErrorAsync(await PutAsync(s.Accountant, february.Id, null, 129m), HttpStatusCode.BadRequest));
        Assert.Equal(170m, (await UsageAsync(a.HouseholdId, 2021, 2)).CurrentReading);
        Assert.Equal(HttpStatusCode.BadRequest, (await s.Accountant.PutAsJsonAsync(
            $"/api/dien-nuoc/chi-so/{february.Id}", new { previousReading = (decimal?)null }, Json)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await PutAsync(s.Accountant, 999_999, null, 1m)).StatusCode);

        // Bản ghi đầu tiên của hộ C chưa có lịch sử nên sửa được cả chỉ số cũ
        var firstEdited = await ReadAsync<UtilityUsageResponse>(await PutAsync(s.Accountant, first.Id, 40m, 70m));
        Assert.Equal((40m, 70m), (firstEdited.PreviousReading, firstEdited.CurrentReading));

        // Gửi lại đúng số cũ thì không đổi gì và không ghi nhật ký thêm
        await ReadAsync<UtilityUsageResponse>(await PutAsync(s.Accountant, first.Id, 40m, 70m));

        var logs = (await _accounts.LogsAfterAsync(mark)).Where(l => l.Action == AuditAction.UpdateUtilityUsage).ToList();
        Assert.Equal(2, logs.Count);
        Assert.Contains(logs, l => l.Target == february.Id.ToString() && l.Detail!.Contains("160 → 170") && l.Detail.Contains(a.Code));
        Assert.Contains(logs, l => l.Target == first.Id.ToString() && l.Detail!.Contains("50 → 40") && l.Detail.Contains("60 → 70"));
        Assert.Contains(logs, l => l.Target == february.Id.ToString() && l.Detail!.Contains("tháng 02/2021"));
        Assert.Contains(logs, l => l.Target == first.Id.ToString() && l.Detail!.Contains("tháng 01/2021"));
    }

    [Trait("Acceptance", "V5")]
    [SkippableFact]
    public async Task AMonthAlreadyInTheUtilityPeriod_IsLockedForThatHouseholdOnly()
    {
        SkipIfNoDatabase();
        var s = await StartAsync();
        var provider = await CreateProviderAsync(s.Bqt, "A", "Dien", "kWh");
        var a = await NewHouseholdAsync("-A");
        var b = await NewHouseholdAsync("-B");
        // Tháng tiêu thụ 12/2020 vào kỳ thu hộ tháng 01/2021 (qua giao năm)
        var readingA = Assert.Single(await ReadAsync<List<UtilityUsageResponse>>(
            await PostAsync(s.Accountant, provider.Id, 2020, 12, Row(a.HouseholdId, 10m, 40m))));
        var readingB = Assert.Single(await ReadAsync<List<UtilityUsageResponse>>(
            await PostAsync(s.Accountant, provider.Id, 2020, 12, Row(b.HouseholdId, 20m, 30m))));
        await AddUtilityPeriodAsync(s, provider, 2021, 1, a.HouseholdId, quantity: 30m);

        var table = await ReadAsync<UtilityReadingsResponse>(await s.Accountant.GetAsync(ReadingsUrl(provider.Id, 2020, 12)));
        var rowA = Assert.Single(Mine(table), r => r.HouseholdId == a.HouseholdId);
        var rowB = Assert.Single(Mine(table), r => r.HouseholdId == b.HouseholdId);
        Assert.Equal((UtilityReadingStatus.DaVaoKy, false), (rowA.Status, rowA.CanChange));
        Assert.Contains("kỳ thu hộ tháng 01/2021", rowA.Reason);
        Assert.Equal((UtilityReadingStatus.DaNhap, true, (string?)null), (rowB.Status, rowB.CanChange, rowB.Reason));

        var response = await PutAsync(s.Accountant, readingA.Id, null, 45m);
        Assert.Contains("đã vào kỳ thu hộ tháng 01/2021", await ErrorAsync(response, HttpStatusCode.Conflict));
        Assert.Equal(40m, (await UsageAsync(a.HouseholdId, 2020, 12)).CurrentReading);

        // Hộ B chưa có dòng phải thu trong kỳ nên vẫn sửa được
        var edited = await ReadAsync<UtilityUsageResponse>(await PutAsync(s.Accountant, readingB.Id, null, 35m));
        Assert.Equal(15m, edited.Consumption);
    }

    // ===== Phân quyền, nhà cung cấp ngừng, cờ, CSRF =====

    [Trait("Acceptance", "V9")]
    [SkippableFact]
    public async Task AccountantAndBqtCanRecord_ResidentAndAnonymousCannot_AndNothingIsStored()
    {
        SkipIfNoDatabase();
        var s = await StartAsync();
        var resident = await LoginAsync(factory, s.Roles.Resident, UserRole.CU_DAN);
        var anonymous = ServicesTestSupport.NewBrowserOf(factory);
        var provider = await CreateProviderAsync(s.Bqt, "A", "Dien", "kWh");
        var a = await NewHouseholdAsync("-A");
        var b = await NewHouseholdAsync("-B");
        var url = ReadingsUrl(provider.Id, 2021, 1);

        Assert.Equal(HttpStatusCode.Forbidden, (await resident.GetAsync(url)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden,
            (await PostAsync(resident, provider.Id, 2021, 1, Row(a.HouseholdId, 1m, 2m))).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await PutAsync(resident, 1, null, 2m)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await anonymous.GetAsync(url)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized,
            (await PostAsync(anonymous, provider.Id, 2021, 1, Row(a.HouseholdId, 1m, 2m))).StatusCode);
        Assert.Equal(0, await UsageCountAsync());

        Assert.Equal(HttpStatusCode.OK, (await s.Accountant.GetAsync(url)).StatusCode);
        var byAccountant = Assert.Single(await ReadAsync<List<UtilityUsageResponse>>(
            await PostAsync(s.Accountant, provider.Id, 2021, 1, Row(a.HouseholdId, 1m, 2m))));
        Assert.Equal(s.Roles.Accountant.Id, (await UsageAsync(a.HouseholdId, 2021, 1)).RecordedById);
        var byBqt = Assert.Single(await ReadAsync<List<UtilityUsageResponse>>(
            await PostAsync(s.Bqt, provider.Id, 2021, 1, Row(b.HouseholdId, 3m, 5m))));
        Assert.Equal(s.Roles.Bqt.Id, (await UsageAsync(b.HouseholdId, 2021, 1)).RecordedById);
        await ReadAsync<UtilityUsageResponse>(await PutAsync(s.Accountant, byAccountant.Id, null, 4m));
        await ReadAsync<UtilityUsageResponse>(await PutAsync(s.Bqt, byBqt.Id, null, 6m));
    }

    [Trait("Acceptance", "V5")]
    [SkippableFact]
    public async Task AProviderThatWasStopped_ShowsTheTableReadOnly_AndRejectsEntries()
    {
        SkipIfNoDatabase();
        var s = await StartAsync();
        var provider = await CreateProviderAsync(s.Bqt, "A", "Nuoc", "m³");
        var a = await NewHouseholdAsync("-A");
        var b = await NewHouseholdAsync("-B");
        var reading = Assert.Single(await ReadAsync<List<UtilityUsageResponse>>(
            await PostAsync(s.Accountant, provider.Id, 2021, 1, Row(a.HouseholdId, 1m, 2m))));
        await ReadAsync<ServiceProviderResponse>(await s.Bqt.PutAsJsonAsync($"/api/dien-nuoc/{provider.Id}", new
        {
            name = provider.Name, phone = (string?)null, bankAccount = (string?)null, unit = provider.Unit, isActive = false
        }, Json));

        var table = await ReadAsync<UtilityReadingsResponse>(await s.Accountant.GetAsync(ReadingsUrl(provider.Id, 2021, 1)));
        Assert.All(Mine(table), row =>
        {
            Assert.False(row.CanChange);
            Assert.Contains("ngừng sử dụng", row.Reason);
        });
        Assert.Contains("ngừng sử dụng", await ErrorAsync(
            await PostAsync(s.Accountant, provider.Id, 2021, 1, Row(b.HouseholdId, 1m, 2m)), HttpStatusCode.BadRequest));
        Assert.Contains("ngừng sử dụng", await ErrorAsync(
            await PutAsync(s.Accountant, reading.Id, null, 3m), HttpStatusCode.BadRequest));
        Assert.Equal((2m, 1), ((await UsageAsync(a.HouseholdId, 2021, 1)).CurrentReading, await UsageCountAsync()));
    }

    [Trait("Acceptance", "V8")]
    [SkippableFact]
    public async Task WhenServicesTurnedOff_EveryUsageApiReturnsFeatureUnavailable_AndStoresNothing()
    {
        SkipIfNoDatabase();
        var s = await StartAsync();
        var provider = await CreateProviderAsync(s.Bqt, "A", "Dien", "kWh");
        var a = await NewHouseholdAsync("-A");
        var reading = Assert.Single(await ReadAsync<List<UtilityUsageResponse>>(
            await PostAsync(s.Accountant, provider.Id, 2021, 1, Row(a.HouseholdId, 1m, 2m))));
        await using var off = ServicesTestSupport.WithServicesV2(factory, enabled: false);
        var accountant = await LoginAsync(off, s.Roles.Accountant, UserRole.KE_TOAN);

        await AssertUnavailableAsync(await accountant.GetAsync(ReadingsUrl(provider.Id, 2021, 1)));
        await AssertUnavailableAsync(await PostAsync(accountant, provider.Id, 2021, 2, Row(a.HouseholdId, null, 5m)));
        await AssertUnavailableAsync(await PutAsync(accountant, reading.Id, null, 9m));

        // Thiếu token chống CSRF thì báo ANTIFORGERY trước, không phải FEATURE_UNAVAILABLE
        accountant.DefaultRequestHeaders.Remove("RequestVerificationToken");
        var noToken = await PostAsync(accountant, provider.Id, 2021, 2, Row(a.HouseholdId, null, 5m));
        Assert.Contains("ANTIFORGERY", await noToken.Content.ReadAsStringAsync());
        Assert.Equal((1, 2m), (await UsageCountAsync(), (await UsageAsync(a.HouseholdId, 2021, 1)).CurrentReading));
    }

    [Trait("Acceptance", "V9")]
    [SkippableFact]
    public async Task WriteWithoutAntiforgeryToken_IsRejected_BeforeAnyChange()
    {
        SkipIfNoDatabase();
        var s = await StartAsync();
        var provider = await CreateProviderAsync(s.Bqt, "A", "Dien", "kWh");
        var a = await NewHouseholdAsync("-A");
        s.Accountant.DefaultRequestHeaders.Remove("RequestVerificationToken");

        var response = await PostAsync(s.Accountant, provider.Id, 2021, 1, Row(a.HouseholdId, 1m, 2m));

        var body = await response.Content.ReadAsStringAsync();
        Assert.True(response.StatusCode == HttpStatusCode.BadRequest, body);
        Assert.Contains("ANTIFORGERY", body);
        Assert.Equal(0, await UsageCountAsync());
    }

    // ===== Ràng buộc DB =====

    [Trait("Acceptance", "V5")]
    [SkippableFact]
    public async Task TheDatabaseItselfRejectsBadReadings()
    {
        SkipIfNoDatabase();
        var s = await StartAsync();
        var provider = await CreateProviderAsync(s.Bqt, "A", "Dien", "kWh");
        var a = await NewHouseholdAsync("-A");

        UtilityUsageEntity Usage(int month = 1, decimal previous = 10m, decimal current = 20m) => new()
        {
            HouseholdId = a.HouseholdId, ServiceProviderId = provider.Id, Year = 2021, Month = month,
            PreviousReading = previous, CurrentReading = current, RecordedAt = DateTimeOffset.UtcNow, RecordedById = s.Roles.Bqt.Id
        };

        await AssertRejectedAsync(Usage(month: 13), "ck_utility_usages_month");
        await AssertRejectedAsync(Usage(month: 0), "ck_utility_usages_month");
        await AssertRejectedAsync(Usage(previous: 20m, current: 19.99m), "ck_utility_usages_reading");
        await AssertRejectedAsync(Usage(previous: -1m, current: 5m), "ck_utility_usages_reading");
        await InsertAsync(Usage());
        await AssertRejectedAsync(Usage(current: 30m), "IX_utility_usages_HouseholdId_ServiceProviderId_Year_Month");

        var overflow = await Assert.ThrowsAsync<DbUpdateException>(() => InsertAsync(Usage(month: 2, previous: 0m, current: 100_000_000m)));
        Assert.Equal("22003", Assert.IsType<PostgresException>(overflow.InnerException).SqlState);
        Assert.Equal(1, await UsageCountAsync());
    }

    // ===== Hàm hỗ trợ =====

    private sealed record Actors(HttpClient Bqt, HttpClient Accountant, ServiceRoles Roles);

    private static void SkipIfNoDatabase() =>
        Skip.If(BlueMoonAppFactory.ConnectionString is null, BlueMoonAppFactory.SkipReason);

    private static Task<HttpClient> LoginAsync(WebApplicationFactory<Program> app, AppUserEntity user, UserRole role) =>
        ServicesTestSupport.LoginAsync(app, user, role, TestAccounts.Password);

    private async Task<Actors> StartAsync()
    {
        var roles = await ServicesTestSupport.SeedRolesAsync(_accounts, "ur");
        return new(await LoginAsync(factory, roles.Bqt, UserRole.BQT),
            await LoginAsync(factory, roles.Accountant, UserRole.KE_TOAN), roles);
    }

    private static async Task<T> ReadAsync<T>(HttpResponseMessage response, HttpStatusCode expected = HttpStatusCode.OK)
    {
        var body = await response.Content.ReadAsStringAsync();
        Assert.True(response.StatusCode == expected,
            $"{response.RequestMessage?.Method} {response.RequestMessage?.RequestUri} trả {(int)response.StatusCode}: {body}");
        return JsonSerializer.Deserialize<T>(body, Json)!;
    }

    private static async Task<string> ErrorAsync(HttpResponseMessage response, HttpStatusCode expected)
    {
        var body = await response.Content.ReadAsStringAsync();
        Assert.True(response.StatusCode == expected, $"{(int)response.StatusCode}: {body}");
        using var document = JsonDocument.Parse(body);
        return document.RootElement.GetProperty("message").GetString() ?? string.Empty;
    }

    private static async Task AssertUnavailableAsync(HttpResponseMessage response)
    {
        var body = await response.Content.ReadAsStringAsync();
        Assert.True(response.StatusCode == HttpStatusCode.BadRequest,
            $"{response.RequestMessage?.Method} {response.RequestMessage?.RequestUri} trả {(int)response.StatusCode}: {body}");
        using var document = JsonDocument.Parse(body);
        Assert.Equal("FEATURE_UNAVAILABLE", document.RootElement.GetProperty("code").GetString());
    }

    private static string ReadingsUrl(int providerId, int year, int month) =>
        $"/api/dien-nuoc/chi-so?nhaCungCap={providerId}&nam={year}&thang={month}";

    private static object Row(int? householdId, decimal? previous, decimal? current) =>
        new { householdId, previousReading = previous, currentReading = current };

    private static object Body(int providerId, int year, int month, params object[] readings) =>
        new { providerId, year, month, readings };

    private static Task<HttpResponseMessage> PostAsync(
        HttpClient client, int providerId, int year, int month, params object[] readings) =>
        client.PostAsJsonAsync("/api/dien-nuoc/chi-so", Body(providerId, year, month, readings), Json);

    private static Task<HttpResponseMessage> PutAsync(HttpClient client, int id, decimal? previous, decimal? current) =>
        client.PutAsJsonAsync($"/api/dien-nuoc/chi-so/{id}", new { previousReading = previous, currentReading = current }, Json);

    private IEnumerable<UtilityReadingRowResponse> Mine(UtilityReadingsResponse table) =>
        table.Rows.Where(r => r.ApartmentCode.StartsWith(_tag));

    private async Task<ServiceProviderResponse> CreateProviderAsync(HttpClient bqt, string suffix, string type, string unit) =>
        await ReadAsync<ServiceProviderResponse>(await bqt.PostAsJsonAsync("/api/dien-nuoc",
            new { name = $"{_tag} {suffix}", serviceType = type, unit }, Json));

    private async Task<int> UsageCountAsync()
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        return await db.UtilityUsages.CountAsync(u => u.ServiceProvider.Name.StartsWith(_tag));
    }

    private async Task<UtilityUsageEntity> UsageAsync(int householdId, int year, int month)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        return await db.UtilityUsages.AsNoTracking().SingleAsync(u =>
            u.HouseholdId == householdId && u.Year == year && u.Month == month && u.ServiceProvider.Name.StartsWith(_tag));
    }

    /// <summary>Dựng thẳng trong DB một kỳ thu hộ có một dòng phải thu của khoản thu hộ thuộc nhà cung cấp (kỳ thu hộ chưa có API).</summary>
    private async Task AddUtilityPeriodAsync(Actors s, ServiceProviderResponse provider, int year, int month, int householdId, decimal quantity)
    {
        var fee = await ReadAsync<FeeItemResponse>(await s.Bqt.PostAsJsonAsync("/api/khoan-thu", new CreateFeeItemRequest
        {
            Code = _tag + "_DIEN",
            Name = "Thu hộ kiểm thử",
            FeeType = FeeType.ThuHo,
            FeeScope = FeeScope.Chung,
            FeeCycle = FeeCycle.Thang,
            CalculationBasis = CalculationBasis.ChiSo,
            ServiceProviderId = provider.Id,
            Unit = provider.Unit,
            RateMode = RateMode.Chung,
            Rate = 2_000m,
            EffectiveFrom = Today
        }, Json), HttpStatusCode.Created);

        await using var scope = factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var period = new BillingPeriodEntity
        {
            Year = year,
            Month = month,
            ChargeDate = new DateOnly(year, month, 1),
            DueDate = new DateOnly(year, month, 20),
            CreatedById = s.Roles.Bqt.Id,
            CreatedAt = DateTimeOffset.UtcNow,
            Items =
            [
                new BillingPeriodItemEntity
                {
                    FeeItemId = fee.Id,
                    RateMode = RateMode.Chung,
                    Rate = 2_000m,
                    Receivables =
                    [
                        new ReceivableEntity
                        {
                            HouseholdId = householdId, Quantity = quantity, Rate = 2_000m,
                            Amount = quantity * 2_000m, RateSource = RateSource.Chung
                        }
                    ]
                }
            ]
        };
        db.BillingPeriods.Add(period);
        await db.SaveChangesAsync();
        _periodIds.Add(period.Id);
    }

    /// <summary>Thêm thẳng một căn hộ có hộ vào DB (chuẩn bị dữ liệu). Trả Id hộ và mã căn.</summary>
    private async Task<(int HouseholdId, string Code)> NewHouseholdAsync(string suffix)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();

        const string buildingName = "Tòa test điện nước";
        var building = await db.Buildings.FirstOrDefaultAsync(b => b.Name == buildingName);
        if (building is null)
        {
            building = new BuildingEntity { Name = buildingName, CreatedAt = DateTimeOffset.UtcNow };
            db.Buildings.Add(building);
            await db.SaveChangesAsync();
        }

        var apartment = new ApartmentEntity
        {
            Code = _tag + suffix,
            BuildingId = building.Id,
            Type = ApartmentType.CanHo,
            Floor = 4,
            Area = 65m,
            BedroomCount = 2,
            Status = ApartmentStatus.DangChoThue,
            Household = new HouseholdEntity
            {
                HouseholdNumber = _tag + suffix,
                HeadName = "Chủ hộ giả",
                HouseNumber = "P" + suffix,
                RegisteredAt = DateTimeOffset.UtcNow,
                Residents =
                [
                    new ResidentEntity
                    {
                        FullName = "Người giả " + suffix,
                        DateOfBirth = new DateTimeOffset(1990, 1, 1, 0, 0, 0, TimeSpan.Zero),
                        Gender = "Nam",
                        ResidenceStatus = ResidenceStatus.ThuongTru,
                        Relationship = ResidentRelationship.ChuHo
                    }
                ]
            }
        };
        db.Apartments.Add(apartment);
        await db.SaveChangesAsync();
        return (apartment.Household.Id, apartment.Code);
    }

    private async Task InsertAsync(object entity)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        db.Add(entity);
        await db.SaveChangesAsync();
    }

    private async Task AssertRejectedAsync(object entity, string constraint)
    {
        var error = await Assert.ThrowsAsync<DbUpdateException>(() => InsertAsync(entity));
        var postgres = Assert.IsType<PostgresException>(error.InnerException);
        Assert.Equal(constraint, postgres.ConstraintName);
    }
}

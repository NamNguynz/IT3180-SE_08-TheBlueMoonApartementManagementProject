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
/// Kỳ thu hộ điện, nước, internet trên app và PostgreSQL thật (PBI-040; AC-007, AC-010, AC-011, AC-012, AC-013;
/// G6-3, G6-8, G6-12, G6-13, G6-14, G6-15, G6-17, G6-18): ví dụ số của mục 5.2 C5 tính qua kỳ thật, kỳ thu hộ tháng M lấy chỉ số
/// tháng M − 1, hộ thiếu chỉ số không chặn kỳ, bổ sung hộ nhập muộn bằng giá đã chụp, hộ không dùng internet được miễn,
/// hai loại kỳ tách nhau, thu hộ không vào doanh thu, phân quyền, cổng cờ ServicesV2, ràng buộc DB.
/// Chỉ số nhập qua API của PR 1. Mọi dữ liệu của test có tiền tố riêng và bị xóa khi xong.
/// Cần PostgreSQL: đặt BLUEMOON_TEST_CONNECTION, nếu không các test sẽ bị skip.
/// </summary>
[Collection(SequentialDatabaseCollection.Name)]
[Trait("PBI", "PBI-040")]
public class UtilityBillingApiTests(BlueMoonAppFactory factory) : IClassFixture<BlueMoonAppFactory>, IAsyncLifetime
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter() }
    };

    // App dùng TimeProvider.System cho nghiệp vụ, nên "hôm nay" là ngày thật của máy chạy test
    private static DateOnly Today => DateOnly.FromDateTime(DateTime.Now);
    private static DateOnly ThisMonth => new(Today.Year, Today.Month, 1);
    private static DateOnly NextMonth => ThisMonth.AddMonths(1);
    private static DateOnly PreviousMonth => ThisMonth.AddMonths(-1);

    private readonly TestAccounts _accounts = new(factory);
    private readonly string _tag = "UB" + Guid.NewGuid().ToString("N")[..6].ToUpperInvariant();
    private readonly List<int> _periodIds = [];

    public Task InitializeAsync() => Task.CompletedTask;

    public async Task DisposeAsync()
    {
        if (BlueMoonAppFactory.ConnectionString is null) return;

        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            await db.Payments.Where(p => _periodIds.Contains(p.BillingPeriodId)).ExecuteDeleteAsync();
            await db.BillingPeriods.Where(p => _periodIds.Contains(p.Id)).ExecuteDeleteAsync();
            await db.UtilityUsages.Where(u => u.ServiceProvider.Name.StartsWith(_tag)).ExecuteDeleteAsync();
            await db.FeeApartmentRates.Where(r => r.FeeItem.Code.StartsWith(_tag)).ExecuteDeleteAsync();
            await db.FeeTierRates.Where(r => r.FeeItem.Code.StartsWith(_tag)).ExecuteDeleteAsync();
            await db.FeeTypeRates.Where(r => r.FeeItem.Code.StartsWith(_tag)).ExecuteDeleteAsync();
            await db.FeeRates.Where(r => r.FeeItem.Code.StartsWith(_tag)).ExecuteDeleteAsync();
            await db.FeeItems.Where(f => f.Code.StartsWith(_tag)).ExecuteDeleteAsync();
            await db.ServiceProviders.Where(p => p.Name.StartsWith(_tag)).ExecuteDeleteAsync();
            await db.Apartments.Where(a => a.Code.StartsWith(_tag)).ExecuteDeleteAsync();
        }
        await _accounts.CleanupAsync();
    }

    private static readonly FeeTierRequest[] Tiers =
    [
        new() { FromQty = 0, ToQty = 50, Rate = 2_000m },
        new() { FromQty = 50, ToQty = 100, Rate = 2_500m },
        new() { FromQty = 100, ToQty = null, Rate = 3_000m }
    ];

    private static readonly FeeTypeRateRequest[] TypeRates =
    [
        new() { ApartmentType = ApartmentType.CanHo, Rate = 15_000m },
        new() { ApartmentType = ApartmentType.Kiot, Rate = 20_000m },
        new() { ApartmentType = ApartmentType.Penthouse, Rate = 30_000m }
    ];

    // ===== Số tiền theo từng cách đặt giá (ví dụ mục 5.2 C5) =====

    [Trait("Acceptance", "V2")]
    [Trait("Acceptance", "V11")]
    [SkippableFact]
    public async Task Electricity_ByTiers_IsOneLinePerHousehold_FromTheMonthBeforeThePeriod_AndAudits()
    {
        SkipIfNoDatabase();
        var s = await StartAsync();
        var provider = await CreateProviderAsync(s.Bqt, "A", "Dien", "kWh");
        var fee = await CreateFeeAsync(s.Bqt, MeterFee("_DIEN", provider) with { RateMode = RateMode.BacThang, Tiers = Tiers });
        var a = await NewHouseholdAsync("-A");
        var b = await NewHouseholdAsync("-B");
        var c = await NewHouseholdAsync("-C");
        var d = await NewHouseholdAsync("-D");
        var e = await NewHouseholdAsync("-E");
        // Giá riêng của căn E ghi đè bậc thang
        await ReadAsync<FeeItemResponse>(await SetOwnRateAsync(s.Bqt, fee.Id, e.ApartmentId, 2_200m, Today));
        // Chỉ số của tháng này, vào kỳ thu hộ tháng sau
        await RecordAsync(s, provider, ThisMonth, (a, 100m, 220m), (b, 0m, 40m), (c, 10m, 110m), (d, 0m, 33.5m), (e, 0m, 120m));
        var mark = await _accounts.LastLogIdAsync();

        var period = await CreatePeriodAsync(s.Accountant, NextMonth, [fee.Id]);

        Assert.Equal(BillingPeriodKind.ThuHo, period.Kind);
        Assert.Equal((ThisMonth.Year, ThisMonth.Month), (period.ConsumptionYear, period.ConsumptionMonth));
        // 120 số: 50 × 2.000 + 50 × 2.500 + 20 × 3.000; dùng 40: 80.000; đúng 100: 225.000; 33,5 số: 67.000
        AssertLine(period, a, fee, 120m, 2_375m, 285_000m, RateSource.BacThang);
        AssertLine(period, b, fee, 40m, 2_000m, 80_000m, RateSource.BacThang);
        AssertLine(period, c, fee, 100m, 2_250m, 225_000m, RateSource.BacThang);
        AssertLine(period, d, fee, 33.5m, 2_000m, 67_000m, RateSource.BacThang);
        // Giá riêng của căn ghi đè: 120 × 2.200, không tính bậc
        AssertLine(period, e, fee, 120m, 2_200m, 264_000m, RateSource.GiaRieng);

        var item = Assert.Single(period.Items);
        Assert.Equal((RateMode.BacThang, (decimal?)null), (item.RateMode, item.Rate));
        Assert.Equal([(0m, (decimal?)50m, 2_000m), (50m, 100m, 2_500m), (100m, null, 3_000m)],
            item.Tiers.Select(t => (t.FromQty, t.ToQty, t.Rate)));
        Assert.Equal(3, await ScalarAsync(
            $"SELECT count(*) FROM billing_period_item_tiers t JOIN billing_period_items i ON i.\"Id\" = t.\"BillingPeriodItemId\" WHERE i.\"BillingPeriodId\" = {period.Id}"));
        Assert.Equal("ThuHo", await RawKindAsync(period.Id));

        // Nhật ký chỉ ghi kỳ, số khoản, số hộ, tổng tiền: không có mã căn, chỉ số
        var log = Assert.Single((await _accounts.LogsAfterAsync(mark)).Where(l => l.Action == AuditAction.CreateBillingPeriod));
        Assert.Equal(period.Id.ToString(), log.Target);
        Assert.Contains($"Lập kỳ thu hộ tháng {NextMonth.Month:00}/{NextMonth.Year}: 1 khoản thu, 5 hộ", log.Detail);
        Assert.DoesNotContain(_tag, log.Detail);

        // Thu tiền, công nợ thấy kỳ thu hộ như một kỳ riêng
        var collection = await ReadAsync<PeriodCollectionResponse>(await s.Accountant.GetAsync($"/api/thu-tien/ky-thu/{period.Id}"));
        Assert.Equal(BillingPeriodKind.ThuHo, collection.Kind);
        Assert.Equal(285_000m, collection.Households.Single(h => h.ApartmentCode == a.Code).AmountDue);
    }

    [Trait("Acceptance", "V2")]
    [SkippableFact]
    public async Task Water_ByApartmentType_UsesThePriceOfTheApartmentType()
    {
        SkipIfNoDatabase();
        var s = await StartAsync();
        var provider = await CreateProviderAsync(s.Bqt, "N", "Nuoc", "m³");
        var fee = await CreateFeeAsync(s.Bqt, MeterFee("_NUOC", provider) with { RateMode = RateMode.TheoLoai, TypeRates = TypeRates });
        var flat = await NewHouseholdAsync("-A");
        var kiosk = await NewHouseholdAsync("-K", ApartmentType.Kiot);
        await RecordAsync(s, provider, ThisMonth, (flat, 0m, 10m), (kiosk, 0m, 10m));

        var period = await CreatePeriodAsync(s.Accountant, NextMonth, [fee.Id]);

        // 10 m³ × 15.000 = 150.000; kiot 10 m³ × 20.000 = 200.000
        AssertLine(period, flat, fee, 10m, 15_000m, 150_000m, RateSource.TheoLoai);
        AssertLine(period, kiosk, fee, 10m, 20_000m, 200_000m, RateSource.TheoLoai);
        var item = Assert.Single(period.Items);
        Assert.Equal(RateMode.TheoLoai, item.RateMode);
        Assert.Equal([15_000m, 20_000m, 30_000m], item.TypeRates.Select(r => r.Rate));
        Assert.Empty(item.Tiers);
    }

    [Trait("Acceptance", "V3")]
    [SkippableFact]
    public async Task Internet_HouseholdsNotUsingItAreExempt_AndAnApartmentCanHaveItsOwnPrice()
    {
        SkipIfNoDatabase();
        var s = await StartAsync();
        var provider = await CreateProviderAsync(s.Bqt, "I", "Internet", "gói");
        var fee = await CreateFeeAsync(s.Bqt, MeterFee("_NET", provider) with { Rate = 200_000m });
        var a = await NewHouseholdAsync("-A");
        var b = await NewHouseholdAsync("-B");
        var c = await NewHouseholdAsync("-C");
        await ReadAsync<FeeItemResponse>(await SetOwnRateAsync(s.Bqt, fee.Id, a.ApartmentId, 150_000m, Today));

        // Chỉ A và B dùng internet; C được miễn
        var period = await CreatePeriodAsync(s.Accountant, NextMonth, [fee.Id], [new TargetedFeeItemRequest
        {
            FeeItemId = fee.Id, HouseholdIds = [a.HouseholdId, b.HouseholdId]
        }]);

        AssertLine(period, a, fee, 1m, 150_000m, 150_000m, RateSource.GiaRieng);
        AssertLine(period, b, fee, 1m, 200_000m, 200_000m, RateSource.Chung);
        Assert.DoesNotContain(period.Households, h => h.ApartmentCode == c.Code);
        // Internet không có chỉ số nên không có hộ nào chờ bổ sung
        Assert.Empty(period.PendingReadings);
    }

    [Trait("Acceptance", "V3")]
    [SkippableFact]
    public async Task Internet_WithoutAList_ChargesEveryHousehold_AndTheListIsValidated()
    {
        SkipIfNoDatabase();
        var s = await StartAsync();
        var internet = await CreateProviderAsync(s.Bqt, "I", "Internet", "gói");
        var electricity = await CreateProviderAsync(s.Bqt, "D", "Dien", "kWh");
        var net = await CreateFeeAsync(s.Bqt, MeterFee("_NET", internet) with { Rate = 200_000m });
        var power = await CreateFeeAsync(s.Bqt, MeterFee("_DIEN", electricity) with { RateMode = RateMode.BacThang, Tiers = Tiers });
        var a = await NewHouseholdAsync("-A");
        var b = await NewHouseholdAsync("-B");
        await RecordAsync(s, electricity, ThisMonth, (a, 0m, 10m));

        // Danh sách rỗng, trùng hộ, hộ lạ, và danh sách cho khoản điện đều bị từ chối, không lưu gì
        TargetedFeeItemRequest[] Targets(int feeId, params int[] households) => [new() { FeeItemId = feeId, HouseholdIds = households }];
        Assert.Contains("hộ dùng internet", await ErrorAsync(
            await PostPeriodAsync(s.Accountant, NextMonth, [net.Id], Targets(net.Id)), HttpStatusCode.BadRequest));
        Assert.Contains("bị trùng", await ErrorAsync(
            await PostPeriodAsync(s.Accountant, NextMonth, [net.Id], Targets(net.Id, a.HouseholdId, a.HouseholdId)), HttpStatusCode.BadRequest));
        Assert.Contains("#999999", await ErrorAsync(
            await PostPeriodAsync(s.Accountant, NextMonth, [net.Id], Targets(net.Id, 999_999)), HttpStatusCode.BadRequest));
        Assert.Contains("toàn chung cư", await ErrorAsync(
            await PostPeriodAsync(s.Accountant, NextMonth, [power.Id], Targets(power.Id, a.HouseholdId)), HttpStatusCode.BadRequest));
        Assert.Equal(0, await PeriodCountAsync(NextMonth));

        // Không có danh sách thì mọi hộ đều trả một suất
        var period = await CreatePeriodAsync(s.Accountant, NextMonth, [net.Id]);
        AssertLine(period, a, net, 1m, 200_000m, 200_000m, RateSource.Chung);
        AssertLine(period, b, net, 1m, 200_000m, 200_000m, RateSource.Chung);

        // Khoản điện thêm sau vào đúng kỳ thu hộ của tháng, không lập kỳ mới
        var supplemented = await CreatePeriodAsync(s.Accountant, NextMonth, [power.Id]);
        Assert.Equal(period.Id, supplemented.Id);
        Assert.Equal(2, supplemented.Items.Count);
        Assert.Equal(1, await PeriodCountAsync(NextMonth));
    }

    // ===== Tháng tiêu thụ =====

    [Trait("Acceptance", "V2")]
    [SkippableFact]
    public async Task ThePeriodMonthTakesTheReadingOfTheMonthBefore_NotTheReadingOfItsOwnMonth()
    {
        SkipIfNoDatabase();
        var s = await StartAsync();
        var provider = await CreateProviderAsync(s.Bqt, "A", "Dien", "kWh");
        var fee = await CreateFeeAsync(s.Bqt, MeterFee("_DIEN", provider) with { RateMode = RateMode.BacThang, Tiers = Tiers });
        var a = await NewHouseholdAsync("-A");
        var b = await NewHouseholdAsync("-B");
        // A có chỉ số tháng trước (dùng 40) và tháng này (dùng thêm 60); B chỉ có chỉ số tháng này
        await RecordAsync(s, provider, PreviousMonth, (a, 0m, 40m));
        await RecordAsync(s, provider, ThisMonth, (a, null, 100m), (b, 0m, 30m));

        // Kỳ thu hộ của tháng này lấy chỉ số tháng trước
        var period = await CreatePeriodAsync(s.Accountant, ThisMonth, [fee.Id]);

        Assert.Equal((PreviousMonth.Year, PreviousMonth.Month), (period.ConsumptionYear, period.ConsumptionMonth));
        AssertLine(period, a, fee, 40m, 2_000m, 80_000m, RateSource.BacThang);
        Assert.DoesNotContain(period.Households, h => h.ApartmentCode == b.Code);
        var pending = Assert.Single(period.PendingReadings);
        Assert.Equal([b.Code], Mine(pending.Missing).Select(h => h.ApartmentCode));
        Assert.Empty(Mine(pending.Ready));
    }

    // ===== Hộ thiếu chỉ số và bổ sung hộ nhập muộn =====

    [Trait("Acceptance", "V3")]
    [SkippableFact]
    public async Task HouseholdsWithoutAReading_DoNotBlockThePeriod_ThenAreSupplementedWithTheSnapshotPrice()
    {
        SkipIfNoDatabase();
        var s = await StartAsync();
        var provider = await CreateProviderAsync(s.Bqt, "A", "Dien", "kWh");
        var fee = await CreateFeeAsync(s.Bqt, MeterFee("_DIEN", provider) with { RateMode = RateMode.BacThang, Tiers = Tiers });
        var a = await NewHouseholdAsync("-A");
        var b = await NewHouseholdAsync("-B");
        var c = await NewHouseholdAsync("-C");
        // A dùng 40, C dùng 0 (có chỉ số nhưng không phải nộp), B chưa có chỉ số
        await RecordAsync(s, provider, ThisMonth, (a, 0m, 40m), (c, 5m, 5m));

        var created = await PostPeriodAsync(s.Accountant, NextMonth, [fee.Id]);
        var period = await ReadAsync<BillingPeriodResponse>(created, HttpStatusCode.Created);
        _periodIds.Add(period.Id);

        AssertLine(period, a, fee, 40m, 2_000m, 80_000m, RateSource.BacThang);
        Assert.DoesNotContain(period.Households, h => h.ApartmentCode == b.Code || h.ApartmentCode == c.Code);
        var pending = Assert.Single(period.PendingReadings);
        Assert.Equal((fee.Code, provider.Name), (pending.Code, pending.ProviderName));
        Assert.Equal([b.Code], Mine(pending.Missing).Select(h => h.ApartmentCode));
        Assert.Empty(Mine(pending.Ready));
        Assert.Contains(period.Warnings!, w => w.Contains(fee.Code) && w.Contains("chưa có chỉ số"));

        // Kế toán nhập chỉ số muộn của B (dùng 60): chuyển sang nhóm chờ bổ sung
        await RecordAsync(s, provider, ThisMonth, (b, 0m, 60m));
        var detail = await ReadAsync<BillingPeriodResponse>(await s.Accountant.GetAsync($"/api/ky-thu/{period.Id}"));
        var waiting = Assert.Single(detail.PendingReadings);
        Assert.Empty(Mine(waiting.Missing));
        Assert.Equal([b.Code], Mine(waiting.Ready).Select(h => h.ApartmentCode));

        // BQT đổi giá từ ngày mai: bổ sung vẫn phải dùng giá đã chụp lúc lập kỳ
        await ReadAsync<FeeItemResponse>(await s.Bqt.PostAsJsonAsync($"/api/khoan-thu/{fee.Id}/don-gia", new ChangeRateRequest
        {
            RateMode = RateMode.BacThang,
            Tiers = [new FeeTierRequest { FromQty = 0, ToQty = null, Rate = 9_000m }],
            EffectiveFrom = Today.AddDays(1)
        }, Json));
        var mark = await _accounts.LastLogIdAsync();

        var supplemented = await ReadAsync<BillingPeriodResponse>(
            await s.Accountant.PostAsync($"/api/ky-thu/{period.Id}/bo-sung", null));

        // 60 số theo giá cũ: 50 × 2.000 + 10 × 2.500 = 125.000 (giá mới sẽ cho 540.000)
        AssertLine(supplemented, b, fee, 60m, 2_083.33m, 125_000m, RateSource.BacThang);
        AssertLine(supplemented, a, fee, 40m, 2_000m, 80_000m, RateSource.BacThang);
        Assert.Empty(supplemented.PendingReadings.SelectMany(p => Mine(p.Ready).Concat(Mine(p.Missing)))
            .Where(h => h.ApartmentCode == b.Code));
        Assert.Equal(1, await ScalarAsync(
            $"SELECT count(*) FROM receivables r JOIN billing_period_items i ON i.\"Id\" = r.\"BillingPeriodItemId\" WHERE i.\"BillingPeriodId\" = {period.Id} AND r.\"HouseholdId\" = {b.HouseholdId}"));

        var log = Assert.Single((await _accounts.LogsAfterAsync(mark)).Where(l => l.Action == AuditAction.SupplementBillingPeriod));
        Assert.Equal(period.Id.ToString(), log.Target);
        Assert.Contains($"kỳ thu hộ tháng {NextMonth.Month:00}/{NextMonth.Year}: 1 hộ, 1 dòng", log.Detail);
        Assert.DoesNotContain(b.Code, log.Detail);

        // Không còn hộ nào để bổ sung: từ chối, không tạo dòng trùng
        var again = await s.Accountant.PostAsync($"/api/ky-thu/{period.Id}/bo-sung", null);
        Assert.Contains("Không có hộ nào cần bổ sung", await ErrorAsync(again, HttpStatusCode.BadRequest));
        Assert.Equal(2, await ScalarAsync(
            $"SELECT count(*) FROM receivables r JOIN billing_period_items i ON i.\"Id\" = r.\"BillingPeriodItemId\" WHERE i.\"BillingPeriodId\" = {period.Id} AND r.\"HouseholdId\" IN ({a.HouseholdId}, {b.HouseholdId})"));
        Assert.Equal(125_000m, (await ReadAsync<DebtListResponse>(await s.Accountant.GetAsync($"/api/cong-no?kyThu={period.Id}")))
            .Rows.Single(r => r.ApartmentCode == b.Code).Remaining);
    }

    [Trait("Acceptance", "V3")]
    [SkippableFact]
    public async Task AHouseholdThatPaidInFull_BecomesPartiallyPaid_WhenALateReadingIsSupplemented()
    {
        SkipIfNoDatabase();
        var s = await StartAsync();
        var power = await CreateProviderAsync(s.Bqt, "D", "Dien", "kWh");
        var water = await CreateProviderAsync(s.Bqt, "N", "Nuoc", "m³");
        var electricity = await CreateFeeAsync(s.Bqt, MeterFee("_DIEN", power) with { RateMode = RateMode.BacThang, Tiers = Tiers });
        var tap = await CreateFeeAsync(s.Bqt, MeterFee("_NUOC", water) with { Rate = 10_000m });
        var a = await NewHouseholdAsync("-A");
        await RecordAsync(s, power, ThisMonth, (a, 0m, 40m));

        var period = await CreatePeriodAsync(s.Accountant, NextMonth, [electricity.Id, tap.Id]);
        Assert.Equal(80_000m, period.Households.Single(h => h.ApartmentCode == a.Code).TotalAmount);
        await AddPaymentAsync(period.Id, a.HouseholdId, 80_000m, s.Roles.Accountant.Id);
        var paid = await CollectionRowAsync(s.Accountant, period.Id, a.Code);
        Assert.Equal((PaymentStatus.DaNopDu, 0m), (paid.Status, paid.Remaining));

        // Chỉ số nước của A nhập muộn (5 m³ × 10.000), rồi bổ sung vào kỳ
        await RecordAsync(s, water, ThisMonth, (a, 0m, 5m));
        await ReadAsync<BillingPeriodResponse>(await s.Accountant.PostAsync($"/api/ky-thu/{period.Id}/bo-sung", null));

        var after = await CollectionRowAsync(s.Accountant, period.Id, a.Code);
        Assert.Equal((130_000m, 80_000m, 50_000m, PaymentStatus.NopMotPhan),
            (after.AmountDue, after.AmountPaid, after.Remaining, after.Status));
    }

    // ===== Hai loại kỳ tách nhau =====

    [Trait("Acceptance", "V7")]
    [SkippableFact]
    public async Task TheTwoKindsOfPeriod_ShareAMonthButNotMoneyOrDebt()
    {
        SkipIfNoDatabase();
        var s = await StartAsync();
        var provider = await CreateProviderAsync(s.Bqt, "A", "Dien", "kWh");
        var power = await CreateFeeAsync(s.Bqt, MeterFee("_DIEN", provider) with { RateMode = RateMode.BacThang, Tiers = Tiers });
        var management = await CreateFeeAsync(s.Bqt, Normal("_PHI", CalculationBasis.Ho, "hộ"));
        var a = await NewHouseholdAsync("-A");
        await RecordAsync(s, provider, ThisMonth, (a, 0m, 40m));

        var common = await CreatePeriodAsync(s.Accountant, NextMonth, [management.Id], kind: BillingPeriodKind.PhiChungCu);
        var utility = await CreatePeriodAsync(s.Accountant, NextMonth, [power.Id]);

        Assert.NotEqual(common.Id, utility.Id);
        Assert.Equal((BillingPeriodKind.PhiChungCu, BillingPeriodKind.ThuHo), (common.Kind, utility.Kind));
        Assert.Null(common.ConsumptionMonth);
        var listed = await ReadAsync<List<BillingPeriodSummaryResponse>>(await s.Accountant.GetAsync("/api/ky-thu"));
        Assert.Equal(BillingPeriodKind.PhiChungCu, listed.Single(p => p.Id == common.Id).Kind);
        Assert.Equal(BillingPeriodKind.ThuHo, listed.Single(p => p.Id == utility.Id).Kind);
        Assert.Equal(2, await PeriodCountAsync(NextMonth));

        // Hộ nộp đủ phí chung cư: công nợ và số phải thu của kỳ thu hộ không đổi
        await AddPaymentAsync(common.Id, a.HouseholdId, 7_000m, s.Roles.Accountant.Id);
        Assert.Equal(PaymentStatus.DaNopDu, (await CollectionRowAsync(s.Accountant, common.Id, a.Code)).Status);
        var utilityRow = await CollectionRowAsync(s.Accountant, utility.Id, a.Code);
        Assert.Equal((80_000m, 0m, PaymentStatus.ChuaNop), (utilityRow.AmountDue, utilityRow.AmountPaid, utilityRow.Status));
        var debts = await ReadAsync<DebtListResponse>(await s.Accountant.GetAsync("/api/cong-no"));
        var debt = Assert.Single(debts.Rows, r => r.ApartmentCode == a.Code);
        Assert.Equal((utility.Id, BillingPeriodKind.ThuHo, 80_000m), (debt.BillingPeriodId, debt.Kind, debt.Remaining));
    }

    [Trait("Acceptance", "V7")]
    [SkippableFact]
    public async Task UtilityMoney_IsNotRevenue_NotOnTheHomePage_AndNotInTheIncomeReport()
    {
        SkipIfNoDatabase();
        var s = await StartAsync();
        var provider = await CreateProviderAsync(s.Bqt, "A", "Dien", "kWh");
        var power = await CreateFeeAsync(s.Bqt, MeterFee("_DIEN", provider) with { RateMode = RateMode.BacThang, Tiers = Tiers });
        var management = await CreateFeeAsync(s.Bqt, Normal("_PHI", CalculationBasis.Ho, "hộ"));
        var a = await NewHouseholdAsync("-A");
        await RecordAsync(s, provider, PreviousMonth, (a, 0m, 40m));
        var common = await CreatePeriodAsync(s.Accountant, ThisMonth, [management.Id], kind: BillingPeriodKind.PhiChungCu);
        var homeWithCommon = await ReadAsync<DashboardResponse>(await s.Bqt.GetAsync("/api/trang-chu"));

        // Kỳ thu hộ của tháng này lập sau kỳ phí chung cư (Id lớn hơn), nhưng trang chủ vẫn chỉ nói về phí chung cư
        var utility = await CreatePeriodAsync(s.Accountant, ThisMonth, [power.Id]);
        var home = await ReadAsync<DashboardResponse>(await s.Bqt.GetAsync("/api/trang-chu"));
        Assert.True(utility.Id > common.Id);
        Assert.Equal(
            (homeWithCommon.ActivePeriodLabel, homeWithCommon.PlanAmount, homeWithCommon.TotalHouseholds),
            (home.ActivePeriodLabel, home.PlanAmount, home.TotalHouseholds));
        Assert.Equal(homeWithCommon.Chart.Labels, home.Chart.Labels);
        Assert.Equal(homeWithCommon.Chart.Unpaid, home.Chart.Unpaid);

        var report = await IncomeAsync(s.Bqt);
        await AddPaymentAsync(utility.Id, a.HouseholdId, 80_000m, s.Roles.Accountant.Id);
        var afterUtility = await IncomeAsync(s.Bqt);
        Assert.Equal(report.Total, afterUtility.Total);
        Assert.DoesNotContain(afterUtility.Rows.Items, r => r.ByFeeType.ContainsKey("ThuHo"));

        // Tiền phí chung cư thì có vào báo cáo
        await AddPaymentAsync(common.Id, a.HouseholdId, 7_000m, s.Roles.Accountant.Id);
        Assert.Equal(report.Total + 7_000m, (await IncomeAsync(s.Bqt)).Total);
    }

    // ===== Cổng cư dân và báo cáo công nợ (PR giao diện kỳ thu hộ) =====

    [Trait("Acceptance", "V10")]
    [SkippableFact]
    public async Task ResidentPortal_ShowsTheRateAndSourceBilledToTheHousehold_NotTheRateOfTheFeeItem()
    {
        SkipIfNoDatabase();
        var s = await StartAsync();
        var electricity = await CreateProviderAsync(s.Bqt, "D", "Dien", "kWh");
        var internet = await CreateProviderAsync(s.Bqt, "I", "Internet", "gói");
        var power = await CreateFeeAsync(s.Bqt, MeterFee("_DIEN", electricity) with { RateMode = RateMode.BacThang, Tiers = Tiers });
        var net = await CreateFeeAsync(s.Bqt, MeterFee("_NET", internet) with { Rate = 200_000m });
        var a = await NewHouseholdAsync("-A");
        var b = await NewHouseholdAsync("-B");
        // Căn A có giá riêng cho internet: khoản của kỳ vẫn ghi giá chung 200.000, dòng của hộ A là 150.000
        await ReadAsync<FeeItemResponse>(await SetOwnRateAsync(s.Bqt, net.Id, a.ApartmentId, 150_000m, Today));
        await RecordAsync(s, electricity, ThisMonth, (a, 0m, 120m), (b, 0m, 120m));
        var period = await CreatePeriodAsync(s.Accountant, NextMonth, [power.Id, net.Id]);
        var resident = await LoginAsync(factory, s.Roles.Resident, UserRole.CU_DAN);

        await LinkResidentAsync(a, s.Roles.Resident);
        var dueA = await MyDueAsync(resident, period.Id);
        Assert.Equal(BillingPeriodKind.ThuHo, dueA.Kind);
        AssertResidentLine(dueA, power, 120m, 2_375m, 285_000m, RateSource.BacThang);
        AssertResidentLine(dueA, net, 1m, 150_000m, 150_000m, RateSource.GiaRieng);
        Assert.Equal(435_000m, dueA.TotalDue);

        await LinkResidentAsync(b, s.Roles.Resident);
        var dueB = await MyDueAsync(resident, period.Id);
        AssertResidentLine(dueB, power, 120m, 2_375m, 285_000m, RateSource.BacThang);
        AssertResidentLine(dueB, net, 1m, 200_000m, 200_000m, RateSource.Chung);
    }

    [Trait("Acceptance", "V7")]
    [SkippableFact]
    public async Task DebtReport_CanFilterToUtilityFees_WhileTheIncomeReportKeepsItsThreeFeeTypes()
    {
        SkipIfNoDatabase();
        var s = await StartAsync();
        var provider = await CreateProviderAsync(s.Bqt, "D", "Dien", "kWh");
        var power = await CreateFeeAsync(s.Bqt, MeterFee("_DIEN", provider) with { RateMode = RateMode.BacThang, Tiers = Tiers });
        var a = await NewHouseholdAsync("-A");
        await RecordAsync(s, provider, ThisMonth, (a, 0m, 40m));
        var period = await CreatePeriodAsync(s.Accountant, NextMonth, [power.Id]);

        async Task<DebtReportResult> DebtAsync(string filter) => await ReadAsync<DebtReportResult>(await s.Bqt.GetAsync(
            $"/api/bao-cao/thu-cong-no?kyThu={period.Id}{filter}&ho={a.Code}&page=1&pageSize=5"));

        var utility = await DebtAsync("&loaiKhoan=ThuHo");
        Assert.Equal(80_000m, utility.Summary.MustPay);
        Assert.Equal(a.Code, Assert.Single(utility.Rows.Items).ApartmentCode);
        // Kỳ thu hộ không có khoản bắt buộc nào, nên lọc khoản bắt buộc không ra hộ nào
        Assert.Empty((await DebtAsync("&loaiKhoan=BatBuoc")).Rows.Items);
        Assert.Equal(80_000m, (await DebtAsync(string.Empty)).Summary.MustPay);
        Assert.Contains("thu hộ tháng", utility.PeriodLabel);

        // Báo cáo thu chi vẫn chỉ có ba loại khoản: tiền thu hộ không phải doanh thu (G6-8)
        Assert.Equal(["BatBuoc", "TuNguyen", "BaoTriRieng"], (await IncomeAsync(s.Bqt)).FeeTypes);
    }

    // ===== Từ chối =====

    [Trait("Acceptance", "V7")]
    [SkippableFact]
    public async Task TheTwoGroupsOfFees_CannotBeMixed_AndAnEmptyPeriodIsRejected()
    {
        SkipIfNoDatabase();
        var s = await StartAsync();
        var provider = await CreateProviderAsync(s.Bqt, "A", "Dien", "kWh");
        var power = await CreateFeeAsync(s.Bqt, MeterFee("_DIEN", provider) with { RateMode = RateMode.BacThang, Tiers = Tiers });
        var management = await CreateFeeAsync(s.Bqt, Normal("_PHI", CalculationBasis.Ho, "hộ"));
        await NewHouseholdAsync("-A");

        // Khoản thu hộ vào kỳ phí chung cư, khoản thường vào kỳ thu hộ, và trộn cả hai trong một kỳ
        Assert.Contains("kỳ thu hộ", await ErrorAsync(
            await PostPeriodAsync(s.Accountant, NextMonth, [power.Id], kind: BillingPeriodKind.PhiChungCu), HttpStatusCode.BadRequest));
        Assert.Contains("kỳ phí chung cư", await ErrorAsync(
            await PostPeriodAsync(s.Accountant, NextMonth, [management.Id]), HttpStatusCode.BadRequest));
        Assert.Contains("thu hộ", await ErrorAsync(
            await PostPeriodAsync(s.Accountant, NextMonth, [management.Id, power.Id]), HttpStatusCode.BadRequest));
        Assert.Contains("thu hộ", await ErrorAsync(
            await PostPeriodAsync(s.Accountant, NextMonth, [management.Id, power.Id], kind: BillingPeriodKind.PhiChungCu), HttpStatusCode.BadRequest));

        // Kỳ thu hộ lấy đơn giá theo cách đặt giá của khoản: gửi chế độ đơn giá thì bị từ chối
        var withChoice = await s.Accountant.PostAsJsonAsync("/api/ky-thu", new CreateBillingPeriodRequest
        {
            Year = NextMonth.Year, Month = NextMonth.Month, Kind = BillingPeriodKind.ThuHo,
            ChargeDate = NextMonth, DueDate = NextMonth.AddDays(19), FeeItemIds = [power.Id],
            RateChoices = [new FeeRateChoiceRequest { FeeItemId = power.Id, Mode = RateMode.Chung }]
        }, Json);
        Assert.Contains("không chọn đơn giá", await ErrorAsync(withChoice, HttpStatusCode.BadRequest));

        // Loại kỳ lạ không đọc được
        var unknownKind = await s.Accountant.PostAsync("/api/ky-thu", JsonContent.Create(new
        {
            year = NextMonth.Year, month = NextMonth.Month, kind = "Khac", chargeDate = NextMonth, dueDate = NextMonth.AddDays(19),
            feeItemIds = new[] { power.Id }
        }, options: Json));
        Assert.Equal(HttpStatusCode.BadRequest, unknownKind.StatusCode);

        // Chưa hộ nào có chỉ số: kỳ trống bị từ chối, nêu rõ tháng tiêu thụ
        var empty = await ErrorAsync(await PostPeriodAsync(s.Accountant, NextMonth, [power.Id]), HttpStatusCode.BadRequest);
        Assert.Contains($"tháng tiêu thụ {ThisMonth.Month:00}/{ThisMonth.Year}", empty);
        Assert.Equal(0, await PeriodCountAsync(NextMonth));
    }

    [Trait("Acceptance", "V3")]
    [SkippableFact]
    public async Task SupplementIsOnlyForUtilityPeriods_AndNeverForUnknownOnes()
    {
        SkipIfNoDatabase();
        var s = await StartAsync();
        var management = await CreateFeeAsync(s.Bqt, Normal("_PHI", CalculationBasis.Ho, "hộ"));
        await NewHouseholdAsync("-A");
        var common = await CreatePeriodAsync(s.Accountant, NextMonth, [management.Id], kind: BillingPeriodKind.PhiChungCu);

        Assert.Contains("kỳ thu hộ", await ErrorAsync(
            await s.Accountant.PostAsync($"/api/ky-thu/{common.Id}/bo-sung", null), HttpStatusCode.BadRequest));
        Assert.Equal(HttpStatusCode.NotFound, (await s.Accountant.PostAsync("/api/ky-thu/999999/bo-sung", null)).StatusCode);
    }

    [Trait("Acceptance", "V9")]
    [SkippableFact]
    public async Task Accountant_CanCreateAndSupplement_ResidentAndAnonymousCannot()
    {
        SkipIfNoDatabase();
        var s = await StartAsync();
        var resident = await LoginAsync(factory, s.Roles.Resident, UserRole.CU_DAN);
        var anonymous = ServicesTestSupport.NewBrowserOf(factory);
        var provider = await CreateProviderAsync(s.Bqt, "A", "Dien", "kWh");
        var power = await CreateFeeAsync(s.Bqt, MeterFee("_DIEN", provider) with { RateMode = RateMode.BacThang, Tiers = Tiers });
        var a = await NewHouseholdAsync("-A");
        var b = await NewHouseholdAsync("-B");
        await RecordAsync(s, provider, ThisMonth, (a, 0m, 40m));

        Assert.Equal(HttpStatusCode.Forbidden, (await PostPeriodAsync(resident, NextMonth, [power.Id])).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await PostPeriodAsync(anonymous, NextMonth, [power.Id])).StatusCode);
        Assert.Equal(0, await PeriodCountAsync(NextMonth));

        var period = await CreatePeriodAsync(s.Accountant, NextMonth, [power.Id]);
        await RecordAsync(s, provider, ThisMonth, (b, 0m, 10m));
        Assert.Equal(HttpStatusCode.Forbidden, (await resident.PostAsync($"/api/ky-thu/{period.Id}/bo-sung", null)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await anonymous.PostAsync($"/api/ky-thu/{period.Id}/bo-sung", null)).StatusCode);
        Assert.Equal(1, await DbLineCountAsync(period.Id));

        await ReadAsync<BillingPeriodResponse>(await s.Accountant.PostAsync($"/api/ky-thu/{period.Id}/bo-sung", null));
        Assert.Equal(2, await DbLineCountAsync(period.Id));
    }

    [Trait("Acceptance", "V8")]
    [SkippableFact]
    public async Task WhenServicesTurnedOff_UtilityPeriodsAndSupplementsReturnFeatureUnavailable_AndStoreNothing()
    {
        SkipIfNoDatabase();
        var s = await StartAsync();
        var provider = await CreateProviderAsync(s.Bqt, "A", "Dien", "kWh");
        var power = await CreateFeeAsync(s.Bqt, MeterFee("_DIEN", provider) with { RateMode = RateMode.BacThang, Tiers = Tiers });
        var a = await NewHouseholdAsync("-A");
        var b = await NewHouseholdAsync("-B");
        await RecordAsync(s, provider, ThisMonth, (a, 0m, 40m));
        var period = await CreatePeriodAsync(s.Accountant, NextMonth, [power.Id]);
        await RecordAsync(s, provider, ThisMonth, (b, 0m, 10m));
        await using var off = ServicesTestSupport.WithServicesV2(factory, enabled: false);
        var accountant = await LoginAsync(off, s.Roles.Accountant, UserRole.KE_TOAN);

        await AssertUnavailableAsync(await PostPeriodAsync(accountant, ThisMonth, [power.Id]));
        await AssertUnavailableAsync(await accountant.PostAsync($"/api/ky-thu/{period.Id}/bo-sung", null));

        Assert.Equal(0, await PeriodCountAsync(ThisMonth));
        Assert.Equal(1, await DbLineCountAsync(period.Id));
    }

    // ===== Ràng buộc DB =====

    [Trait("Acceptance", "V7")]
    [SkippableFact]
    public async Task TheDatabase_DefaultsOldPeriodsToCommonFees_RejectsUnknownKinds_AndAllowsOnePerKindAndMonth()
    {
        SkipIfNoDatabase();
        var s = await StartAsync();

        // Kỳ lập kiểu cũ, không có cột loại kỳ, là kỳ phí chung cư (như các kỳ đã lập trước migration)
        var oldStyle = await ScalarAsync(
            "INSERT INTO billing_periods (\"Year\", \"Month\", \"ChargeDate\", \"DueDate\", \"CreatedById\", \"CreatedAt\") " +
            $"VALUES (2019, 7, '2019-07-01', '2019-07-20', {s.Roles.Bqt.Id}, now()) RETURNING \"Id\"");
        _periodIds.Add((int)oldStyle);
        Assert.Equal("PhiChungCu", await RawKindAsync((int)oldStyle));

        await AssertRejectedAsync(Period(2019, 7, BillingPeriodKind.PhiChungCu, s), "IX_billing_periods_Year_Month_Kind");
        var utility = Period(2019, 7, BillingPeriodKind.ThuHo, s);
        await InsertAsync(utility);
        _periodIds.Add(utility.Id);
        await AssertRejectedAsync(Period(2019, 7, BillingPeriodKind.ThuHo, s), "IX_billing_periods_Year_Month_Kind");

        var error = await Assert.ThrowsAsync<PostgresException>(() => ScalarAsync(
            $"UPDATE billing_periods SET \"Kind\" = 'Khac' WHERE \"Id\" = {utility.Id} RETURNING \"Id\""));
        Assert.Equal("ck_billing_periods_kind", error.ConstraintName);
    }

    // ===== Hàm hỗ trợ =====

    private sealed record Actors(HttpClient Bqt, HttpClient Accountant, ServiceRoles Roles);

    private sealed record Household(int HouseholdId, int ApartmentId, string Code);

    private static void SkipIfNoDatabase() =>
        Skip.If(BlueMoonAppFactory.ConnectionString is null, BlueMoonAppFactory.SkipReason);

    private static Task<HttpClient> LoginAsync(WebApplicationFactory<Program> app, AppUserEntity user, UserRole role) =>
        ServicesTestSupport.LoginAsync(app, user, role, TestAccounts.Password);

    private async Task<Actors> StartAsync()
    {
        var roles = await ServicesTestSupport.SeedRolesAsync(_accounts, "ub");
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

    private async Task<ServiceProviderResponse> CreateProviderAsync(HttpClient bqt, string suffix, string type, string unit) =>
        await ReadAsync<ServiceProviderResponse>(await bqt.PostAsJsonAsync("/api/dien-nuoc",
            new { name = $"{_tag} {suffix}", serviceType = type, unit }, Json));

    /// <summary>Khoản thu hộ hợp lệ của nhà cung cấp: điện, nước theo chỉ số, internet theo hộ; giá chung 2.000.</summary>
    private CreateFeeItemRequest MeterFee(string suffix, ServiceProviderResponse provider) => new()
    {
        Code = _tag + suffix,
        Name = "Thu hộ kiểm thử",
        FeeType = FeeType.ThuHo,
        FeeScope = FeeScope.Chung,
        FeeCycle = FeeCycle.Thang,
        CalculationBasis = provider.ServiceType == UtilityServiceType.Internet ? CalculationBasis.Ho : CalculationBasis.ChiSo,
        ServiceProviderId = provider.Id,
        Unit = provider.Unit,
        RateMode = RateMode.Chung,
        Rate = 2_000m,
        EffectiveFrom = Today
    };

    /// <summary>Khoản bắt buộc toàn chung cư, hàng tháng, giá chung 7.000.</summary>
    private CreateFeeItemRequest Normal(string suffix, CalculationBasis basis, string unit) => new()
    {
        Code = _tag + suffix,
        Name = "Khoản thường kiểm thử",
        FeeType = FeeType.BatBuoc,
        FeeScope = FeeScope.Chung,
        FeeCycle = FeeCycle.Thang,
        CalculationBasis = basis,
        Unit = unit,
        RateMode = RateMode.Chung,
        Rate = 7_000m,
        EffectiveFrom = Today
    };

    private static async Task<FeeItemResponse> CreateFeeAsync(HttpClient client, CreateFeeItemRequest request) =>
        await ReadAsync<FeeItemResponse>(await client.PostAsJsonAsync("/api/khoan-thu", request, Json), HttpStatusCode.Created);

    private static Task<HttpResponseMessage> SetOwnRateAsync(HttpClient client, int feeItemId, int apartmentId, decimal rate, DateOnly from) =>
        client.PostAsJsonAsync($"/api/khoan-thu/{feeItemId}/gia-rieng",
            new SetApartmentRateRequest { ApartmentId = apartmentId, Rate = rate, EffectiveFrom = from }, Json);

    /// <summary>Kế toán nhập chỉ số của nhiều hộ cho một tháng tiêu thụ (qua API chỉ số của PR 1).</summary>
    private async Task RecordAsync(Actors s, ServiceProviderResponse provider, DateOnly month, params (Household H, decimal? Previous, decimal Current)[] rows)
    {
        var readings = rows.Select(r => new { householdId = r.H.HouseholdId, previousReading = r.Previous, currentReading = (decimal?)r.Current });
        await ReadAsync<List<UtilityUsageResponse>>(await s.Accountant.PostAsJsonAsync("/api/dien-nuoc/chi-so",
            new { providerId = provider.Id, year = month.Year, month = month.Month, readings }, Json));
    }

    private static CreateBillingPeriodRequest PeriodRequest(
        DateOnly month, int[] feeItemIds, TargetedFeeItemRequest[]? targets, BillingPeriodKind kind) => new()
    {
        Year = month.Year,
        Month = month.Month,
        Kind = kind,
        // Giá của test có hiệu lực từ hôm nay, nên kỳ của tháng này tính phí hôm nay, kỳ tháng sau tính phí ngày 1
        ChargeDate = month == ThisMonth ? Today : month,
        DueDate = new DateOnly(month.Year, month.Month, DateTime.DaysInMonth(month.Year, month.Month)),
        FeeItemIds = feeItemIds,
        TargetedFeeItems = targets ?? []
    };

    private static Task<HttpResponseMessage> PostPeriodAsync(
        HttpClient client, DateOnly month, int[] feeItemIds, TargetedFeeItemRequest[]? targets = null,
        BillingPeriodKind kind = BillingPeriodKind.ThuHo) =>
        client.PostAsJsonAsync("/api/ky-thu", PeriodRequest(month, feeItemIds, targets, kind), Json);

    private async Task<BillingPeriodResponse> CreatePeriodAsync(
        HttpClient client, DateOnly month, int[] feeItemIds, TargetedFeeItemRequest[]? targets = null,
        BillingPeriodKind kind = BillingPeriodKind.ThuHo)
    {
        var response = await PostPeriodAsync(client, month, feeItemIds, targets, kind);
        var body = await response.Content.ReadAsStringAsync();
        Assert.True(response.StatusCode is HttpStatusCode.Created, $"{(int)response.StatusCode}: {body}");
        var period = JsonSerializer.Deserialize<BillingPeriodResponse>(body, Json)!;
        if (!_periodIds.Contains(period.Id)) _periodIds.Add(period.Id);
        return period;
    }

    private static void AssertLine(
        BillingPeriodResponse period, Household household, FeeItemResponse fee,
        decimal quantity, decimal rate, decimal amount, RateSource source)
    {
        var line = period.Households.Single(h => h.ApartmentCode == household.Code).Lines.Single(l => l.FeeItemId == fee.Id);
        Assert.Equal((quantity, rate, amount, source), (line.Quantity, line.Rate, line.Amount, line.RateSource));
    }

    private IEnumerable<PendingHouseholdResponse> Mine(IEnumerable<PendingHouseholdResponse> rows) =>
        rows.Where(h => h.ApartmentCode.StartsWith(_tag));

    private async Task<HouseholdCollectionResponse> CollectionRowAsync(HttpClient client, int periodId, string apartmentCode)
    {
        var collection = await ReadAsync<PeriodCollectionResponse>(await client.GetAsync($"/api/thu-tien/ky-thu/{periodId}"));
        return collection.Households.Single(h => h.ApartmentCode == apartmentCode);
    }

    private static async Task<ResidentDueResponse> MyDueAsync(HttpClient resident, int periodId) =>
        Assert.Single(await ReadAsync<List<ResidentDueResponse>>(await resident.GetAsync("/api/cu-dan/khoan-can-dong")),
            d => d.BillingPeriodId == periodId);

    private static void AssertResidentLine(
        ResidentDueResponse due, FeeItemResponse fee, decimal quantity, decimal rate, decimal amount, RateSource source)
    {
        var line = due.Lines.Single(l => l.FeeItemId == fee.Id);
        Assert.Equal((quantity, rate, amount, source), (line.Quantity, line.Rate, line.Amount, line.RateSource));
        // Cư dân kiểm được: số lượng × đơn giá hiện trên màn hình ra đúng số tiền
        Assert.Equal(amount, Math.Round(line.Quantity * line.Rate, 0, MidpointRounding.AwayFromZero));
    }

    /// <summary>Gắn tài khoản cư dân vào nhân khẩu của hộ (gỡ khỏi hộ khác trước, vì mỗi tài khoản chỉ gắn một nhân khẩu).</summary>
    private async Task LinkResidentAsync(Household household, AppUserEntity user)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        await db.Residents.Where(r => r.UserId == user.Id).ExecuteUpdateAsync(u => u.SetProperty(r => r.UserId, (int?)null));
        await db.Residents.Where(r => r.HouseholdId == household.HouseholdId)
            .ExecuteUpdateAsync(u => u.SetProperty(r => r.UserId, (int?)user.Id));
    }

    private static async Task<IncomeReportResult> IncomeAsync(HttpClient client)
    {
        var today = DateOnly.FromDateTime(DateTime.UtcNow.AddHours(7)).ToString("yyyy-MM-dd");
        return await ReadAsync<IncomeReportResult>(await client.GetAsync(
            $"/api/bao-cao/thu-chi?ky=Thang&from={today}&to={today}&page=1&pageSize=5"));
    }

    private async Task AddPaymentAsync(int periodId, int householdId, decimal amount, int recordedById) =>
        await InsertAsync(new PaymentEntity
        {
            BillingPeriodId = periodId,
            HouseholdId = householdId,
            Amount = amount,
            Method = PaymentMethod.TienMat,
            PaidAt = DateTimeOffset.UtcNow,
            RecordedAt = DateTimeOffset.UtcNow,
            RecordedById = recordedById
        });

    private BillingPeriodEntity Period(int year, int month, BillingPeriodKind kind, Actors s) => new()
    {
        Year = year,
        Month = month,
        Kind = kind,
        ChargeDate = new DateOnly(year, month, 1),
        DueDate = new DateOnly(year, month, 20),
        CreatedById = s.Roles.Bqt.Id,
        CreatedAt = DateTimeOffset.UtcNow
    };

    /// <summary>Số kỳ thu của tháng có khoản thu của test (kỳ phí chung cư và kỳ thu hộ tính riêng).</summary>
    private async Task<int> PeriodCountAsync(DateOnly month) =>
        (int)await ScalarAsync(
            "SELECT count(DISTINCT p.\"Id\") FROM billing_period_items i JOIN billing_periods p ON p.\"Id\" = i.\"BillingPeriodId\" " +
            $"JOIN fee_items f ON f.\"Id\" = i.\"FeeItemId\" WHERE p.\"Year\" = {month.Year} AND p.\"Month\" = {month.Month} " +
            $"AND f.\"Code\" LIKE '{_tag}%'");

    private async Task<int> DbLineCountAsync(int periodId) =>
        (int)await ScalarAsync(
            $"SELECT count(*) FROM receivables r JOIN billing_period_items i ON i.\"Id\" = r.\"BillingPeriodItemId\" WHERE i.\"BillingPeriodId\" = {periodId}");

    private static async Task<string> RawKindAsync(int periodId)
    {
        await using var connection = new NpgsqlConnection(BlueMoonAppFactory.ConnectionString);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand($"SELECT \"Kind\" FROM billing_periods WHERE \"Id\" = {periodId}", connection);
        return (string)(await command.ExecuteScalarAsync())!;
    }

    private static async Task<long> ScalarAsync(string sql)
    {
        await using var connection = new NpgsqlConnection(BlueMoonAppFactory.ConnectionString);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand(sql, connection);
        return Convert.ToInt64(await command.ExecuteScalarAsync());
    }

    /// <summary>Thêm thẳng một căn hộ có hộ vào DB (chuẩn bị dữ liệu).</summary>
    private async Task<Household> NewHouseholdAsync(string suffix, ApartmentType type = ApartmentType.CanHo)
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
            Type = type,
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
        return new(apartment.Household.Id, apartment.Id, apartment.Code);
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

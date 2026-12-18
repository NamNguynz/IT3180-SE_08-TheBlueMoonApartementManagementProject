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
/// Khoản thu hộ điện, nước, internet và đơn giá của chúng trên app và PostgreSQL thật (PBI-040; AC-007, AC-013; G6-3, G6-4,
/// G6-12, G6-13, G6-17): ba cách đặt giá, đổi cách tính có ngày hiệu lực, giá riêng của căn, thứ tự ưu tiên, ràng buộc DB,
/// phân quyền, cổng cờ ServicesV2, và khoản thu hộ chưa lập được vào kỳ phí chung cư.
/// Mọi nhà cung cấp, khoản thu, căn hộ của test có tiền tố riêng và bị xóa khi xong.
/// Cần PostgreSQL: đặt BLUEMOON_TEST_CONNECTION, nếu không các test sẽ bị skip.
/// </summary>
[Collection(SequentialDatabaseCollection.Name)]
[Trait("PBI", "PBI-040")]
public class UtilityFeeApiTests(BlueMoonAppFactory factory) : IClassFixture<BlueMoonAppFactory>, IAsyncLifetime
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter() }
    };

    // App dùng TimeProvider.System cho nghiệp vụ, nên "hôm nay" là ngày thật của máy chạy test
    private static DateOnly Today => DateOnly.FromDateTime(DateTime.Now);
    private static DateOnly Day(int offset) => Today.AddDays(offset);

    private readonly TestAccounts _accounts = new(factory);
    private readonly string _tag = "UF" + Guid.NewGuid().ToString("N")[..6].ToUpperInvariant();
    private readonly List<int> _periodIds = [];

    public Task InitializeAsync() => Task.CompletedTask;

    public async Task DisposeAsync()
    {
        if (BlueMoonAppFactory.ConnectionString is null) return;

        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            // Kỳ thu giữ khóa tới khoản thu và hộ; đơn giá giữ khóa tới khoản thu; khoản thu giữ khóa tới nhà cung cấp
            await db.BillingPeriods.Where(p => _periodIds.Contains(p.Id)).ExecuteDeleteAsync();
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

    // ===== Tạo khoản thu hộ theo từng cách đặt giá =====

    [Trait("Acceptance", "V2")]
    [Trait("Acceptance", "V11")]
    [SkippableFact]
    public async Task CreateElectricityWithTiers_StoresSortedTiers_AndAudits()
    {
        SkipIfNoDatabase();
        var bqt = await StartBqtAsync();
        var provider = await CreateProviderAsync(bqt, "A", "Dien", "kWh");
        var mark = await _accounts.LastLogIdAsync();

        // Gửi các bậc không theo thứ tự: server xếp theo mức "từ"
        var created = await CreateFeeAsync(bqt, MeterFee("_DIEN", provider) with
        {
            RateMode = RateMode.BacThang,
            Tiers = [Tiers[2], Tiers[0], Tiers[1]]
        });

        Assert.Equal((FeeType.ThuHo, CalculationBasis.ChiSo, RateMode.BacThang, provider.Id, provider.Name),
            (created.FeeType, created.CalculationBasis, created.RateMode, created.ServiceProviderId, created.ServiceProviderName));
        Assert.Empty(created.Rates);
        Assert.Equal([(0m, (decimal?)50m, 2_000m), (50m, 100m, 2_500m), (100m, null, 3_000m)],
            created.TierRates!.Select(t => (t.FromQty, t.ToQty, t.Rate)));
        Assert.All(created.TierRates!, t => Assert.Equal((Today, (DateOnly?)null), (t.EffectiveFrom, t.EffectiveTo)));
        Assert.Equal(("ThuHo", "ChiSo", "BacThang", provider.Id), await RawFeeAsync(created.Id));

        var log = Assert.Single(await _accounts.LogsAfterAsync(mark), l => l.Action == AuditAction.CreateFeeItem);
        Assert.Equal(created.Id.ToString(), log.Target);
        Assert.Contains("bậc thang", log.Detail);
        var listed = await ReadAsync<List<FeeItemResponse>>(await bqt.GetAsync("/api/khoan-thu"));
        Assert.Equal(provider.Name, Assert.Single(listed, f => f.Id == created.Id).ServiceProviderName);
    }

    [Trait("Acceptance", "V2")]
    [SkippableFact]
    public async Task CreateWaterByApartmentType_AndInternetAsAPackage()
    {
        SkipIfNoDatabase();
        var bqt = await StartBqtAsync();
        var water = await CreateProviderAsync(bqt, "N", "Nuoc", "m³");
        var internet = await CreateProviderAsync(bqt, "I", "Internet", "gói");
        var internetTyped = await CreateProviderAsync(bqt, "I2", "Internet", "gói");

        var byType = await CreateFeeAsync(bqt, MeterFee("_NUOC", water) with
        {
            RateMode = RateMode.TheoLoai,
            TypeRates = TypeRates
        });
        var package = await CreateFeeAsync(bqt, MeterFee("_NET", internet) with { Rate = 200_000m });
        var packageByType = await CreateFeeAsync(bqt, MeterFee("_NET2", internetTyped) with
        {
            RateMode = RateMode.TheoLoai,
            TypeRates = TypeRates
        });

        Assert.Equal(3, byType.TypeRates.Count);
        Assert.Equal((CalculationBasis.Ho, RateMode.Chung, 200_000m),
            (package.CalculationBasis, package.RateMode, Assert.Single(package.Rates).Rate));
        Assert.Equal((CalculationBasis.Ho, RateMode.TheoLoai), (packageByType.CalculationBasis, packageByType.RateMode));
    }

    [Trait("Acceptance", "V6")]
    [SkippableFact]
    public async Task CreateUtilityFee_InvalidData_IsRejected_AndNothingIsStored()
    {
        SkipIfNoDatabase();
        var bqt = await StartBqtAsync();
        var electricity = await CreateProviderAsync(bqt, "A", "Dien", "kWh");
        var internet = await CreateProviderAsync(bqt, "I", "Internet", "gói");
        var stopped = await CreateProviderAsync(bqt, "S", "Dien", "kWh");
        await ReadAsync<ServiceProviderResponse>(await bqt.PutAsJsonAsync($"/api/dien-nuoc/{stopped.Id}",
            new { name = stopped.Name, phone = (string?)null, bankAccount = (string?)null, unit = "kWh", isActive = false }, Json));

        var valid = MeterFee("_X", electricity);
        var net = MeterFee("_Y", internet) with { Rate = 200_000m };
        FeeTierRequest[] Of(params (decimal From, decimal? To, decimal Rate)[] tiers) =>
            tiers.Select(t => new FeeTierRequest { FromQty = t.From, ToQty = t.To, Rate = t.Rate }).ToArray();
        var tiered = valid with { RateMode = RateMode.BacThang, Tiers = Tiers };

        var cases = new (string Case, CreateFeeItemRequest Request)[]
        {
            ("thiếu nhà cung cấp", valid with { ServiceProviderId = null }),
            ("nhà cung cấp không tồn tại", valid with { ServiceProviderId = 999_999 }),
            ("nhà cung cấp đã ngừng", valid with { ServiceProviderId = stopped.Id }),
            ("chỉ định hộ", valid with { FeeScope = FeeScope.ChiDinh }),
            ("thu theo năm", valid with { FeeCycle = FeeCycle.Nam }),
            ("điện tính theo hộ", valid with { CalculationBasis = CalculationBasis.Ho }),
            ("internet tính theo chỉ số", net with { CalculationBasis = CalculationBasis.ChiSo }),
            ("sai đơn vị", valid with { Unit = "m³" }),
            ("giá chung bằng 0", valid with { Rate = 0m }),
            ("hiệu lực trước hôm nay", valid with { EffectiveFrom = Day(-1) }),
            ("bậc thang không có bậc", valid with { RateMode = RateMode.BacThang }),
            ("bậc đầu không từ 0", tiered with { Tiers = Of((10, 50, 2_000m), (50, null, 2_500m)) }),
            ("bậc bị hở", tiered with { Tiers = Of((0, 50, 2_000m), (60, null, 2_500m)) }),
            ("bậc bị chồng", tiered with { Tiers = Of((0, 50, 2_000m), (40, null, 2_500m)) }),
            ("bậc cuối có giới hạn", tiered with { Tiers = Of((0, 50, 2_000m), (50, 100, 2_500m)) }),
            ("bậc giữa không giới hạn", tiered with { Tiers = Of((0, null, 2_000m), (50, null, 2_500m)) }),
            ("mức đến không lớn hơn mức từ", tiered with { Tiers = Of((0, 0, 2_000m), (0, null, 2_500m)) }),
            ("bậc có giá 0", tiered with { Tiers = Of((0, 50, 0m), (50, null, 2_500m)) }),
            ("quá 10 bậc", tiered with
            {
                Tiers = [.. Enumerable.Range(0, 10).Select(i => new FeeTierRequest { FromQty = i * 10, ToQty = i * 10 + 10, Rate = 1_000m }),
                    new FeeTierRequest { FromQty = 100, Rate = 1_000m }]
            }),
            ("vừa bậc thang vừa theo loại", tiered with { TypeRates = TypeRates }),
            ("theo loại mà có bậc", valid with { RateMode = RateMode.TheoLoai, TypeRates = TypeRates, Tiers = Tiers }),
            ("theo loại thiếu một loại", valid with { RateMode = RateMode.TheoLoai, TypeRates = TypeRates[..2] }),
            ("giá chung mà có bậc", valid with { Tiers = Tiers }),
            ("internet bậc thang", net with { RateMode = RateMode.BacThang, Tiers = Tiers }),
            ("cách đặt giá lạ", valid with { RateMode = (RateMode)9 }),
            ("khoản bắt buộc gắn nhà cung cấp", valid with { FeeType = FeeType.BatBuoc }),
            ("cơ sở chỉ số ở khoản bắt buộc", valid with { FeeType = FeeType.BatBuoc, ServiceProviderId = null }),
            ("bậc thang ở khoản diện tích", Normal("_Z", CalculationBasis.DienTich, "m²") with
            {
                RateMode = RateMode.BacThang,
                Tiers = Tiers
            })
        };

        foreach (var (label, request) in cases)
        {
            var response = await PostFeeAsync(bqt, request);
            var body = await response.Content.ReadAsStringAsync();
            Assert.True(response.StatusCode == HttpStatusCode.BadRequest, $"{label}: {(int)response.StatusCode} {body}");
        }
        Assert.Equal(0, await OwnFeeCountAsync());

        await CreateFeeAsync(bqt, valid);
        // Mỗi nhà cung cấp một khoản thu
        var second = await PostFeeAsync(bqt, valid with { Code = _tag + "_X2" });
        Assert.Equal(HttpStatusCode.Conflict, second.StatusCode);
        Assert.Equal(1, await OwnFeeCountAsync());
    }

    [Trait("Acceptance", "V6")]
    [SkippableFact]
    public async Task ProviderUnit_CannotChangeOnceItHasAFeeItem()
    {
        SkipIfNoDatabase();
        var bqt = await StartBqtAsync();
        var provider = await CreateProviderAsync(bqt, "A", "Dien", "kWh");
        object Update(string unit, string? name = null) => new
        {
            name = name ?? provider.Name, phone = (string?)null, bankAccount = (string?)null, unit, isActive = true
        };

        var before = await bqt.PutAsJsonAsync($"/api/dien-nuoc/{provider.Id}", Update("số"), Json);
        Assert.Equal(HttpStatusCode.OK, before.StatusCode);
        await bqt.PutAsJsonAsync($"/api/dien-nuoc/{provider.Id}", Update("kWh"), Json);
        await CreateFeeAsync(bqt, MeterFee("_DIEN", provider));

        var blocked = await bqt.PutAsJsonAsync($"/api/dien-nuoc/{provider.Id}", Update("số"), Json);
        Assert.Equal(HttpStatusCode.Conflict, blocked.StatusCode);
        var renamed = await bqt.PutAsJsonAsync($"/api/dien-nuoc/{provider.Id}", Update("kWh", provider.Name + " mới"), Json);
        Assert.Equal(HttpStatusCode.OK, renamed.StatusCode);
    }

    // ===== Đổi cách tính, thứ tự ưu tiên =====

    [Trait("Acceptance", "V2")]
    [SkippableFact]
    public async Task ChangingTheMethod_ClosesThePreviousPrice_AndTheAppliedPriceFollowsTheDates()
    {
        SkipIfNoDatabase();
        var bqt = await StartBqtAsync();
        var provider = await CreateProviderAsync(bqt, "A", "Dien", "kWh");
        var apartment = await NewApartmentAsync("-1");
        var fee = await CreateFeeAsync(bqt, MeterFee("_DIEN", provider));
        var mark = await _accounts.LastLogIdAsync();

        Assert.Equal((RateSource.Chung, 2_000m), await AppliedAsync(bqt, fee.Id, apartment.Id, Day(0)));

        var tiered = await ReadAsync<FeeItemResponse>(await bqt.PostAsJsonAsync($"/api/khoan-thu/{fee.Id}/don-gia",
            new ChangeRateRequest { RateMode = RateMode.BacThang, Tiers = Tiers, EffectiveFrom = Day(1) }, Json));
        Assert.Equal(RateMode.BacThang, tiered.RateMode);
        Assert.Equal(Day(1), Assert.Single(tiered.Rates).EffectiveTo);
        Assert.Equal(3, tiered.TierRates!.Count(t => t.EffectiveFrom == Day(1) && t.EffectiveTo is null));

        Assert.Equal((RateSource.Chung, 2_000m), await AppliedAsync(bqt, fee.Id, apartment.Id, Day(0)));
        var onTiers = await ReadAsync<AppliedPriceResponse>(
            await bqt.GetAsync(AppliedUrl(fee.Id, apartment.Id, Day(1))));
        Assert.Equal(RateSource.BacThang, onTiers.Source);
        Assert.Null(onTiers.Rate);
        Assert.Equal([0m, 50m, 100m], onTiers.Tiers!.Select(t => t.FromQty));

        var typed = await ReadAsync<FeeItemResponse>(await bqt.PostAsJsonAsync($"/api/khoan-thu/{fee.Id}/don-gia",
            new ChangeRateRequest { RateMode = RateMode.TheoLoai, TypeRates = TypeRates, EffectiveFrom = Day(2) }, Json));
        Assert.Equal(RateMode.TheoLoai, typed.RateMode);
        Assert.All(typed.TierRates!, t => Assert.Equal((DateOnly?)Day(2), t.EffectiveTo));
        Assert.Equal(RateSource.BacThang, (await AppliedAsync(bqt, fee.Id, apartment.Id, Day(1))).Source);
        Assert.Equal((RateSource.TheoLoai, 15_000m), await AppliedAsync(bqt, fee.Id, apartment.Id, Day(2)));

        // Không đổi được về ngày không sau đơn giá hiện tại, hay về quá khứ
        var sameDay = await bqt.PostAsJsonAsync($"/api/khoan-thu/{fee.Id}/don-gia",
            new ChangeRateRequest { Rate = 2_100m, EffectiveFrom = Day(2) }, Json);
        Assert.Equal(HttpStatusCode.Conflict, sameDay.StatusCode);
        var past = await bqt.PostAsJsonAsync($"/api/khoan-thu/{fee.Id}/don-gia",
            new ChangeRateRequest { Rate = 2_100m, EffectiveFrom = Day(-1) }, Json);
        Assert.Equal(HttpStatusCode.BadRequest, past.StatusCode);

        var log = Assert.Single(await _accounts.LogsAfterAsync(mark), l => l.Detail!.Contains("bậc thang"));
        Assert.Equal(AuditAction.ChangeRate, log.Action);
        Assert.Contains("0–50: 2,000", log.Detail!.Replace(".", ","));
    }

    [Trait("Acceptance", "V6")]
    [SkippableFact]
    public async Task ChangeRate_RejectsMethodsThatDoNotFitTheFee()
    {
        SkipIfNoDatabase();
        var bqt = await StartBqtAsync();
        var internet = await CreateProviderAsync(bqt, "I", "Internet", "gói");
        var package = await CreateFeeAsync(bqt, MeterFee("_NET", internet) with { Rate = 200_000m });
        var area = await CreateFeeAsync(bqt, Normal("_DV", CalculationBasis.DienTich, "m²"));

        var internetTiers = await bqt.PostAsJsonAsync($"/api/khoan-thu/{package.Id}/don-gia",
            new ChangeRateRequest { RateMode = RateMode.BacThang, Tiers = Tiers, EffectiveFrom = Day(1) }, Json);
        var areaTiers = await bqt.PostAsJsonAsync($"/api/khoan-thu/{area.Id}/don-gia",
            new ChangeRateRequest { RateMode = RateMode.BacThang, Tiers = Tiers, EffectiveFrom = Day(1) }, Json);

        Assert.Equal(HttpStatusCode.BadRequest, internetTiers.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, areaTiers.StatusCode);
        var listed = await ReadAsync<List<FeeItemResponse>>(await bqt.GetAsync("/api/khoan-thu"));
        Assert.All(new[] { package.Id, area.Id }, id =>
        {
            var fee = Assert.Single(listed, f => f.Id == id);
            Assert.Equal((RateMode.Chung, 0), (fee.RateMode, fee.TierRates!.Count));
            Assert.Null(Assert.Single(fee.Rates).EffectiveTo);
        });
    }

    [Trait("Acceptance", "V2")]
    [SkippableFact]
    public async Task ApartmentRate_OverridesTheFeeMethod_AndStoppingItFallsBack()
    {
        SkipIfNoDatabase();
        var bqt = await StartBqtAsync();
        var provider = await CreateProviderAsync(bqt, "A", "Dien", "kWh");
        var fee = await CreateFeeAsync(bqt, MeterFee("_DIEN", provider) with { RateMode = RateMode.BacThang, Tiers = Tiers });
        var area = await CreateFeeAsync(bqt, Normal("_DV", CalculationBasis.DienTich, "m²"));
        var a = await NewApartmentAsync("-1");
        var b = await NewApartmentAsync("-2");
        var mark = await _accounts.LastLogIdAsync();

        var first = await ReadAsync<FeeItemResponse>(await SetOwnRateAsync(bqt, fee.Id, a.Id, 2_200m, Day(0)));
        var row = Assert.Single(first.ApartmentRates!);
        Assert.Equal((a.Id, a.Code, 2_200m), (row.ApartmentId, row.ApartmentCode, row.Rate));
        Assert.Equal((RateSource.GiaRieng, 2_200m), await AppliedAsync(bqt, fee.Id, a.Id, Day(0)));
        Assert.Equal(RateSource.BacThang, (await AppliedAsync(bqt, fee.Id, b.Id, Day(0))).Source);

        // Giá mới thay giá cũ từ ngày hiệu lực mới; giá cũ đóng lại, lịch sử giữ nguyên
        var replaced = await ReadAsync<FeeItemResponse>(await SetOwnRateAsync(bqt, fee.Id, a.Id, 2_300m, Day(1)));
        Assert.Equal(2, replaced.ApartmentRates!.Count);
        Assert.Equal((DateOnly?)Day(1), replaced.ApartmentRates.Single(r => r.Rate == 2_200m).EffectiveTo);
        Assert.Equal((RateSource.GiaRieng, 2_200m), await AppliedAsync(bqt, fee.Id, a.Id, Day(0)));
        Assert.Equal((RateSource.GiaRieng, 2_300m), await AppliedAsync(bqt, fee.Id, a.Id, Day(1)));

        var stopped = await ReadAsync<FeeItemResponse>(await StopOwnRateAsync(bqt, fee.Id, a.Id, Day(3)));
        Assert.Equal((DateOnly?)Day(3), stopped.ApartmentRates!.Single(r => r.Rate == 2_300m).EffectiveTo);
        Assert.Equal((RateSource.GiaRieng, 2_300m), await AppliedAsync(bqt, fee.Id, a.Id, Day(2)));
        Assert.Equal(RateSource.BacThang, (await AppliedAsync(bqt, fee.Id, a.Id, Day(3))).Source);

        async Task AssertStatusAsync(Task<HttpResponseMessage> call, HttpStatusCode expected, string label)
        {
            var response = await call;
            Assert.True(response.StatusCode == expected, $"{label}: {(int)response.StatusCode} {await response.Content.ReadAsStringAsync()}");
        }
        await AssertStatusAsync(SetOwnRateAsync(bqt, fee.Id, 999_999, 2_000m, Day(1)), HttpStatusCode.BadRequest, "căn hộ không tồn tại");
        await AssertStatusAsync(SetOwnRateAsync(bqt, fee.Id, b.Id, 0m, Day(0)), HttpStatusCode.BadRequest, "giá 0");
        await AssertStatusAsync(SetOwnRateAsync(bqt, fee.Id, b.Id, 2_000m, Day(-1)), HttpStatusCode.BadRequest, "hiệu lực quá khứ");
        await AssertStatusAsync(SetOwnRateAsync(bqt, fee.Id, a.Id, 2_400m, Day(1)), HttpStatusCode.Conflict, "trùng ngày hiệu lực");
        await AssertStatusAsync(SetOwnRateAsync(bqt, area.Id, a.Id, 2_000m, Day(0)), HttpStatusCode.BadRequest, "khoản không phải thu hộ");
        await AssertStatusAsync(StopOwnRateAsync(bqt, fee.Id, b.Id, Day(2)), HttpStatusCode.BadRequest, "căn không có giá riêng");
        await AssertStatusAsync(StopOwnRateAsync(bqt, fee.Id, a.Id, Day(3)), HttpStatusCode.BadRequest, "đã ngừng từ ngày đó");
        await AssertStatusAsync(StopOwnRateAsync(bqt, fee.Id, a.Id, Day(1)), HttpStatusCode.BadRequest, "ngừng không sau ngày bắt đầu");
        await AssertStatusAsync(StopOwnRateAsync(bqt, fee.Id, a.Id, Day(-1)), HttpStatusCode.BadRequest, "ngừng trong quá khứ");
        await AssertStatusAsync(StopOwnRateAsync(bqt, 999_999, a.Id, Day(5)), HttpStatusCode.NotFound, "khoản không tồn tại");

        var logs = (await _accounts.LogsAfterAsync(mark)).Where(l => l.Detail is not null).ToList();
        Assert.Equal(2, logs.Count(l => l.Action == AuditAction.SetApartmentRate && l.Detail!.Contains(a.Code)));
        Assert.Single(logs, l => l.Action == AuditAction.StopApartmentRate && l.Detail!.Contains(a.Code));
    }

    // ===== Phân quyền, cờ, ràng buộc DB, kỳ thu =====

    [Trait("Acceptance", "V9")]
    [SkippableFact]
    public async Task Accountant_CanReadAndLookUpPrices_ButCannotChangeAnything()
    {
        SkipIfNoDatabase();
        var roles = await ServicesTestSupport.SeedRolesAsync(_accounts, "uf");
        var bqt = await LoginAsync(factory, roles.Bqt, UserRole.BQT);
        var accountant = await LoginAsync(factory, roles.Accountant, UserRole.KE_TOAN);
        var resident = await LoginAsync(factory, roles.Resident, UserRole.CU_DAN);
        var provider = await CreateProviderAsync(bqt, "A", "Dien", "kWh");
        var other = await CreateProviderAsync(bqt, "B", "Nuoc", "m³");
        var fee = await CreateFeeAsync(bqt, MeterFee("_DIEN", provider));
        var apartment = await NewApartmentAsync("-1");

        var listed = await ReadAsync<List<FeeItemResponse>>(await accountant.GetAsync("/api/khoan-thu"));
        Assert.Equal(provider.Name, Assert.Single(listed, f => f.Id == fee.Id).ServiceProviderName);
        Assert.Equal((RateSource.Chung, 2_000m), await AppliedAsync(accountant, fee.Id, apartment.Id, Day(0)));

        var forbidden = new[]
        {
            await PostFeeAsync(accountant, MeterFee("_NUOC", other)),
            await accountant.PostAsJsonAsync($"/api/khoan-thu/{fee.Id}/don-gia",
                new ChangeRateRequest { Rate = 2_100m, EffectiveFrom = Day(1) }, Json),
            await SetOwnRateAsync(accountant, fee.Id, apartment.Id, 1_800m, Day(0)),
            await StopOwnRateAsync(accountant, fee.Id, apartment.Id, Day(2)),
            await resident.GetAsync("/api/khoan-thu"),
            await resident.GetAsync(AppliedUrl(fee.Id, apartment.Id, Day(0)))
        };
        Assert.All(forbidden, r => Assert.Equal(HttpStatusCode.Forbidden, r.StatusCode));

        var after = Assert.Single(await ReadAsync<List<FeeItemResponse>>(await bqt.GetAsync("/api/khoan-thu")),
            f => f.Id == fee.Id);
        Assert.Equal((1, 0), (after.Rates.Count, after.ApartmentRates!.Count));
        Assert.Equal(1, await OwnFeeCountAsync());
    }

    [Trait("Acceptance", "V8")]
    [SkippableFact]
    public async Task WhenServicesTurnedOff_UtilityFeesCannotBeCreatedOrChanged_ButCanStillBeRead()
    {
        SkipIfNoDatabase();
        var roles = await ServicesTestSupport.SeedRolesAsync(_accounts, "uf");
        var bqt = await LoginAsync(factory, roles.Bqt, UserRole.BQT);
        var providerWithFee = await CreateProviderAsync(bqt, "A", "Dien", "kWh");
        var providerWithoutFee = await CreateProviderAsync(bqt, "B", "Nuoc", "m³");
        var fee = await CreateFeeAsync(bqt, MeterFee("_DIEN", providerWithFee));
        var apartment = await NewApartmentAsync("-1");
        await ReadAsync<FeeItemResponse>(await SetOwnRateAsync(bqt, fee.Id, apartment.Id, 1_800m, Day(0)));
        Assert.True(Assert.Single(await ReadAsync<List<FeeItemResponse>>(await bqt.GetAsync("/api/khoan-thu")), f => f.Id == fee.Id).Available);

        await using var off = ServicesTestSupport.WithServicesV2(factory, enabled: false);
        var blocked = await LoginAsync(off, roles.Bqt, UserRole.BQT);

        await AssertUnavailableAsync(await PostFeeAsync(blocked, MeterFee("_NUOC", providerWithoutFee)));
        await AssertUnavailableAsync(await blocked.PostAsJsonAsync($"/api/khoan-thu/{fee.Id}/don-gia",
            new ChangeRateRequest { RateMode = RateMode.BacThang, Tiers = Tiers, EffectiveFrom = Day(1) }, Json));
        await AssertUnavailableAsync(await SetOwnRateAsync(blocked, fee.Id, apartment.Id, 1_700m, Day(1)));
        await AssertUnavailableAsync(await StopOwnRateAsync(blocked, fee.Id, apartment.Id, Day(2)));

        var listed = await ReadAsync<List<FeeItemResponse>>(await blocked.GetAsync("/api/khoan-thu"));
        var untouched = Assert.Single(listed, f => f.Id == fee.Id);
        Assert.False(untouched.Available);
        Assert.Equal((1, 0, 1), (untouched.Rates.Count, untouched.TierRates!.Count, untouched.ApartmentRates!.Count));
        Assert.Null(untouched.Rates[0].EffectiveTo);
        Assert.Null(untouched.ApartmentRates[0].EffectiveTo);
        Assert.Equal(1, await OwnFeeCountAsync());
        Assert.Equal((RateSource.GiaRieng, 1_800m), await AppliedAsync(blocked, fee.Id, apartment.Id, Day(0)));
    }

    [Trait("Acceptance", "V6")]
    [SkippableFact]
    public async Task Database_RejectsInconsistentUtilityRows()
    {
        SkipIfNoDatabase();
        var roles = await ServicesTestSupport.SeedRolesAsync(_accounts, "uf");
        var apartment = await NewApartmentAsync("-1");
        int providerId;
        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var provider = new ServiceProviderEntity
            {
                Name = _tag + " DB", ServiceType = UtilityServiceType.Dien, Unit = "kWh", CreatedAt = DateTimeOffset.UtcNow
            };
            db.ServiceProviders.Add(provider);
            await db.SaveChangesAsync();
            providerId = provider.Id;
        }

        FeeItemEntity Row(string suffix, Action<FeeItemEntity>? change = null)
        {
            var row = new FeeItemEntity
            {
                Code = _tag + suffix,
                Name = "Dòng kiểm ràng buộc",
                FeeType = FeeType.ThuHo,
                FeeScope = FeeScope.Chung,
                FeeCycle = FeeCycle.Thang,
                CalculationBasis = CalculationBasis.ChiSo,
                ServiceProviderId = providerId,
                Unit = "kWh",
                RateMode = RateMode.Chung,
                CreatedById = roles.Bqt.Id,
                CreatedAt = DateTimeOffset.UtcNow
            };
            change?.Invoke(row);
            return row;
        }

        await AssertRejectedAsync(Row("_1", f => f.ServiceProviderId = null), "ck_fee_items_service_provider");
        await AssertRejectedAsync(Row("_2", f =>
        {
            f.FeeType = FeeType.BatBuoc;
            f.CalculationBasis = CalculationBasis.Ho;
        }), "ck_fee_items_service_provider");
        await AssertRejectedAsync(Row("_3", f => f.FeeScope = FeeScope.ChiDinh), "ck_fee_items_utility_fee");
        await AssertRejectedAsync(Row("_4", f => f.FeeCycle = FeeCycle.Nam), "ck_fee_items_utility_fee");
        await AssertRejectedAsync(Row("_5", f => f.CalculationBasis = CalculationBasis.DienTich), "ck_fee_items_utility_fee");
        await AssertRejectedAsync(Row("_6", f =>
        {
            f.FeeType = FeeType.BatBuoc;
            f.ServiceProviderId = null;
        }), "ck_fee_items_meter_basis");
        await AssertRejectedAsync(Row("_7", f =>
        {
            f.FeeType = FeeType.BatBuoc;
            f.ServiceProviderId = null;
            f.CalculationBasis = CalculationBasis.DienTich;
            f.RateMode = RateMode.BacThang;
        }), "ck_fee_items_tier_mode");
        await AssertRejectedAsync(Row("_8", f =>
        {
            f.FeeType = FeeType.BatBuoc;
            f.ServiceProviderId = null;
            f.CalculationBasis = CalculationBasis.Ho;
            f.RateMode = RateMode.TheoLoai;
        }), "ck_fee_items_type_mode");

        var fee = Row("_A");
        await InsertAsync(fee);
        await AssertRejectedAsync(Row("_B"), "IX_fee_items_ServiceProviderId");

        FeeTierRateEntity TierRow(decimal from, decimal? to, decimal rate, DateOnly? end = null) => new()
        {
            FeeItemId = fee.Id, FromQty = from, ToQty = to, Rate = rate, EffectiveFrom = Today, EffectiveTo = end
        };
        await AssertRejectedAsync(TierRow(10, 5, 1_000m), "ck_fee_tier_rates_range");
        await AssertRejectedAsync(TierRow(-1, 5, 1_000m), "ck_fee_tier_rates_range");
        await AssertRejectedAsync(TierRow(0, 5, -1m), "ck_fee_tier_rates_rate");
        await AssertRejectedAsync(TierRow(0, 5, 1_000m, Today), "ck_fee_tier_rates_period");
        await InsertAsync(TierRow(0, 50, 1_000m));
        await AssertRejectedAsync(TierRow(0, 60, 1_100m), "IX_fee_tier_rates_FeeItemId_EffectiveFrom_FromQty");

        FeeApartmentRateEntity OwnRow(decimal rate, DateOnly? end = null) => new()
        {
            FeeItemId = fee.Id, ApartmentId = apartment.Id, Rate = rate, EffectiveFrom = Today, EffectiveTo = end
        };
        await AssertRejectedAsync(OwnRow(-1m), "ck_fee_apartment_rates_rate");
        await AssertRejectedAsync(OwnRow(1_000m, Today), "ck_fee_apartment_rates_period");
        await InsertAsync(OwnRow(1_000m));
        await AssertRejectedAsync(OwnRow(1_100m), "IX_fee_apartment_rates_FeeItemId_ApartmentId_EffectiveFrom");

        await AssertRejectedAsync(new ServiceProviderEntity
        {
            Name = _tag + " DB", ServiceType = UtilityServiceType.Dien, Unit = "kWh", CreatedAt = DateTimeOffset.UtcNow
        }, "IX_service_providers_ServiceType_Name");

        Assert.Equal(1, await ScalarAsync(
            "SELECT count(*) FROM pg_constraint WHERE conname = 'ck_receivables_rate_source'"));
    }

    [Trait("Acceptance", "V7")]
    [SkippableFact]
    public async Task UtilityFee_IsNotAcceptedByBillingPeriods_AndPeriodsRecordTheRateSource()
    {
        SkipIfNoDatabase();
        var bqt = await StartBqtAsync();
        var provider = await CreateProviderAsync(bqt, "A", "Dien", "kWh");
        var utility = await CreateFeeAsync(bqt, MeterFee("_DIEN", provider));
        var common = await CreateFeeAsync(bqt, Normal("_DV1", CalculationBasis.DienTich, "m²"));
        var typed = await CreateFeeAsync(bqt, Normal("_DV2", CalculationBasis.DienTich, "m²") with
        {
            RateMode = RateMode.TheoLoai,
            TypeRates = TypeRates
        });
        var apartment = await NewApartmentAsync("-1");

        // Khoản thu hộ chưa lập được vào kỳ phí chung cư: báo rõ, không phải lỗi hệ thống, không lưu gì
        var inPeriod = await PostPeriodAsync(bqt, [utility.Id]);
        var message = await ErrorAsync(inPeriod, HttpStatusCode.BadRequest);
        Assert.Contains("thu hộ", message);
        var preview = await bqt.GetAsync($"/api/ky-thu/tinh-phi?khoanThu={utility.Id}&hoGiaDinh={apartment.HouseholdId}");
        Assert.Contains("thu hộ", await ErrorAsync(preview, HttpStatusCode.BadRequest));
        Assert.Equal(0, await ScalarAsync($"SELECT count(*) FROM billing_period_items WHERE \"FeeItemId\" = {utility.Id}"));

        // Bậc thang không phải cách chọn của kỳ phí chung cư
        var tiered = await PostPeriodAsync(bqt, [common.Id],
            [new FeeRateChoiceRequest { FeeItemId = common.Id, Mode = RateMode.BacThang }]);
        Assert.Equal(HttpStatusCode.BadRequest, tiered.StatusCode);
        Assert.Equal(0, await ScalarAsync($"SELECT count(*) FROM billing_period_items WHERE \"FeeItemId\" = {common.Id}"));

        var period = await ReadAsync<BillingPeriodResponse>(await PostPeriodAsync(bqt, [common.Id, typed.Id],
            [new FeeRateChoiceRequest { FeeItemId = typed.Id, Mode = RateMode.TheoLoai }]), HttpStatusCode.Created);
        _periodIds.Add(period.Id);

        Assert.Equal(["Chung"], await RateSourcesAsync(apartment.HouseholdId, common.Id));
        Assert.Equal(["TheoLoai"], await RateSourcesAsync(apartment.HouseholdId, typed.Id));
    }

    // ===== Hàm hỗ trợ =====

    private static void SkipIfNoDatabase() =>
        Skip.If(BlueMoonAppFactory.ConnectionString is null, BlueMoonAppFactory.SkipReason);

    private static Task<HttpClient> LoginAsync(WebApplicationFactory<Program> app, AppUserEntity user, UserRole role) =>
        ServicesTestSupport.LoginAsync(app, user, role, TestAccounts.Password);

    private async Task<HttpClient> StartBqtAsync()
    {
        var roles = await ServicesTestSupport.SeedRolesAsync(_accounts, "uf");
        return await LoginAsync(factory, roles.Bqt, UserRole.BQT);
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

    private static Task<HttpResponseMessage> PostFeeAsync(HttpClient client, CreateFeeItemRequest request) =>
        client.PostAsJsonAsync("/api/khoan-thu", request, Json);

    private static async Task<FeeItemResponse> CreateFeeAsync(HttpClient client, CreateFeeItemRequest request) =>
        await ReadAsync<FeeItemResponse>(await PostFeeAsync(client, request), HttpStatusCode.Created);

    private static Task<HttpResponseMessage> SetOwnRateAsync(
        HttpClient client, int feeItemId, int apartmentId, decimal rate, DateOnly from) =>
        client.PostAsJsonAsync($"/api/khoan-thu/{feeItemId}/gia-rieng",
            new SetApartmentRateRequest { ApartmentId = apartmentId, Rate = rate, EffectiveFrom = from }, Json);

    private static Task<HttpResponseMessage> StopOwnRateAsync(
        HttpClient client, int feeItemId, int apartmentId, DateOnly to) =>
        client.PostAsJsonAsync($"/api/khoan-thu/{feeItemId}/gia-rieng/{apartmentId}/ngung",
            new StopApartmentRateRequest { EffectiveTo = to }, Json);

    private static string AppliedUrl(int feeItemId, int apartmentId, DateOnly day) =>
        $"/api/khoan-thu/{feeItemId}/gia-ap-dung?canHo={apartmentId}&ngay={day:yyyy-MM-dd}";

    /// <summary>Nguồn giá và đơn giá phẳng (bậc thang thì Rate trống) của căn hộ vào một ngày.</summary>
    private static async Task<(RateSource Source, decimal? Rate)> AppliedAsync(
        HttpClient client, int feeItemId, int apartmentId, DateOnly day)
    {
        var price = await ReadAsync<AppliedPriceResponse>(await client.GetAsync(AppliedUrl(feeItemId, apartmentId, day)));
        return (price.Source, price.Rate);
    }

    private static Task<HttpResponseMessage> PostPeriodAsync(
        HttpClient client, int[] feeItemIds, FeeRateChoiceRequest[]? choices = null) =>
        client.PostAsJsonAsync("/api/ky-thu", new CreateBillingPeriodRequest
        {
            Year = Today.Year,
            Month = Today.Month,
            ChargeDate = Today,
            DueDate = new DateOnly(Today.Year, Today.Month, DateTime.DaysInMonth(Today.Year, Today.Month)),
            FeeItemIds = feeItemIds,
            RateChoices = choices ?? []
        }, Json);

    /// <summary>Thêm thẳng một căn hộ có hộ vào DB (chuẩn bị dữ liệu). Trả Id căn hộ, mã căn và Id hộ.</summary>
    private async Task<(int Id, string Code, int HouseholdId)> NewApartmentAsync(string suffix)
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
        return (apartment.Id, apartment.Code, apartment.Household.Id);
    }

    private async Task<int> OwnFeeCountAsync()
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        return await db.FeeItems.CountAsync(f => f.Code.StartsWith(_tag));
    }

    private async Task<List<string>> RateSourcesAsync(int householdId, int feeItemId)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        return (await db.Receivables
                .Where(r => r.HouseholdId == householdId && r.BillingPeriodItem.FeeItemId == feeItemId)
                .Select(r => r.RateSource)
                .ToListAsync())
            .Select(source => source.ToString())
            .ToList();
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

    private static async Task<(string FeeType, string Basis, string Mode, int? ProviderId)> RawFeeAsync(int id)
    {
        await using var connection = new NpgsqlConnection(BlueMoonAppFactory.ConnectionString);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand(
            "SELECT \"FeeType\", \"CalculationBasis\", \"RateMode\", \"ServiceProviderId\" FROM fee_items WHERE \"Id\" = @id", connection);
        command.Parameters.AddWithValue("id", id);
        await using var reader = await command.ExecuteReaderAsync();
        Assert.True(await reader.ReadAsync(), $"Không thấy khoản thu {id}");
        return (reader.GetString(0), reader.GetString(1), reader.GetString(2), reader.IsDBNull(3) ? null : reader.GetInt32(3));
    }

    private static async Task<long> ScalarAsync(string sql)
    {
        await using var connection = new NpgsqlConnection(BlueMoonAppFactory.ConnectionString);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand(sql, connection);
        return Convert.ToInt64(await command.ExecuteScalarAsync());
    }
}

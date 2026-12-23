using System.Net;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;
using BlueMoonApartementManagementConsole.Data;
using BlueMoonApartementManagementConsole.Models.DTOs;
using BlueMoonApartementManagementConsole.Models.Entities;
using BlueMoonApartementManagementConsole.Tests.Integration.Acceptance;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace BlueMoonApartementManagementConsole.Tests.Integration;

/// <summary>
/// Cư dân xem dịch vụ của hộ mình (G6-5; PBI-039, PBI-040) trên app và PostgreSQL thật: mỗi tài khoản chỉ thấy xe, phí gửi xe,
/// chỉ số và tiền của hộ gắn với tài khoản; gõ tay mã hộ của hộ khác vẫn ra hộ mình; mọi API dịch vụ và công nợ của nhân viên
/// đều đóng với cư dân; tắt cờ ServicesV2 thì API và tab Dịch vụ đều không khả dụng.
/// Dữ liệu dựng thẳng vào DB ở năm 2090 (kỳ thu hộ 01/2090 lấy chỉ số 12/2089) để không đụng dữ liệu của test khác; xóa khi xong.
/// Cần PostgreSQL: đặt BLUEMOON_TEST_CONNECTION, nếu không các test sẽ bị skip.
/// </summary>
[Collection(SequentialDatabaseCollection.Name)]
[Trait("PBI", "PBI-040")]
public class ResidentServicesApiTests(BlueMoonAppFactory factory) : IClassFixture<BlueMoonAppFactory>, IAsyncLifetime
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter() }
    };

    private const int PeriodYear = 2090;
    private const int ConsumptionYear = 2089;

    private readonly TestAccounts _accounts = new(factory);
    private readonly string _tag = "RS" + Guid.NewGuid().ToString("N")[..6].ToUpperInvariant();

    public Task InitializeAsync() => Task.CompletedTask;

    public async Task DisposeAsync()
    {
        if (BlueMoonAppFactory.ConnectionString is null) return;

        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var households = db.Households.Where(h => h.HouseholdNumber.StartsWith(_tag)).Select(h => h.Id);
            await db.BillingPeriods.Where(p => p.Year == PeriodYear && p.Items.Any(i => i.FeeItem.Code.StartsWith(_tag))).ExecuteDeleteAsync();
            await db.UtilityUsages.Where(u => u.ServiceProvider.Name.StartsWith(_tag)).ExecuteDeleteAsync();
            await db.Vehicles.Where(v => households.Contains(v.HouseholdId)).ExecuteDeleteAsync();
            await db.FeeItems.Where(f => f.Code.StartsWith(_tag)).ExecuteDeleteAsync();
            await db.ServiceProviders.Where(p => p.Name.StartsWith(_tag)).ExecuteDeleteAsync();
            await db.VehicleTypes.Where(t => t.Name.StartsWith(_tag)).ExecuteDeleteAsync();
            await db.Apartments.Where(a => a.Code.StartsWith(_tag)).ExecuteDeleteAsync();
        }
        await _accounts.CleanupAsync();
    }

    private static void SkipIfNoDatabase() =>
        Skip.If(BlueMoonAppFactory.ConnectionString is null, BlueMoonAppFactory.SkipReason);

    private sealed record Household(int HouseholdId, string Code);

    private sealed record World(
        ServiceRoles Roles, AppUserEntity ResidentB, AppUserEntity Unlinked, Household A, Household B,
        string PlateA, string PlateB, int ProviderId, int UtilityPeriodId, int CommonPeriodId);

    // ===== Dữ liệu =====

    /// <summary>
    /// Hộ A: 2 xe đang gửi (xe máy có biển, xe đạp không biển) và 1 xe đã ngừng; chỉ số điện 11/2089 chưa vào kỳ, 12/2089 đã vào kỳ thu hộ 01/2090
    /// (120 số = 285.000 đ theo bậc thang) và 2 xe tính phí gửi xe ở kỳ 01/2090. Hộ B: 1 xe máy, 33 số = 66.000 đ, 1 xe = 70.000 đ.
    /// Tài khoản cư dân của A là Roles.Resident, của B là ResidentB, Unlinked chưa gắn hộ nào.
    /// </summary>
    private async Task<World> SeedWorldAsync()
    {
        var roles = await ServicesTestSupport.SeedRolesAsync(_accounts, "rs");
        var residentB = await _accounts.SeedAsync("cudan_b", UserRole.CU_DAN);
        var unlinked = await _accounts.SeedAsync("cudan_free", UserRole.CU_DAN);
        var plateA = $"29A{Random.Shared.Next(10000, 99999)}";
        var plateB = $"30B{Random.Shared.Next(10000, 99999)}";

        await using var scope = factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();

        const string buildingName = "Tòa test dịch vụ cư dân";
        var building = await db.Buildings.FirstOrDefaultAsync(b => b.Name == buildingName);
        if (building is null)
        {
            building = new BuildingEntity { Name = buildingName, CreatedAt = DateTimeOffset.UtcNow };
            db.Buildings.Add(building);
            await db.SaveChangesAsync();
        }

        ApartmentEntity Apartment(string suffix, int? linkedUserId) => new()
        {
            Code = _tag + suffix, BuildingId = building.Id, Type = ApartmentType.CanHo, Floor = 5, Area = 60m, BedroomCount = 2,
            Status = ApartmentStatus.DangChoThue,
            Household = new HouseholdEntity
            {
                HouseholdNumber = _tag + suffix, HeadName = "Chủ hộ giả", HouseNumber = "P" + suffix, RegisteredAt = DateTimeOffset.UtcNow,
                Residents =
                [
                    new ResidentEntity
                    {
                        FullName = "Người giả " + suffix, DateOfBirth = new DateTimeOffset(1990, 1, 1, 0, 0, 0, TimeSpan.Zero), Gender = "Nam",
                        ResidenceStatus = ResidenceStatus.ThuongTru, Relationship = ResidentRelationship.ChuHo, UserId = linkedUserId
                    }
                ]
            }
        };
        var apartmentA = Apartment("-A", roles.Resident.Id);
        var apartmentB = Apartment("-B", residentB.Id);
        db.Apartments.AddRange(apartmentA, apartmentB);
        await db.SaveChangesAsync();
        Assert.NotNull(apartmentA.Household);
        Assert.NotNull(apartmentB.Household);
        int a = apartmentA.Household.Id, b = apartmentB.Household.Id;

        var motorbike = new VehicleTypeEntity { Name = _tag + " Xe máy", RequiresPlate = true };
        var bicycle = new VehicleTypeEntity { Name = _tag + " Xe đạp", RequiresPlate = false };
        db.VehicleTypes.AddRange(motorbike, bicycle);
        await db.SaveChangesAsync();

        VehicleEntity Vehicle(int household, VehicleTypeEntity type, string? plate, bool active = true) => new()
        {
            HouseholdId = household, VehicleTypeId = type.Id, Plate = plate, IsActive = active, CreatedAt = DateTimeOffset.UtcNow
        };
        db.Vehicles.AddRange(
            Vehicle(a, motorbike, plateA), Vehicle(a, bicycle, null), Vehicle(a, motorbike, $"31C{Random.Shared.Next(10000, 99999)}", active: false),
            Vehicle(b, motorbike, plateB));

        var provider = new ServiceProviderEntity
        {
            Name = _tag + " EVN", ServiceType = UtilityServiceType.Dien, Unit = "kWh", CreatedAt = DateTimeOffset.UtcNow
        };
        db.ServiceProviders.Add(provider);
        await db.SaveChangesAsync();

        FeeItemEntity Fee(string suffix, FeeType type, CalculationBasis basis, string unit) => new()
        {
            Code = _tag + suffix, Name = type == FeeType.ThuHo ? "Tiền điện giả" : "Phí gửi xe máy giả", FeeType = type, FeeScope = FeeScope.Chung,
            FeeCycle = FeeCycle.Thang, CalculationBasis = basis, Unit = unit, CreatedById = roles.Bqt.Id, CreatedAt = DateTimeOffset.UtcNow,
            RateMode = type == FeeType.ThuHo ? RateMode.BacThang : RateMode.Chung
        };
        var parkingFee = Fee("_XE", FeeType.BatBuoc, CalculationBasis.PhuongTien, "xe");
        parkingFee.VehicleTypeId = motorbike.Id;
        var powerFee = Fee("_DIEN", FeeType.ThuHo, CalculationBasis.ChiSo, "kWh");
        powerFee.ServiceProviderId = provider.Id;
        db.FeeItems.AddRange(parkingFee, powerFee);

        UtilityUsageEntity Usage(int household, int month, decimal current) => new()
        {
            HouseholdId = household, ServiceProviderId = provider.Id, Year = ConsumptionYear, Month = month, PreviousReading = 0m,
            CurrentReading = current, RecordedAt = DateTimeOffset.UtcNow, RecordedById = roles.Bqt.Id
        };
        db.UtilityUsages.AddRange(Usage(a, 11, 50m), Usage(a, 12, 120m), Usage(b, 12, 33m));
        await db.SaveChangesAsync();

        BillingPeriodEntity Period(BillingPeriodKind kind, FeeItemEntity fee, params (int Household, decimal Qty, decimal Rate, decimal Amount, RateSource Source)[] lines) => new()
        {
            Year = PeriodYear, Month = 1, Kind = kind, ChargeDate = new DateOnly(PeriodYear, 1, 1), DueDate = new DateOnly(PeriodYear, 1, 31),
            CreatedById = roles.Bqt.Id, CreatedAt = DateTimeOffset.UtcNow,
            Items =
            [
                new BillingPeriodItemEntity
                {
                    FeeItemId = fee.Id, RateMode = fee.RateMode, Rate = kind == BillingPeriodKind.PhiChungCu ? 70_000m : null,
                    Receivables = lines.Select(l => new ReceivableEntity
                    {
                        HouseholdId = l.Household, Quantity = l.Qty, Rate = l.Rate, Amount = l.Amount, RateSource = l.Source
                    }).ToList()
                }
            ]
        };
        var utilityPeriod = Period(BillingPeriodKind.ThuHo, powerFee,
            (a, 120m, 2_375m, 285_000m, RateSource.BacThang), (b, 33m, 2_000m, 66_000m, RateSource.BacThang));
        var commonPeriod = Period(BillingPeriodKind.PhiChungCu, parkingFee,
            (a, 2m, 70_000m, 140_000m, RateSource.Chung), (b, 1m, 70_000m, 70_000m, RateSource.Chung));
        db.BillingPeriods.AddRange(utilityPeriod, commonPeriod);
        await db.SaveChangesAsync();

        // Nhân khẩu đang ở hộ A nhưng sở hữu căn B: "Căn hộ của tôi" phải gộp cả hai quan hệ.
        db.ApartmentOwnerships.Add(new ApartmentOwnershipEntity
        {
            ApartmentId = apartmentB.Id,
            ResidentId = apartmentA.Household!.Residents.Single().Id,
            Role = ApartmentOwnershipRole.ChuSoHuu,
            FromDate = new DateOnly(2025, 1, 1),
            CreatedById = roles.Bqt.Id,
            CreatedAt = DateTimeOffset.UtcNow
        });
        await db.SaveChangesAsync();

        return new(roles, residentB, unlinked, new(a, apartmentA.Code), new(b, apartmentB.Code), plateA, plateB,
            provider.Id, utilityPeriod.Id, commonPeriod.Id);
    }

    private static Task<HttpClient> LoginAsync(WebApplicationFactory<Program> app, AppUserEntity user, UserRole role) =>
        ServicesTestSupport.LoginAsync(app, user, role, TestAccounts.Password);

    private static async Task<(string Raw, ResidentServicesResponse Data)> ServicesOfAsync(HttpClient client, string url = "/api/cu-dan/dich-vu")
    {
        var response = await client.GetAsync(url);
        var raw = await response.Content.ReadAsStringAsync();
        Assert.True(response.StatusCode == HttpStatusCode.OK, $"GET {url} trả {(int)response.StatusCode}: {raw}");
        return (raw, JsonSerializer.Deserialize<ResidentServicesResponse>(raw, Json)!);
    }

    // ===== Mỗi hộ chỉ thấy dịch vụ của mình =====

    [Trait("Acceptance", "V10")]
    [SkippableFact]
    public async Task EachResident_SeesOnlyTheVehiclesParkingFeesAndReadingsOfTheirOwnHousehold()
    {
        SkipIfNoDatabase();
        var w = await SeedWorldAsync();

        var residentA = await LoginAsync(factory, w.Roles.Resident, UserRole.CU_DAN);
        var (rawA, a) = await ServicesOfAsync(residentA);

        // Xe đang gửi: biển số đầy đủ của chính hộ; xe đạp không biển; xe đã ngừng không hiện
        Assert.Equal([(_tag + " Xe máy", w.PlateA, (string?)null), (_tag + " Xe đạp", (string?)null, (string?)null)],
            a.Vehicles.Select(v => (v.VehicleType, v.Plate, v.SlotCode)));
        var fee = Assert.Single(a.ParkingFees);
        Assert.Equal((PeriodYear, 1, BillingPeriodKind.PhiChungCu, 2m, 70_000m, 140_000m),
            (fee.Year, fee.Month, fee.Kind, fee.Quantity, fee.Rate, fee.Amount));
        // Chỉ số 12/2089 đã vào kỳ thu hộ 01/2090 (qua mốc năm); chỉ số 11/2089 chưa vào kỳ nào
        Assert.Equal([(12, 120m, (int?)1, (decimal?)285_000m, (RateSource?)RateSource.BacThang), (11, 50m, null, null, null)],
            a.Usages.Select(u => (u.Month, u.Consumption, u.PeriodMonth, u.Amount, u.RateSource)));
        Assert.Equal((UtilityServiceType.Dien, "kWh", w.UtilityPeriodId), (a.Usages[0].ServiceType, a.Usages[0].Unit, a.Usages[0].BillingPeriodId));
        Assert.Contains(w.PlateA, rawA);
        Assert.DoesNotContain(w.PlateB, rawA);

        var residentB = await LoginAsync(factory, w.ResidentB, UserRole.CU_DAN);
        var (rawB, b) = await ServicesOfAsync(residentB);
        Assert.Equal([w.PlateB], b.Vehicles.Select(v => v.Plate));
        Assert.Equal([(1m, 70_000m)], b.ParkingFees.Select(f => (f.Quantity, f.Amount)));
        var usageB = Assert.Single(b.Usages);
        Assert.Equal((33m, 66_000m), (usageB.Consumption, usageB.Amount));
        Assert.Contains(w.PlateB, rawB);
        Assert.DoesNotContain(w.PlateA, rawB);
    }

    [Trait("Acceptance", "V10")]
    [SkippableFact]
    public async Task HandTypedHouseholdIds_AreIgnored_TheResidentStillGetsTheirOwnHousehold()
    {
        SkipIfNoDatabase();
        var w = await SeedWorldAsync();
        var residentA = await LoginAsync(factory, w.Roles.Resident, UserRole.CU_DAN);
        var (own, _) = await ServicesOfAsync(residentA);

        foreach (var query in new[]
                 {
                     $"?hoGiaDinh={w.B.HouseholdId}", $"?householdId={w.B.HouseholdId}", $"?id={w.B.HouseholdId}&hoGiaDinh={w.B.HouseholdId}",
                     $"?bienSo={w.PlateB}"
                 })
        {
            var (raw, data) = await ServicesOfAsync(residentA, "/api/cu-dan/dich-vu" + query);
            Assert.True(own == raw, $"{query} trả dữ liệu khác với lệnh gọi thường");
            Assert.DoesNotContain(w.PlateB, raw);
            Assert.Equal(2, data.Vehicles.Count);
        }
    }

    [Trait("Acceptance", "V10")]
    [SkippableFact]
    public async Task ResidentCannotOpenTheStaffApisOfOtherHouseholds_EvenByTypingTheUrl()
    {
        SkipIfNoDatabase();
        var w = await SeedWorldAsync();
        var resident = await LoginAsync(factory, w.Roles.Resident, UserRole.CU_DAN);
        var b = w.B.HouseholdId;

        string[] urls =
        [
            $"/api/gui-xe/xe?hoGiaDinh={b}", $"/api/gui-xe/o?hoGiaDinh={b}", "/api/gui-xe/ho", "/api/gui-xe/loai-xe",
            "/api/dien-nuoc", $"/api/dien-nuoc/chi-so?nhaCungCap={w.ProviderId}&nam={ConsumptionYear}&thang=12",
            $"/api/thu-tien/ky-thu/{w.UtilityPeriodId}", $"/api/thu-tien/ky-thu/{w.UtilityPeriodId}/ho/{b}",
            "/api/cong-no", $"/api/cong-no?kyThu={w.UtilityPeriodId}", $"/api/cong-no/nhac-nop?kyThu={w.UtilityPeriodId}&hoGiaDinh={b}",
            "/api/ky-thu", $"/api/ky-thu/{w.UtilityPeriodId}", "/api/ky-thu/ho-gia-dinh",
            $"/api/bao-cao/thu-cong-no?kyThu={w.UtilityPeriodId}", "/api/khoan-thu"
        ];
        foreach (var url in urls)
        {
            var response = await resident.GetAsync(url);
            Assert.True(response.StatusCode == HttpStatusCode.Forbidden, $"Cư dân gọi {url} nhận {(int)response.StatusCode}, phải là 403");
        }
    }

    [Trait("Acceptance", "V10")]
    [SkippableFact]
    public async Task AccountWithoutAHousehold_GetsNotFound_AndStaffAndAnonymousCannotUseTheResidentApi()
    {
        SkipIfNoDatabase();
        var w = await SeedWorldAsync();

        var unlinked = await LoginAsync(factory, w.Unlinked, UserRole.CU_DAN);
        var response = await unlinked.GetAsync("/api/cu-dan/dich-vu");
        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        Assert.Equal("NOT_FOUND", (await UiFlow.ReadErrorAsync(response)).Code);

        var bqt = await LoginAsync(factory, w.Roles.Bqt, UserRole.BQT);
        var accountant = await LoginAsync(factory, w.Roles.Accountant, UserRole.KE_TOAN);
        Assert.Equal(HttpStatusCode.Forbidden, (await bqt.GetAsync("/api/cu-dan/dich-vu")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await accountant.GetAsync("/api/cu-dan/dich-vu")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await ServicesTestSupport.NewBrowserOf(factory).GetAsync("/api/cu-dan/dich-vu")).StatusCode);
    }

    /// <summary>
    /// Trang chủ cư dân: lời chào theo nhân khẩu gắn tài khoản; "Căn hộ của tôi" gộp căn đang ở
    /// với các căn có quyền sở hữu còn hiệu lực; tài khoản chưa liên kết nhận 404, BQT không dùng được.
    /// </summary>
    [Trait("Acceptance", "V11")]
    [SkippableFact]
    public async Task HomeApi_ListsLivingApartmentAndOwnedApartments_OfTheSignedInResident()
    {
        SkipIfNoDatabase();
        var w = await SeedWorldAsync();
        var residentA = await LoginAsync(factory, w.Roles.Resident, UserRole.CU_DAN);

        var response = await residentA.GetAsync("/api/cu-dan/trang-chu");
        var raw = await response.Content.ReadAsStringAsync();
        Assert.True(response.StatusCode == HttpStatusCode.OK, $"GET /api/cu-dan/trang-chu trả {(int)response.StatusCode}: {raw}");
        var home = JsonSerializer.Deserialize<ResidentHomeResponse>(raw, Json)!;

        Assert.Equal("Người giả -A", home.FullName);
        var living = Assert.Single(home.Apartments, apartment => apartment.Code == w.A.Code);
        Assert.True(living.IsResiding);
        Assert.Null(living.OwnershipRole);
        var owned = Assert.Single(home.Apartments, apartment => apartment.Code == w.B.Code);
        Assert.False(owned.IsResiding);
        Assert.Equal(ApartmentOwnershipRole.ChuSoHuu, owned.OwnershipRole);
        Assert.True(home.Apartments[0].IsResiding, "Căn đang ở phải đứng trước trong danh sách");

        var unlinked = await LoginAsync(factory, w.Unlinked, UserRole.CU_DAN);
        Assert.Equal(HttpStatusCode.NotFound, (await unlinked.GetAsync("/api/cu-dan/trang-chu")).StatusCode);
        var bqt = await LoginAsync(factory, w.Roles.Bqt, UserRole.BQT);
        Assert.Equal(HttpStatusCode.Forbidden, (await bqt.GetAsync("/api/cu-dan/trang-chu")).StatusCode);
    }

    // ===== Cờ ServicesV2 và trang =====

    [Trait("Acceptance", "V8")]
    [Trait("Acceptance", "V10")]
    [SkippableFact]
    public async Task WhenServicesTurnedOff_TheResidentGetsFeatureUnavailable_AndThePageHasNoServicesTab()
    {
        SkipIfNoDatabase();
        var w = await SeedWorldAsync();

        var onResident = await LoginAsync(factory, w.Roles.Resident, UserRole.CU_DAN);
        var withTab = (await UiFlow.GetAsync(onResident, "/cu-dan/dich-vu")).Html;
        Assert.Contains("id=\"rpTabServices\"", withTab);

        await using var off = ServicesTestSupport.WithServicesV2(factory, enabled: false);
        var resident = await LoginAsync(off, w.Roles.Resident, UserRole.CU_DAN);
        var response = await resident.GetAsync("/api/cu-dan/dich-vu");
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var (code, message) = await UiFlow.ReadErrorAsync(response);
        Assert.Equal(("FEATURE_UNAVAILABLE", "Tính năng không khả dụng."), (code, message));

        // Đăng nhập và phân quyền chạy trước cổng: BQT vẫn 403, chưa đăng nhập vẫn 401
        var bqt = await LoginAsync(off, w.Roles.Bqt, UserRole.BQT);
        Assert.Equal(HttpStatusCode.Forbidden, (await bqt.GetAsync("/api/cu-dan/dich-vu")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await ServicesTestSupport.NewBrowserOf(off).GetAsync("/api/cu-dan/dich-vu")).StatusCode);

        // Các trang khác của cổng vẫn có; riêng khối Dịch vụ biến mất
        var withoutTab = (await UiFlow.GetAsync(resident, "/cu-dan/dich-vu")).Html;
        Assert.DoesNotContain("rpTabServices", withoutTab);
        var duesPage = (await UiFlow.GetAsync(resident, "/cu-dan/khoan-can-dong")).Html;
        Assert.Contains("id=\"rpTabDues\"", duesPage);
        Assert.Equal(HttpStatusCode.OK, (await resident.GetAsync("/api/cu-dan/khoan-can-dong")).StatusCode);
    }

    [Trait("Acceptance", "V10")]
    [SkippableFact]
    public async Task ResidentPage_HasEveryElementIdThatTheScriptLooksUp()
    {
        SkipIfNoDatabase();
        var w = await SeedWorldAsync();
        var resident = await LoginAsync(factory, w.Roles.Resident, UserRole.CU_DAN);
        // Mỗi khối là một trang riêng từ khi tách cổng cư dân: gom HTML của cả nhóm lại để đối chiếu.
        string[] pages = ["/cu-dan", "/cu-dan/ho-cua-toi", "/cu-dan/yeu-cau-lien-ket", "/cu-dan/khoan-can-dong",
            "/cu-dan/lich-su-thanh-toan", "/cu-dan/dich-vu", "/cu-dan/gui-xe"];
        var html = new System.Text.StringBuilder();
        foreach (var page in pages)
            html.Append((await UiFlow.GetAsync(resident, page)).Html);
        var allHtml = html.ToString();

        var script = File.ReadAllText(FindRepoFile("BlueMoonApartementManagementConsole/wwwroot/js/resident-portal.js"));
        // Id viết thẳng trong el('...') và hai id của mỗi lần gọi fillRows('bảng', 'câu báo rỗng', ...)
        var ids = Regex.Matches(script, @"\bel\('([A-Za-z0-9]+)'\)").Select(m => m.Groups[1].Value)
            .Concat(Regex.Matches(script, @"\bfillRows\('([A-Za-z0-9]+)', '([A-Za-z0-9]+)'")
                .SelectMany(m => new[] { m.Groups[1].Value, m.Groups[2].Value }))
            .Distinct().ToList();
        string[] serviceIds = ["rpTabServices", "rpServicesError", "rpServicesContent", "rpVehicleList", "rpVehicleEmpty",
            "rpParkingFeeList", "rpParkingFeeEmpty", "rpUsageList", "rpUsageEmpty"];

        Assert.True(ids.Count > 20, $"Chỉ tìm thấy {ids.Count} id trong resident-portal.js");
        Assert.All(serviceIds, id => Assert.Contains(id, ids));
        var missing = ids.Where(id => !allHtml.Contains($"id=\"{id}\"")).ToList();
        Assert.True(missing.Count == 0, "Cổng cư dân thiếu id mà resident-portal.js tìm: " + string.Join(", ", missing));
    }

    /// <summary>Đi ngược từ thư mục chạy test tới thư mục gốc repo để đọc tệp nguồn.</summary>
    private static string FindRepoFile(string relative)
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
        {
            var candidate = Path.Combine(dir.FullName, relative);
            if (File.Exists(candidate)) return candidate;
        }
        throw new FileNotFoundException("Không tìm thấy tệp nguồn từ thư mục chạy test.", relative);
    }
}

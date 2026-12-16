using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using BlueMoonApartementManagementConsole.Data;
using BlueMoonApartementManagementConsole.Data.Seed;
using BlueMoonApartementManagementConsole.Models.DTOs;
using BlueMoonApartementManagementConsole.Models.Entities;
using BlueMoonApartementManagementConsole.Tests.Integration.Acceptance;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace BlueMoonApartementManagementConsole.Tests.Integration;

/// <summary>
/// Phí gửi xe trên app và PostgreSQL thật (PBI-039; AC-007, AC-010, AC-013): khoản thu theo loại xe, ràng buộc DB,
/// giá mặc định lúc khởi động, lập kỳ theo số xe đang gửi, chụp đơn giá.
/// Mỗi test tự tạo loại xe, khoản thu, hộ có tiền tố riêng (database test dùng chung với lớp khác) và xóa khi xong.
/// Cần PostgreSQL: đặt BLUEMOON_TEST_CONNECTION, nếu không các test sẽ bị skip.
/// </summary>
[Collection(SequentialDatabaseCollection.Name)]
[Trait("PBI", "PBI-039")]
public class ParkingFeeApiTests(BlueMoonAppFactory factory) : IClassFixture<BlueMoonAppFactory>, IAsyncLifetime
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter() }
    };

    private readonly TestAccounts _accounts = new(factory);
    private readonly string _tag = "PF" + Guid.NewGuid().ToString("N")[..6].ToUpperInvariant();
    private readonly List<int> _periodIds = [];

    // App dùng TimeProvider.System cho nghiệp vụ, nên "hôm nay" là ngày thật của máy chạy test
    private static DateOnly Today => DateOnly.FromDateTime(DateTime.Now);

    public Task InitializeAsync() => Task.CompletedTask;

    public async Task DisposeAsync()
    {
        if (BlueMoonAppFactory.ConnectionString is null) return;

        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            // Kỳ thu giữ khóa tới khoản thu và hộ; khoản thu giữ khóa tới loại xe và tài khoản tạo
            await db.BillingPeriods.Where(p => _periodIds.Contains(p.Id)).ExecuteDeleteAsync();
            await db.FeeRates.Where(r => r.FeeItem.Code.StartsWith(_tag)).ExecuteDeleteAsync();
            await db.FeeItems.Where(f => f.Code.StartsWith(_tag)).ExecuteDeleteAsync();
            var households = db.Households.Where(h => h.HouseholdNumber.StartsWith(_tag)).Select(h => h.Id);
            await db.Vehicles.Where(v => households.Contains(v.HouseholdId)).ExecuteDeleteAsync();
            await db.VehicleTypes.Where(t => t.Name.StartsWith(_tag)).ExecuteDeleteAsync();
            await db.Apartments.Where(a => a.Code.StartsWith(_tag)).ExecuteDeleteAsync();
        }
        await _accounts.CleanupAsync();
    }

    // ===== Khoản thu gửi xe =====

    [SkippableFact]
    public async Task CreateParkingFee_StoresTheVehicleType_AndAudits()
    {
        SkipIfNoDatabase();
        var roles = await ServicesTestSupport.SeedRolesAsync(_accounts, "pf");
        var bqt = await LoginAsync(factory, roles.Bqt, UserRole.BQT);
        var type = await NewVehicleTypeAsync(bqt, "A");
        var logMark = await _accounts.LastLogIdAsync();

        var created = await ReadAsync<FeeItemResponse>(
            await PostFeeAsync(bqt, Fee("_A", type.Id, 70_000m)), HttpStatusCode.Created);

        Assert.Equal(CalculationBasis.PhuongTien, created.CalculationBasis);
        Assert.Equal(type.Id, created.VehicleTypeId);
        Assert.Equal(type.Name, created.VehicleTypeName);
        Assert.Equal("xe", created.Unit);
        var listed = await ReadAsync<List<FeeItemResponse>>(await bqt.GetAsync("/api/khoan-thu"));
        Assert.Equal(type.Name, Assert.Single(listed, f => f.Id == created.Id).VehicleTypeName);
        var log = Assert.Single(await _accounts.LogsAfterAsync(logMark), a => a.Action == AuditAction.CreateFeeItem);
        Assert.Equal(created.Id.ToString(), log.Target);
        Assert.Contains(type.Name, log.Detail);
    }

    [SkippableFact]
    public async Task CreateParkingFee_InvalidData_IsRejected_AndNothingIsStored()
    {
        SkipIfNoDatabase();
        var roles = await ServicesTestSupport.SeedRolesAsync(_accounts, "pf");
        var bqt = await LoginAsync(factory, roles.Bqt, UserRole.BQT);
        var type = await NewVehicleTypeAsync(bqt, "A");
        var stopped = await NewVehicleTypeAsync(bqt, "B");
        await ReadAsync<VehicleTypeResponse>(await bqt.PutAsJsonAsync($"/api/gui-xe/loai-xe/{stopped.Id}",
            new { name = stopped.Name, requiresPlate = false, isActive = false }, Json));

        var valid = Fee("_X", type.Id, 70_000m);
        var cases = new (string Case, CreateFeeItemRequest Request)[]
        {
            ("thiếu loại xe", valid with { VehicleTypeId = null }),
            ("loại xe không tồn tại", valid with { VehicleTypeId = 999_999 }),
            ("loại xe đã ngừng", valid with { VehicleTypeId = stopped.Id }),
            ("khoản tự nguyện", valid with { FeeType = FeeType.TuNguyen }),
            ("khoản bảo trì riêng", valid with { FeeType = FeeType.BaoTriRieng }),
            ("chỉ định hộ", valid with { FeeScope = FeeScope.ChiDinh }),
            ("thu theo năm", valid with { FeeCycle = FeeCycle.Nam }),
            ("sai đơn vị", valid with { Unit = "chiếc" }),
            ("giá theo loại căn", valid with { RateMode = RateMode.TheoLoai }),
            ("giá bằng 0", valid with { Rate = 0m }),
            ("khoản khác gắn loại xe", valid with { CalculationBasis = CalculationBasis.Ho })
        };

        foreach (var (name, request) in cases)
        {
            var response = await PostFeeAsync(bqt, request);
            var body = await response.Content.ReadAsStringAsync();
            Assert.True(response.StatusCode == HttpStatusCode.BadRequest, $"{name}: {(int)response.StatusCode} {body}");
            Assert.Contains("\"INVALID\"", body);
        }
        Assert.Equal(0, await OwnFeeCountAsync());

        await ReadAsync<FeeItemResponse>(await PostFeeAsync(bqt, valid), HttpStatusCode.Created);
        var second = await PostFeeAsync(bqt, Fee("_Y", type.Id, 80_000m));
        Assert.Equal(HttpStatusCode.Conflict, second.StatusCode);
        var (code, message) = await UiFlow.ReadErrorAsync(second);
        Assert.Equal("CONFLICT", code);
        Assert.Contains("đã có khoản thu gửi xe", message);
        Assert.Equal(1, await OwnFeeCountAsync());
    }

    [SkippableFact]
    public async Task CreateParkingFee_Accountant_IsForbidden()
    {
        SkipIfNoDatabase();
        var roles = await ServicesTestSupport.SeedRolesAsync(_accounts, "pf");
        var bqt = await LoginAsync(factory, roles.Bqt, UserRole.BQT);
        var accountant = await LoginAsync(factory, roles.Accountant, UserRole.KE_TOAN);
        var type = await NewVehicleTypeAsync(bqt, "A");

        var response = await PostFeeAsync(accountant, Fee("_A", type.Id, 70_000m));

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        Assert.Equal(0, await OwnFeeCountAsync());
    }

    [SkippableFact]
    public async Task CreateParkingFee_WhenServicesTurnedOff_ReturnsFeatureUnavailable()
    {
        SkipIfNoDatabase();
        var roles = await ServicesTestSupport.SeedRolesAsync(_accounts, "pf");
        // Loại xe tạo trên app bật cờ, vì API gửi xe bị chặn khi tắt
        var type = await NewVehicleTypeAsync(await LoginAsync(factory, roles.Bqt, UserRole.BQT), "A");
        await using var off = ServicesTestSupport.WithServicesV2(factory, enabled: false);
        var bqt = await LoginAsync(off, roles.Bqt, UserRole.BQT);

        var response = await PostFeeAsync(bqt, Fee("_A", type.Id, 70_000m));

        var body = await response.Content.ReadAsStringAsync();
        Assert.True(response.StatusCode == HttpStatusCode.BadRequest, body);
        Assert.Contains("FEATURE_UNAVAILABLE", body);
        Assert.Equal(0, await OwnFeeCountAsync());
    }

    [SkippableFact]
    public async Task Database_RejectsInconsistentVehicleFeeRows()
    {
        SkipIfNoDatabase();
        var roles = await ServicesTestSupport.SeedRolesAsync(_accounts, "pf");
        var bqt = await LoginAsync(factory, roles.Bqt, UserRole.BQT);
        var type = await NewVehicleTypeAsync(bqt, "A");
        var other = await NewVehicleTypeAsync(bqt, "B");

        FeeItemEntity Row(string suffix, Action<FeeItemEntity> change)
        {
            var row = new FeeItemEntity
            {
                Code = _tag + suffix,
                Name = "Dòng kiểm ràng buộc",
                FeeType = FeeType.BatBuoc,
                FeeScope = FeeScope.Chung,
                FeeCycle = FeeCycle.Thang,
                CalculationBasis = CalculationBasis.PhuongTien,
                VehicleTypeId = type.Id,
                Unit = "xe",
                RateMode = RateMode.Chung,
                CreatedById = roles.Bqt.Id,
                CreatedAt = DateTimeOffset.UtcNow
            };
            change(row);
            return row;
        }

        await AssertRejectedAsync(Row("_1", f => f.CalculationBasis = CalculationBasis.DienTich), "ck_fee_items_vehicle_type");
        await AssertRejectedAsync(Row("_2", f => f.VehicleTypeId = null), "ck_fee_items_vehicle_type");
        // Không có cơ sở tính (NULL) cũng không được gắn loại xe: so sánh "=" với NULL sẽ để lọt dòng này
        await AssertRejectedAsync(Row("_3", f =>
        {
            f.CalculationBasis = null;
            f.Unit = null;
        }), "ck_fee_items_vehicle_type");
        await AssertRejectedAsync(Row("_4", f => f.FeeScope = FeeScope.ChiDinh), "ck_fee_items_vehicle_fee");

        await InsertAsync(Row("_5", _ => { }));
        await AssertRejectedAsync(Row("_6", _ => { }), "IX_fee_items_VehicleTypeId");
        await InsertAsync(Row("_7", f => f.VehicleTypeId = other.Id));
    }

    // ===== Giá mặc định lúc khởi động =====

    [SkippableFact]
    public async Task Startup_CreatesDefaultParkingFees_OnlyOnce()
    {
        SkipIfNoDatabase();
        var admin = await factory.CreateSignedInAdminClientAsync();

        var items = await ReadAsync<List<FeeItemResponse>>(await admin.GetAsync("/api/khoan-thu"));

        foreach (var expected in ParkingFeeSeeder.Defaults)
        {
            var fee = Assert.Single(items, f => f.Code == expected.Code);
            Assert.Equal(expected.VehicleTypeName, fee.VehicleTypeName);
            var first = fee.Rates.OrderBy(r => r.EffectiveFrom).First();
            Assert.Equal(expected.Rate, first.Rate);
            Assert.Equal(1, first.EffectiveFrom.Day);
        }

        await using var scope = factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        Assert.Empty(await ParkingFeeSeeder.SeedAsync(db, servicesV2: true, TimeProvider.System));
    }

    // ===== Lập kỳ =====

    [SkippableFact]
    public async Task Period_ChargesVehiclesBeingParked_AndKeepsAmountsWhenTheRateChanges()
    {
        SkipIfNoDatabase();
        var roles = await ServicesTestSupport.SeedRolesAsync(_accounts, "pf");
        var bqt = await LoginAsync(factory, roles.Bqt, UserRole.BQT);
        var motorbike = await NewVehicleTypeAsync(bqt, "A");
        var car = await NewVehicleTypeAsync(bqt, "B");
        var unpriced = await NewVehicleTypeAsync(bqt, "C");
        var motorbikeFee = await ReadAsync<FeeItemResponse>(
            await PostFeeAsync(bqt, Fee("_XM", motorbike.Id, 70_000m)), HttpStatusCode.Created);
        var carFee = await ReadAsync<FeeItemResponse>(
            await PostFeeAsync(bqt, Fee("_OTO", car.Id, 1_200_000m)), HttpStatusCode.Created);
        var owner = await NewHouseholdAsync("-1");
        var other = await NewHouseholdAsync("-2");
        await RegisterAsync(bqt, owner, motorbike.Id);
        await RegisterAsync(bqt, owner, motorbike.Id);
        await RegisterAsync(bqt, owner, car.Id);
        var gone = await RegisterAsync(bqt, other, motorbike.Id);
        await ReadAsync<VehicleResponse>(await bqt.PostAsJsonAsync($"/api/gui-xe/xe/{gone.Id}/ngung", new { }, Json));
        await RegisterAsync(bqt, other, unpriced.Id);

        var response = await bqt.PostAsJsonAsync("/api/ky-thu", new CreateBillingPeriodRequest
        {
            Year = Today.Year,
            Month = Today.Month,
            ChargeDate = Today,
            DueDate = new DateOnly(Today.Year, Today.Month, DateTime.DaysInMonth(Today.Year, Today.Month)),
            FeeItemIds = [motorbikeFee.Id, carFee.Id]
        }, Json);
        var period = await ReadAsync<BillingPeriodResponse>(response, HttpStatusCode.Created);
        _periodIds.Add(period.Id);

        int[] mine = [motorbikeFee.Id, carFee.Id];
        List<(int Household, int Fee, decimal Quantity, decimal Rate, decimal Amount)> Lines(BillingPeriodResponse p) =>
            p.Households
                .SelectMany(h => h.Lines.Where(l => mine.Contains(l.FeeItemId))
                    .Select(l => (h.HouseholdId, l.FeeItemId, l.Quantity, l.Rate, l.Amount)))
                .OrderBy(l => l.FeeItemId)
                .ToList();

        // Xe đã ngừng gửi và xe của hộ khác (khác loại) không bị tính
        List<(int, int, decimal, decimal, decimal)> expected =
        [
            (owner, motorbikeFee.Id, 2m, 70_000m, 140_000m),
            (owner, carFee.Id, 1m, 1_200_000m, 1_200_000m)
        ];
        Assert.Equal(expected, Lines(period));
        Assert.Contains(period.Warnings!, w => w.Contains(unpriced.Name) && w.Contains("1 xe"));
        Assert.DoesNotContain(period.Warnings!, w => w.Contains(motorbike.Name) || w.Contains(car.Name));

        var calculation = await ReadAsync<FeeCalculationResponse>(await bqt.GetAsync(
            $"/api/ky-thu/tinh-phi?khoanThu={motorbikeFee.Id}&hoGiaDinh={owner}"), HttpStatusCode.OK);
        Assert.Equal(2m, calculation.Quantity);
        Assert.Equal(140_000m, calculation.Amount);

        await ReadAsync<FeeItemResponse>(await bqt.PostAsJsonAsync($"/api/khoan-thu/{motorbikeFee.Id}/don-gia",
            new ChangeRateRequest { Rate = 80_000m, EffectiveFrom = Today.AddDays(1) }, Json), HttpStatusCode.OK);
        var reloaded = await ReadAsync<BillingPeriodResponse>(
            await bqt.GetAsync($"/api/ky-thu/{period.Id}"), HttpStatusCode.OK);
        Assert.Equal(expected, Lines(reloaded));
    }

    // ===== Hàm hỗ trợ =====

    private static void SkipIfNoDatabase() =>
        Skip.If(BlueMoonAppFactory.ConnectionString is null, BlueMoonAppFactory.SkipReason);

    private static Task<HttpClient> LoginAsync(
        WebApplicationFactory<Program> app, AppUserEntity user, UserRole role) =>
        ServicesTestSupport.LoginAsync(app, user, role, TestAccounts.Password);

    private static async Task<T> ReadAsync<T>(HttpResponseMessage response, HttpStatusCode expected = HttpStatusCode.OK)
    {
        var body = await response.Content.ReadAsStringAsync();
        Assert.True(response.StatusCode == expected,
            $"{response.RequestMessage?.Method} {response.RequestMessage?.RequestUri} trả {(int)response.StatusCode}: {body}");
        return JsonSerializer.Deserialize<T>(body, Json)!;
    }

    /// <summary>Loại xe không cần biển, để đăng ký nhiều xe mà không phải đặt biển số.</summary>
    private async Task<VehicleTypeResponse> NewVehicleTypeAsync(HttpClient bqt, string suffix) =>
        await ReadAsync<VehicleTypeResponse>(await bqt.PostAsJsonAsync("/api/gui-xe/loai-xe",
            new { name = _tag + " " + suffix, requiresPlate = false }, Json));

    private CreateFeeItemRequest Fee(string suffix, int vehicleTypeId, decimal rate) => new()
    {
        Code = _tag + suffix,
        Name = "Phí gửi xe kiểm thử",
        FeeType = FeeType.BatBuoc,
        FeeScope = FeeScope.Chung,
        FeeCycle = FeeCycle.Thang,
        CalculationBasis = CalculationBasis.PhuongTien,
        VehicleTypeId = vehicleTypeId,
        Unit = "xe",
        Rate = rate,
        EffectiveFrom = Today
    };

    private static Task<HttpResponseMessage> PostFeeAsync(HttpClient client, CreateFeeItemRequest request) =>
        client.PostAsJsonAsync("/api/khoan-thu", request, Json);

    private static async Task<VehicleResponse> RegisterAsync(HttpClient bqt, int householdId, int vehicleTypeId) =>
        await ReadAsync<VehicleResponse>(await bqt.PostAsJsonAsync("/api/gui-xe/xe",
            new { householdId, vehicleTypeId }, Json));

    /// <summary>Thêm thẳng một căn hộ có hộ 4 người (được gửi 3 xe) vào DB. Trả Id hộ.</summary>
    private async Task<int> NewHouseholdAsync(string suffix)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();

        const string buildingName = "Tòa test phí gửi xe";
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
                Residents = Enumerable.Range(1, 4).Select(i => new ResidentEntity
                {
                    FullName = $"Người giả {suffix} {i}",
                    DateOfBirth = new DateTimeOffset(1990, 1, 1, 0, 0, 0, TimeSpan.Zero),
                    Gender = "Nam",
                    ResidenceStatus = ResidenceStatus.ThuongTru,
                    Relationship = i == 1 ? ResidentRelationship.ChuHo : ResidentRelationship.Khac
                }).ToList()
            }
        };
        db.Apartments.Add(apartment);
        await db.SaveChangesAsync();
        return apartment.Household.Id;
    }

    private async Task<int> OwnFeeCountAsync()
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        return await db.FeeItems.CountAsync(f => f.Code.StartsWith(_tag));
    }

    private async Task InsertAsync(FeeItemEntity row)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        db.FeeItems.Add(row);
        await db.SaveChangesAsync();
    }

    private async Task AssertRejectedAsync(FeeItemEntity row, string constraint)
    {
        var error = await Assert.ThrowsAsync<DbUpdateException>(() => InsertAsync(row));
        var postgres = Assert.IsType<PostgresException>(error.InnerException);
        Assert.Equal(constraint, postgres.ConstraintName);
    }
}

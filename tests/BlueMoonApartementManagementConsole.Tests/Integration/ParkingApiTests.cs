using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using BlueMoonApartementManagementConsole.Data;
using BlueMoonApartementManagementConsole.Infrastructure.Security;
using BlueMoonApartementManagementConsole.Models.DTOs;
using BlueMoonApartementManagementConsole.Models.Entities;
using BlueMoonApartementManagementConsole.Tests.Integration.Acceptance;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace BlueMoonApartementManagementConsole.Tests.Integration;

/// <summary>
/// API gửi xe trên app và PostgreSQL thật (PBI-039; AC-010, AC-011, AC-013; G6-4, G6-7):
/// biển số lưu bản mã trong DB, ràng buộc DB, phân quyền BQT/Kế toán/Cư dân, nhật ký không lộ biển số, cổng cờ ServicesV2.
/// Dữ liệu là dữ liệu giả (RSK-008); mọi bãi, xe, loại xe, căn hộ của test có tiền tố riêng và bị xóa khi test xong
/// (để GET /api/gui-xe của test cổng cờ vẫn thấy danh sách rỗng). Nhật ký không xóa được, được nhận ra nhờ tên tài khoản.
/// Cần PostgreSQL: đặt BLUEMOON_TEST_CONNECTION, nếu không các test sẽ bị skip.
/// </summary>
[Collection(SequentialDatabaseCollection.Name)]
public class ParkingApiTests(BlueMoonAppFactory factory) : IClassFixture<BlueMoonAppFactory>, IAsyncLifetime
{
    private const string Plate = "29A12345";
    private const string PlateAsTyped = "29a-123.45";

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter() }
    };

    private readonly TestAccounts _accounts = new(factory);
    private readonly string _tag = Guid.NewGuid().ToString("N")[..6].ToUpperInvariant();

    /// <summary>Tiền tố mã căn hộ, số hộ khẩu, tên loại xe (tối đa 20 ký tự để còn chỗ cho phần đuôi).</summary>
    private string Prefix => "PK" + _tag + "-";

    /// <summary>Mã bãi tối đa 10 ký tự: "Z" + 6 ký tự + tối đa 3 ký tự phần đuôi.</summary>
    private string ZoneCode(string suffix) => "Z" + _tag + suffix;

    public Task InitializeAsync() => Task.CompletedTask;

    public async Task DisposeAsync()
    {
        if (BlueMoonAppFactory.ConnectionString is null) return;

        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var households = db.Households.Where(h => h.HouseholdNumber.StartsWith(Prefix)).Select(h => h.Id);
            await db.Vehicles.Where(v => households.Contains(v.HouseholdId)).ExecuteDeleteAsync();
            await db.ParkingZones.Where(z => z.Code.StartsWith("Z" + _tag)).ExecuteDeleteAsync();
            await db.VehicleTypes.Where(t => t.Name.StartsWith(Prefix)).ExecuteDeleteAsync();
            await db.Apartments.Where(a => a.Code.StartsWith(Prefix)).ExecuteDeleteAsync();
        }
        await _accounts.CleanupAsync();
    }

    // ===== Hàm hỗ trợ =====

    private static void SkipIfNoDatabase() =>
        Skip.If(BlueMoonAppFactory.ConnectionString is null, BlueMoonAppFactory.SkipReason);

    private sealed record Actors(ServiceRoles Roles, HttpClient Bqt, HttpClient Accountant, HttpClient Resident, HttpClient Anonymous);

    private async Task<Actors> StartAsync(Microsoft.AspNetCore.Mvc.Testing.WebApplicationFactory<Program>? app = null)
    {
        app ??= factory;
        var roles = await ServicesTestSupport.SeedRolesAsync(_accounts, "pk");
        return new Actors(
            roles,
            await ServicesTestSupport.LoginAsync(app, roles.Bqt, UserRole.BQT, TestAccounts.Password),
            await ServicesTestSupport.LoginAsync(app, roles.Accountant, UserRole.KE_TOAN, TestAccounts.Password),
            await ServicesTestSupport.LoginAsync(app, roles.Resident, UserRole.CU_DAN, TestAccounts.Password),
            ServicesTestSupport.NewBrowserOf(app));
    }

    /// <summary>Thêm thẳng một căn hộ có hộ vào DB (chuẩn bị dữ liệu, không phải bước đang kiểm thử). Trả Id và số hộ khẩu.</summary>
    private async Task<(int Id, string Number)> NewHouseholdAsync(string suffix, params ResidenceStatus[] residents)
    {
        // Mặc định 4 người thường trú: được gửi 3 xe theo quy tắc (n − 1)
        if (residents.Length == 0)
            residents = [ResidenceStatus.ThuongTru, ResidenceStatus.ThuongTru, ResidenceStatus.ThuongTru, ResidenceStatus.ThuongTru];
        await using var scope = factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();

        const string buildingName = "Tòa test gửi xe";
        var building = await db.Buildings.FirstOrDefaultAsync(b => b.Name == buildingName);
        if (building is null)
        {
            building = new BuildingEntity { Name = buildingName, CreatedAt = DateTimeOffset.UtcNow };
            db.Buildings.Add(building);
            await db.SaveChangesAsync();
        }

        var apartment = new ApartmentEntity
        {
            Code = Prefix + suffix,
            BuildingId = building.Id,
            Type = ApartmentType.CanHo,
            Floor = 4,
            Area = 65m,
            BedroomCount = 2,
            Status = ApartmentStatus.DangChoThue,
            Household = new HouseholdEntity
            {
                HouseholdNumber = Prefix + suffix,
                HeadName = "Chủ hộ giả",
                HouseNumber = "P" + suffix,
                RegisteredAt = DateTimeOffset.UtcNow,
                Residents = residents.Select((status, i) => new ResidentEntity
                {
                    FullName = $"Người giả {suffix} {i + 1}",
                    DateOfBirth = new DateTimeOffset(1990, 1, 1, 0, 0, 0, TimeSpan.Zero),
                    Gender = "Nam",
                    ResidenceStatus = status,
                    Relationship = i == 0 ? ResidentRelationship.ChuHo : ResidentRelationship.Khac
                }).ToList()
            }
        };
        db.Apartments.Add(apartment);
        await db.SaveChangesAsync();
        return (apartment.Household.Id, apartment.Household.HouseholdNumber);
    }

    private static async Task<T> ReadAsync<T>(HttpResponseMessage response, HttpStatusCode expected = HttpStatusCode.OK)
    {
        var body = await response.Content.ReadAsStringAsync();
        Assert.True(response.StatusCode == expected,
            $"{response.RequestMessage?.Method} {response.RequestMessage?.RequestUri} trả {(int)response.StatusCode}: {body}");
        return JsonSerializer.Deserialize<T>(body, Json)!;
    }

    private static async Task AssertErrorAsync(HttpResponseMessage response, HttpStatusCode status, string code)
    {
        var body = await response.Content.ReadAsStringAsync();
        Assert.True(response.StatusCode == status,
            $"{response.RequestMessage?.Method} {response.RequestMessage?.RequestUri} trả {(int)response.StatusCode}: {body}");
        using var doc = JsonDocument.Parse(body);
        Assert.Equal(code, doc.RootElement.GetProperty("code").GetString());
    }

    private static async Task<string> ErrorMessageAsync(HttpResponseMessage response)
    {
        var (_, message) = await UiFlow.ReadErrorAsync(response);
        return message ?? string.Empty;
    }

    private static Task<HttpResponseMessage> PostAsync(HttpClient client, string url, object? body = null) =>
        client.PostAsJsonAsync(url, body ?? new { }, Json);

    private static Task<HttpResponseMessage> PutAsync(HttpClient client, string url, object body) =>
        client.PutAsJsonAsync(url, body, Json);

    private static async Task<int> TypeIdAsync(HttpClient client, string name)
    {
        var types = await ReadAsync<List<VehicleTypeResponse>>(await client.GetAsync("/api/gui-xe/loai-xe"));
        return types.Single(t => t.Name == name).Id;
    }

    private static async Task<VehicleResponse> CreateVehicleAsync(
        HttpClient client, int householdId, int typeId, string? plate = Plate, int? slotId = null) =>
        await ReadAsync<VehicleResponse>(
            await PostAsync(client, "/api/gui-xe/xe", new { householdId, vehicleTypeId = typeId, plate, slotId }));

    private async Task<ParkingZoneDetail> CreateZoneAsync(HttpClient client, string suffix, int rows = 2, int cols = 3) =>
        await ReadAsync<ParkingZoneDetail>(await PostAsync(client, "/api/gui-xe/khu",
            new { code = ZoneCode(suffix), name = "Hầm " + suffix, rows, cols }));

    /// <summary>Bãi 2 × 3: mọi ô là chỗ gửi xe, ô đầu gán cho hộ <paramref name="householdId"/>. Trả Id ô đầu.</summary>
    private async Task<(ParkingZoneDetail Zone, int SlotId)> ZoneWithAssignedSlotAsync(HttpClient bqt, string suffix, int householdId)
    {
        var zone = await CreateZoneAsync(bqt, suffix);
        await ReadAsync<List<ParkingSlotResponse>>(await PutAsync(bqt, $"/api/gui-xe/khu/{zone.Id}/o",
            new { slotIds = zone.Slots.Select(s => s.Id), status = "ChoGuiXe" }));
        var slotId = zone.Slots[0].Id;
        await ReadAsync<ParkingSlotResponse>(await PutAsync(bqt, $"/api/gui-xe/o/{slotId}/ho", new { householdId }));
        return (zone, slotId);
    }

    /// <summary>Đọc thẳng dòng vehicles bằng Npgsql, không qua EF nên không bị giải mã.</summary>
    private static async Task<(string? Plate, string? PlateHash, int? SlotId, bool IsActive)> RawVehicleAsync(int id)
    {
        await using var connection = new NpgsqlConnection(BlueMoonAppFactory.ConnectionString);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand(
            "SELECT \"Plate\", \"PlateHash\", \"SlotId\", \"IsActive\" FROM vehicles WHERE \"Id\" = @id", connection);
        command.Parameters.AddWithValue("id", id);

        await using var reader = await command.ExecuteReaderAsync();
        Assert.True(await reader.ReadAsync(), $"Không thấy xe {id} trong bảng vehicles");
        return (reader.IsDBNull(0) ? null : reader.GetString(0),
                reader.IsDBNull(1) ? null : reader.GetString(1),
                reader.IsDBNull(2) ? null : reader.GetInt32(2),
                reader.GetBoolean(3));
    }

    private async Task<int> CountAsync(Func<AppDbContext, Task<int>> query)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        return await query(scope.ServiceProvider.GetRequiredService<AppDbContext>());
    }

    private Task<int> VehicleCountOfAsync(int householdId) =>
        CountAsync(db => db.Vehicles.CountAsync(v => v.HouseholdId == householdId));

    private Task<int> ZoneCountAsync() =>
        CountAsync(db => db.ParkingZones.CountAsync(z => z.Code.StartsWith("Z" + _tag)));

    // ===== Loại xe =====

    [Trait("Acceptance", "V1")]
    [SkippableFact]
    [Trait("PBI", "PBI-039")]
    public async Task DefaultVehicleTypes_AreSeeded_WithPlateRequirement_AndVisibleToBqtAndAccountant()
    {
        SkipIfNoDatabase();
        var actors = await StartAsync();

        foreach (var client in new[] { actors.Bqt, actors.Accountant })
        {
            var types = await ReadAsync<List<VehicleTypeResponse>>(await client.GetAsync("/api/gui-xe/loai-xe"));

            Assert.True(types.Single(t => t.Name == "Xe máy").RequiresPlate);
            Assert.True(types.Single(t => t.Name == "Ô tô").RequiresPlate);
            Assert.True(types.Single(t => t.Name == "Xe điện").RequiresPlate);
            Assert.False(types.Single(t => t.Name == "Xe đạp").RequiresPlate);
            Assert.All(new[] { "Xe máy", "Ô tô", "Xe điện", "Xe đạp" }, name => Assert.True(types.Single(t => t.Name == name).IsActive));
        }
    }

    [Trait("Acceptance", "V1")]
    [Trait("Acceptance", "V4")]
    [SkippableFact]
    [Trait("PBI", "PBI-039")]
    public async Task VehicleType_BqtCanAddRenameAndDeactivate_DuplicateNameIsRejected_InactiveTypeCannotBeUsed()
    {
        SkipIfNoDatabase();
        var actors = await StartAsync();
        var household = await NewHouseholdAsync("T1");
        var name = Prefix + "Xe tải";

        var created = await ReadAsync<VehicleTypeResponse>(
            await PostAsync(actors.Bqt, "/api/gui-xe/loai-xe", new { name, requiresPlate = true }));
        var duplicate = await PostAsync(actors.Bqt, "/api/gui-xe/loai-xe", new { name = name.ToUpperInvariant(), requiresPlate = false });
        var usable = await CreateVehicleAsync(actors.Bqt, household.Id, created.Id, "51C12345");
        var deactivated = await ReadAsync<VehicleTypeResponse>(await PutAsync(actors.Bqt, $"/api/gui-xe/loai-xe/{created.Id}",
            new { name, requiresPlate = true, isActive = false }));
        var afterDeactivate = await PostAsync(actors.Bqt, "/api/gui-xe/xe",
            new { householdId = household.Id, vehicleTypeId = created.Id, plate = "51C54321" });

        await AssertErrorAsync(duplicate, HttpStatusCode.Conflict, "CONFLICT");
        Assert.Equal(created.Id, usable.VehicleTypeId);
        Assert.False(deactivated.IsActive);
        await AssertErrorAsync(afterDeactivate, HttpStatusCode.BadRequest, "INVALID");
        Assert.Equal(1, await VehicleCountOfAsync(household.Id));
        await AssertErrorAsync(await PutAsync(actors.Bqt, "/api/gui-xe/loai-xe/999999",
            new { name = "X", requiresPlate = true, isActive = true }), HttpStatusCode.NotFound, "NOT_FOUND");
    }

    // ===== Biển số: mã hóa, trùng, tìm kiếm (G6-7) =====

    [Trait("Acceptance", "V1")]
    [SkippableFact]
    [Trait("PBI", "PBI-039")]
    public async Task Plate_IsStoredEncryptedWithHash_AndApiReturnsPlainNormalizedPlate()
    {
        SkipIfNoDatabase();
        var actors = await StartAsync();
        var household = await NewHouseholdAsync("P1");
        var motorbike = await TypeIdAsync(actors.Bqt, "Xe máy");

        var vehicle = await CreateVehicleAsync(actors.Bqt, household.Id, motorbike, PlateAsTyped);

        Assert.Equal(Plate, vehicle.Plate);
        Assert.Equal(household.Number, vehicle.HouseholdNumber);
        var raw = await RawVehicleAsync(vehicle.Id);
        Assert.StartsWith(PersonalDataEncryptor.Prefix, raw.Plate);
        Assert.DoesNotContain(Plate, raw.Plate);
        Assert.DoesNotContain("12345", raw.Plate);
        Assert.Matches("^[0-9a-f]{64}$", raw.PlateHash);
        var encryptor = factory.Services.GetRequiredService<IPersonalDataEncryptor>();
        Assert.Equal(encryptor.HashPlate(" 29A 123.45"), raw.PlateHash);

        var listed = await ReadAsync<List<VehicleResponse>>(await actors.Accountant.GetAsync($"/api/gui-xe/xe?hoGiaDinh={household.Id}"));
        Assert.Equal(Plate, Assert.Single(listed).Plate);
    }

    [Trait("Acceptance", "V4")]
    [SkippableFact]
    [Trait("PBI", "PBI-039")]
    public async Task SamePlateWrittenDifferently_IsRejectedAsConflict_AndNoVehicleIsAdded()
    {
        SkipIfNoDatabase();
        var actors = await StartAsync();
        var first = await NewHouseholdAsync("P2");
        var second = await NewHouseholdAsync("P3");
        var motorbike = await TypeIdAsync(actors.Bqt, "Xe máy");
        await CreateVehicleAsync(actors.Bqt, first.Id, motorbike, PlateAsTyped);

        foreach (var spelling in new[] { "29A12345", " 29a 123 45 ", "29A-123.45" })
        {
            var response = await PostAsync(actors.Bqt, "/api/gui-xe/xe",
                new { householdId = second.Id, vehicleTypeId = motorbike, plate = spelling });

            await AssertErrorAsync(response, HttpStatusCode.Conflict, "CONFLICT");
        }

        Assert.Equal(0, await VehicleCountOfAsync(second.Id));
        Assert.Equal(1, await VehicleCountOfAsync(first.Id));
    }

    [Trait("Acceptance", "V4")]
    [SkippableFact]
    [Trait("PBI", "PBI-039")]
    public async Task PlateRequirement_FollowsVehicleType_BicyclesWithoutPlateAreStoredWithNoPlate()
    {
        SkipIfNoDatabase();
        var actors = await StartAsync();
        var household = await NewHouseholdAsync("P4");
        var motorbike = await TypeIdAsync(actors.Bqt, "Xe máy");
        var bicycle = await TypeIdAsync(actors.Bqt, "Xe đạp");

        var noPlate = await PostAsync(actors.Bqt, "/api/gui-xe/xe", new { householdId = household.Id, vehicleTypeId = motorbike });
        var badFormat = await PostAsync(actors.Bqt, "/api/gui-xe/xe",
            new { householdId = household.Id, vehicleTypeId = motorbike, plate = "ABC" });
        var car = await TypeIdAsync(actors.Bqt, "Ô tô");
        var carWithoutPlate = await PostAsync(actors.Bqt, "/api/gui-xe/xe", new { householdId = household.Id, vehicleTypeId = car });
        await AssertErrorAsync(carWithoutPlate, HttpStatusCode.BadRequest, "INVALID");
        Assert.Contains("biển số", await ErrorMessageAsync(carWithoutPlate));
        var firstBike = await CreateVehicleAsync(actors.Bqt, household.Id, bicycle, null);
        var secondBike = await CreateVehicleAsync(actors.Bqt, household.Id, bicycle, null);

        await AssertErrorAsync(noPlate, HttpStatusCode.BadRequest, "INVALID");
        Assert.Contains("biển số", await ErrorMessageAsync(noPlate));
        await AssertErrorAsync(badFormat, HttpStatusCode.BadRequest, "INVALID");
        Assert.Contains("định dạng", await ErrorMessageAsync(badFormat));
        Assert.Equal(2, await VehicleCountOfAsync(household.Id));
        foreach (var bike in new[] { firstBike, secondBike })
        {
            var raw = await RawVehicleAsync(bike.Id);
            Assert.Null(raw.Plate);
            Assert.Null(raw.PlateHash);
        }
    }

    [Trait("Acceptance", "V1")]
    [SkippableFact]
    [Trait("PBI", "PBI-039")]
    public async Task SearchByPlate_MatchesOnlyTheWholePlate_AnyWriting()
    {
        SkipIfNoDatabase();
        var actors = await StartAsync();
        var household = await NewHouseholdAsync("P5");
        var other = await NewHouseholdAsync("P6");
        var motorbike = await TypeIdAsync(actors.Bqt, "Xe máy");
        var mine = await CreateVehicleAsync(actors.Bqt, household.Id, motorbike, Plate);
        await CreateVehicleAsync(actors.Bqt, other.Id, motorbike, "30B54321");

        async Task<List<VehicleResponse>> Search(string plate) =>
            await ReadAsync<List<VehicleResponse>>(
                await actors.Accountant.GetAsync("/api/gui-xe/xe?bienSo=" + Uri.EscapeDataString(plate)));

        Assert.Equal(mine.Id, Assert.Single(await Search("29A-123.45")).Id);
        Assert.Equal(mine.Id, Assert.Single(await Search(" 29a12345 ")).Id);
        Assert.Empty(await Search("29A123"));
        Assert.Empty(await Search("29A1234"));
        Assert.Empty(await Search("12345"));
        Assert.Empty(await Search("30B99999"));
        Assert.Equal(mine.Id, Assert.Single(await ReadAsync<List<VehicleResponse>>(
            await actors.Bqt.GetAsync($"/api/gui-xe/xe?hoGiaDinh={household.Id}"))).Id);
    }

    [Trait("Acceptance", "V1")]
    [SkippableFact]
    [Trait("PBI", "PBI-039")]
    public async Task StoppedVehicle_KeepsHistory_FreesItsSlotAndPlate()
    {
        SkipIfNoDatabase();
        var actors = await StartAsync();
        var household = await NewHouseholdAsync("S1");
        var other = await NewHouseholdAsync("S2");
        var motorbike = await TypeIdAsync(actors.Bqt, "Xe máy");
        var (_, slotId) = await ZoneWithAssignedSlotAsync(actors.Bqt, "S1", household.Id);
        var vehicle = await CreateVehicleAsync(actors.Bqt, household.Id, motorbike, Plate, slotId);

        var stopped = await ReadAsync<VehicleResponse>(await PostAsync(actors.Bqt, $"/api/gui-xe/xe/{vehicle.Id}/ngung"));
        var stopAgain = await PostAsync(actors.Bqt, $"/api/gui-xe/xe/{vehicle.Id}/ngung");
        var reused = await CreateVehicleAsync(actors.Bqt, other.Id, motorbike, PlateAsTyped);
        var edit = await PutAsync(actors.Bqt, $"/api/gui-xe/xe/{vehicle.Id}", new { vehicleTypeId = motorbike, plate = Plate });

        Assert.False(stopped.IsActive);
        Assert.Null(stopped.SlotId);
        var raw = await RawVehicleAsync(vehicle.Id);
        Assert.False(raw.IsActive);
        Assert.Null(raw.SlotId);
        Assert.StartsWith(PersonalDataEncryptor.Prefix, raw.Plate);
        await AssertErrorAsync(stopAgain, HttpStatusCode.Conflict, "CONFLICT");
        Assert.Equal(Plate, reused.Plate);
        await AssertErrorAsync(edit, HttpStatusCode.Conflict, "CONFLICT");
        Assert.Equal(2, (await ReadAsync<List<VehicleResponse>>(await actors.Bqt.GetAsync($"/api/gui-xe/xe?bienSo={Plate}"))).Count);
    }

    // ===== Bãi, chỗ đỗ, gán hộ =====

    [Trait("Acceptance", "V1")]
    [Trait("Acceptance", "V4")]
    [SkippableFact]
    [Trait("PBI", "PBI-039")]
    public async Task Zone_IsCreatedWithEverySlotEmpty_ListedAndReadable_AndBadInputIsRejectedInVietnamese()
    {
        SkipIfNoDatabase();
        var actors = await StartAsync();

        var zone = await CreateZoneAsync(actors.Bqt, "A", rows: 3, cols: 4);
        var summaries = await ReadAsync<List<ParkingZoneSummary>>(await actors.Accountant.GetAsync("/api/gui-xe"));
        var detail = await ReadAsync<ParkingZoneDetail>(await actors.Accountant.GetAsync($"/api/gui-xe/khu/{zone.Id}"));

        Assert.Equal(12, zone.Slots.Count);
        Assert.Equal(ZoneCode("A") + "-01-01", zone.Slots[0].Code);
        Assert.Equal(ZoneCode("A") + "-03-04", zone.Slots[^1].Code);
        Assert.All(detail.Slots, s => Assert.Equal(ParkingSlotStatus.Trong, s.Status));
        var summary = summaries.Single(s => s.Id == zone.Id);
        Assert.Equal((3, 4, 0, 0), (summary.Rows, summary.Cols, summary.SlotCount, summary.AssignedCount));

        await AssertErrorAsync(await PostAsync(actors.Bqt, "/api/gui-xe/khu",
            new { code = ZoneCode("A"), name = "Trùng", rows = 1, cols = 1 }), HttpStatusCode.Conflict, "CONFLICT");
        var tooBig = await PostAsync(actors.Bqt, "/api/gui-xe/khu", new { code = ZoneCode("B"), name = "Lớn", rows = 51, cols = 1 });
        await AssertErrorAsync(tooBig, HttpStatusCode.BadRequest, "INVALID");
        Assert.Contains("Số hàng", await ErrorMessageAsync(tooBig));
        var empty = await PostAsync(actors.Bqt, "/api/gui-xe/khu", new { });
        await AssertErrorAsync(empty, HttpStatusCode.BadRequest, "INVALID");
        Assert.DoesNotContain("required", await ErrorMessageAsync(empty), StringComparison.OrdinalIgnoreCase);
        await AssertErrorAsync(await actors.Bqt.GetAsync("/api/gui-xe/khu/999999"), HttpStatusCode.NotFound, "NOT_FOUND");
        Assert.Equal(1, await ZoneCountAsync());
    }

    [Trait("Acceptance", "V1")]
    [SkippableFact]
    [Trait("PBI", "PBI-039")]
    public async Task Slots_AreMarkedAssignedAndReleased_ButNotWhileAVehicleUsesThem()
    {
        SkipIfNoDatabase();
        var actors = await StartAsync();
        var household = await NewHouseholdAsync("G1");
        var other = await NewHouseholdAsync("G2");
        var motorbike = await TypeIdAsync(actors.Bqt, "Xe máy");
        var zone = await CreateZoneAsync(actors.Bqt, "G");
        var firstSlot = zone.Slots[0].Id;

        var emptyCell = await PutAsync(actors.Bqt, $"/api/gui-xe/o/{firstSlot}/ho", new { householdId = household.Id });
        var marked = await ReadAsync<List<ParkingSlotResponse>>(await PutAsync(actors.Bqt, $"/api/gui-xe/khu/{zone.Id}/o",
            new { slotIds = new[] { firstSlot, zone.Slots[1].Id }, status = "ChoGuiXe" }));
        var assigned = await ReadAsync<ParkingSlotResponse>(
            await PutAsync(actors.Bqt, $"/api/gui-xe/o/{firstSlot}/ho", new { householdId = household.Id }));
        var directAssigned = await PutAsync(actors.Bqt, $"/api/gui-xe/khu/{zone.Id}/o",
            new { slotIds = new[] { firstSlot }, status = "Trong" });
        var vehicle = await CreateVehicleAsync(actors.Bqt, household.Id, motorbike, Plate, firstSlot);
        var releaseWhileUsed = await PutAsync(actors.Bqt, $"/api/gui-xe/o/{firstSlot}/ho", new { householdId = (int?)null });
        var toOtherWhileUsed = await PutAsync(actors.Bqt, $"/api/gui-xe/o/{firstSlot}/ho", new { householdId = other.Id });
        await ReadAsync<VehicleResponse>(await PostAsync(actors.Bqt, $"/api/gui-xe/xe/{vehicle.Id}/ngung"));
        var released = await ReadAsync<ParkingSlotResponse>(
            await PutAsync(actors.Bqt, $"/api/gui-xe/o/{firstSlot}/ho", new { householdId = (int?)null }));

        await AssertErrorAsync(emptyCell, HttpStatusCode.BadRequest, "INVALID");
        Assert.Equal(2, marked.Count);
        Assert.Equal((ParkingSlotStatus.DaGanHo, household.Id, household.Number),
            (assigned.Status, assigned.HouseholdId, assigned.HouseholdNumber));
        await AssertErrorAsync(directAssigned, HttpStatusCode.Conflict, "CONFLICT");
        await AssertErrorAsync(releaseWhileUsed, HttpStatusCode.Conflict, "CONFLICT");
        await AssertErrorAsync(toOtherWhileUsed, HttpStatusCode.Conflict, "CONFLICT");
        Assert.Equal((ParkingSlotStatus.ChoGuiXe, (int?)null), (released.Status, released.HouseholdId));
        await AssertErrorAsync(await PutAsync(actors.Bqt, "/api/gui-xe/o/999999/ho", new { householdId = household.Id }),
            HttpStatusCode.NotFound, "NOT_FOUND");
    }

    [Trait("Acceptance", "V4")]
    [SkippableFact]
    [Trait("PBI", "PBI-039")]
    public async Task OneSlot_CannotBeGivenToTwoVehicles_AndSlotMustBelongToTheVehiclesHousehold()
    {
        SkipIfNoDatabase();
        var actors = await StartAsync();
        var household = await NewHouseholdAsync("O1");
        var other = await NewHouseholdAsync("O2");
        var motorbike = await TypeIdAsync(actors.Bqt, "Xe máy");
        var (zone, slotId) = await ZoneWithAssignedSlotAsync(actors.Bqt, "O", household.Id);

        var first = await CreateVehicleAsync(actors.Bqt, household.Id, motorbike, "29A12345", slotId);
        var second = await PostAsync(actors.Bqt, "/api/gui-xe/xe",
            new { householdId = household.Id, vehicleTypeId = motorbike, plate = "30A12345", slotId });
        var wrongHousehold = await PostAsync(actors.Bqt, "/api/gui-xe/xe",
            new { householdId = other.Id, vehicleTypeId = motorbike, plate = "30B12345", slotId });
        var notAssigned = await PostAsync(actors.Bqt, "/api/gui-xe/xe",
            new { householdId = household.Id, vehicleTypeId = motorbike, plate = "30C12345", slotId = zone.Slots[1].Id });

        Assert.Equal(slotId, first.SlotId);
        Assert.Equal(zone.Slots[0].Code, first.SlotCode);
        await AssertErrorAsync(second, HttpStatusCode.Conflict, "CONFLICT");
        await AssertErrorAsync(wrongHousehold, HttpStatusCode.BadRequest, "INVALID");
        await AssertErrorAsync(notAssigned, HttpStatusCode.BadRequest, "INVALID");
        Assert.Equal(1, await VehicleCountOfAsync(household.Id));
        Assert.Equal(0, await VehicleCountOfAsync(other.Id));
    }

    // ===== Hạn mức (n − 1) trên app thật (G6-1, G6-10, G6-11, G6-16) =====

    private static async Task<HouseholdParkingQuota> QuotaOfAsync(HttpClient client, int householdId)
    {
        var quotas = await ReadAsync<List<HouseholdParkingQuota>>(await client.GetAsync("/api/gui-xe/ho"));
        return quotas.Single(q => q.HouseholdId == householdId);
    }

    [Trait("Acceptance", "V4")]
    [SkippableFact]
    [Trait("PBI", "PBI-039")]
    public async Task Quota_CountsResidentsExceptMovedAway_AndRejectsTheNextVehicleWithVehicleLimit()
    {
        SkipIfNoDatabase();
        var actors = await StartAsync();
        var household = await NewHouseholdAsync("Q1",
            ResidenceStatus.ThuongTru, ResidenceStatus.TamVang, ResidenceStatus.DaChuyenDi);
        var temporary = await NewHouseholdAsync("Q2", ResidenceStatus.ThuongTru, ResidenceStatus.TamTru);
        var motorbike = await TypeIdAsync(actors.Bqt, "Xe máy");

        var before = await QuotaOfAsync(actors.Bqt, household.Id);
        await CreateVehicleAsync(actors.Bqt, household.Id, motorbike, "29A11111");
        var mark = await _accounts.LastLogIdAsync();
        var second = await PostAsync(actors.Bqt, "/api/gui-xe/xe",
            new { householdId = household.Id, vehicleTypeId = motorbike, plate = "29A22222" });

        // tạm vắng được đếm, đã chuyển đi thì không
        Assert.Equal((2, 1, 0), (before.MemberCount, before.Limit, before.ActiveVehicles));
        await AssertErrorAsync(second, HttpStatusCode.Conflict, "VEHICLE_LIMIT");
        Assert.Equal($"Hộ {household.Number} có 2 nhân khẩu nên được gửi tối đa 1 xe; đang có 1 xe.",
            await ErrorMessageAsync(second));
        Assert.Equal(1, await VehicleCountOfAsync(household.Id));
        Assert.Empty((await _accounts.LogsAfterAsync(mark)).Where(l => l.Username == actors.Roles.Bqt.Username));
        // tạm trú cũng được đếm
        var temporaryQuota = await QuotaOfAsync(actors.Bqt, temporary.Id);
        Assert.Equal((2, 1), (temporaryQuota.MemberCount, temporaryQuota.Limit));
    }

    [Trait("Acceptance", "V4")]
    [SkippableFact]
    [Trait("PBI", "PBI-039")]
    public async Task HouseholdWithoutResidents_CannotRegisterAVehicle()
    {
        SkipIfNoDatabase();
        var actors = await StartAsync();
        var household = await NewHouseholdAsync("Q3", ResidenceStatus.DaChuyenDi);
        var bicycle = await TypeIdAsync(actors.Bqt, "Xe đạp");

        var response = await PostAsync(actors.Bqt, "/api/gui-xe/xe",
            new { householdId = household.Id, vehicleTypeId = bicycle });

        await AssertErrorAsync(response, HttpStatusCode.BadRequest, "INVALID");
        Assert.Contains("không còn nhân khẩu", await ErrorMessageAsync(response));
        Assert.Equal(0, await VehicleCountOfAsync(household.Id));
    }

    [Trait("Acceptance", "V4")]
    [SkippableFact]
    [Trait("PBI", "PBI-039")]
    public async Task WhenAResidentMovesAway_ExistingVehiclesStay_ButNoneCanBeAdded()
    {
        SkipIfNoDatabase();
        var actors = await StartAsync();
        var household = await NewHouseholdAsync("Q4",
            ResidenceStatus.ThuongTru, ResidenceStatus.ThuongTru, ResidenceStatus.ThuongTru);
        var motorbike = await TypeIdAsync(actors.Bqt, "Xe máy");
        var first = await CreateVehicleAsync(actors.Bqt, household.Id, motorbike, "29A33333");
        await CreateVehicleAsync(actors.Bqt, household.Id, motorbike, "29A44444");

        int residentId;
        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            residentId = await db.Residents
                .Where(r => r.HouseholdId == household.Id && r.Relationship != ResidentRelationship.ChuHo)
                .Select(r => r.Id).FirstAsync();
        }
        var moved = await actors.Bqt.PostAsJsonAsync($"/api/ho-gia-dinh/{household.Id}/bien-dong", new
        {
            type = "ChuyenDi",
            residentId,
            fromDate = DateOnly.FromDateTime(DateTime.Today.AddDays(-1)).ToString("yyyy-MM-dd"),
            place = "Hà Nội"
        }, Json);
        Assert.True(moved.IsSuccessStatusCode, await moved.Content.ReadAsStringAsync());

        var quota = await QuotaOfAsync(actors.Bqt, household.Id);
        var add = await PostAsync(actors.Bqt, "/api/gui-xe/xe",
            new { householdId = household.Id, vehicleTypeId = motorbike, plate = "29A55555" });
        var edit = await PutAsync(actors.Bqt, $"/api/gui-xe/xe/{first.Id}",
            new { vehicleTypeId = motorbike, plate = "29A66666" });

        Assert.Equal((2, 1, 2), (quota.MemberCount, quota.Limit, quota.ActiveVehicles));
        await AssertErrorAsync(add, HttpStatusCode.Conflict, "VEHICLE_LIMIT");
        Assert.Equal(HttpStatusCode.OK, edit.StatusCode);
        Assert.Equal(2, await VehicleCountOfAsync(household.Id));
    }

    [Trait("Acceptance", "V4")]
    [SkippableFact]
    [Trait("PBI", "PBI-039")]
    public async Task SimultaneousRegistrations_NeverExceedTheLimit()
    {
        SkipIfNoDatabase();
        var actors = await StartAsync();
        var motorbike = await TypeIdAsync(actors.Bqt, "Xe máy");

        // Lặp vài hộ để hai yêu cầu có nhiều cơ hội chạy chồng nhau
        for (var round = 0; round < 6; round++)
        {
            var household = await NewHouseholdAsync($"R{round}", ResidenceStatus.ThuongTru, ResidenceStatus.ThuongTru);

            var responses = await Task.WhenAll(Enumerable.Range(0, 4).Select(i => PostAsync(actors.Bqt, "/api/gui-xe/xe",
                new { householdId = household.Id, vehicleTypeId = motorbike, plate = $"5{round}A{1000 + i}" })));

            Assert.Equal(1, responses.Count(r => r.StatusCode == HttpStatusCode.OK));
            Assert.All(responses.Where(r => r.StatusCode != HttpStatusCode.OK),
                r => Assert.Equal(HttpStatusCode.Conflict, r.StatusCode));
            Assert.Equal(1, await VehicleCountOfAsync(household.Id));
        }
    }

    [Trait("Acceptance", "V1")]
    [SkippableFact]
    [Trait("PBI", "PBI-039")]
    public async Task HouseholdSlots_ListOnlyThatHouseholdsSlots_ForBqtAndAccountant()
    {
        SkipIfNoDatabase();
        var actors = await StartAsync();
        var mine = await NewHouseholdAsync("H1");
        var other = await NewHouseholdAsync("H2");
        var motorbike = await TypeIdAsync(actors.Bqt, "Xe máy");
        var (zone, firstSlot) = await ZoneWithAssignedSlotAsync(actors.Bqt, "H", mine.Id);
        await ReadAsync<ParkingSlotResponse>(await PutAsync(actors.Bqt, $"/api/gui-xe/o/{zone.Slots[1].Id}/ho", new { householdId = mine.Id }));
        await ReadAsync<ParkingSlotResponse>(await PutAsync(actors.Bqt, $"/api/gui-xe/o/{zone.Slots[2].Id}/ho", new { householdId = other.Id }));
        var vehicle = await CreateVehicleAsync(actors.Bqt, mine.Id, motorbike, "29A77777", firstSlot);

        foreach (var client in new[] { actors.Bqt, actors.Accountant })
        {
            var slots = await ReadAsync<List<HouseholdSlot>>(await client.GetAsync($"/api/gui-xe/o?hoGiaDinh={mine.Id}"));

            Assert.Equal([zone.Slots[0].Code, zone.Slots[1].Code], slots.Select(s => s.Code));
            Assert.Equal(vehicle.Id, slots[0].VehicleId);
            Assert.Null(slots[1].VehicleId);
        }
        var missing = await actors.Bqt.GetAsync("/api/gui-xe/o");
        await AssertErrorAsync(missing, HttpStatusCode.BadRequest, "INVALID");
        Assert.Contains("Hộ gia đình", await ErrorMessageAsync(missing));
    }

    // ===== Ràng buộc ở tầng DB (chặn cả khi code sai) =====

    [Trait("Acceptance", "V4")]
    [SkippableFact]
    [Trait("PBI", "PBI-039")]
    public async Task Database_RejectsDuplicateSlotPlateAndInconsistentRows()
    {
        SkipIfNoDatabase();
        var actors = await StartAsync();
        var household = await NewHouseholdAsync("D1");
        var motorbike = await TypeIdAsync(actors.Bqt, "Xe máy");
        var (zone, slotId) = await ZoneWithAssignedSlotAsync(actors.Bqt, "D", household.Id);
        var existing = await CreateVehicleAsync(actors.Bqt, household.Id, motorbike, Plate, slotId);

        async Task<string> SqlStateAsync(Func<AppDbContext, Task> action)
        {
            await using var scope = factory.Services.CreateAsyncScope();
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var ex = await Assert.ThrowsAnyAsync<DbUpdateException>(async () => await action(db));
            return Assert.IsType<PostgresException>(ex.InnerException).SqlState;
        }

        VehicleEntity NewVehicle(string? plate, int? slot, bool active = true) => new()
        {
            HouseholdId = household.Id,
            VehicleTypeId = motorbike,
            Plate = plate,
            SlotId = slot,
            IsActive = active,
            CreatedAt = DateTimeOffset.UtcNow
        };

        // Một chỗ không gán cho 2 xe
        Assert.Equal(PostgresErrorCodes.UniqueViolation, await SqlStateAsync(async db =>
        {
            db.Vehicles.Add(NewVehicle("30A99999", slotId));
            await db.SaveChangesAsync();
        }));
        // Biển số chỉ được trùng với xe đã ngừng gửi (PlateHash tự tính trong SaveChanges)
        Assert.Equal(PostgresErrorCodes.UniqueViolation, await SqlStateAsync(async db =>
        {
            db.Vehicles.Add(NewVehicle(Plate, null));
            await db.SaveChangesAsync();
        }));
        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            db.Vehicles.Add(NewVehicle(Plate, null, active: false));
            await db.SaveChangesAsync();
        }
        // Bãi: kích thước ngoài 1–50, trùng mã, trùng (hàng, cột)
        Assert.Equal(PostgresErrorCodes.CheckViolation, await SqlStateAsync(async db =>
        {
            db.ParkingZones.Add(new ParkingZoneEntity { Code = ZoneCode("X"), Name = "Sai", Rows = 0, Cols = 5, CreatedAt = DateTimeOffset.UtcNow });
            await db.SaveChangesAsync();
        }));
        Assert.Equal(PostgresErrorCodes.UniqueViolation, await SqlStateAsync(async db =>
        {
            db.ParkingZones.Add(new ParkingZoneEntity { Code = zone.Code, Name = "Trùng", Rows = 1, Cols = 1, CreatedAt = DateTimeOffset.UtcNow });
            await db.SaveChangesAsync();
        }));
        Assert.Equal(PostgresErrorCodes.UniqueViolation, await SqlStateAsync(async db =>
        {
            db.ParkingSlots.Add(new ParkingSlotEntity { ZoneId = zone.Id, Row = 1, Col = 1, Code = ZoneCode("D") + "-DUP", Status = ParkingSlotStatus.Trong });
            await db.SaveChangesAsync();
        }));
        Assert.Equal(PostgresErrorCodes.UniqueViolation, await SqlStateAsync(async db =>
        {
            db.ParkingSlots.Add(new ParkingSlotEntity { ZoneId = zone.Id, Row = 9, Col = 9, Code = zone.Slots[0].Code, Status = ParkingSlotStatus.Trong });
            await db.SaveChangesAsync();
        }));
        // Trạng thái "đã gán hộ" khi và chỉ khi có hộ
        Assert.Equal(PostgresErrorCodes.CheckViolation, await SqlStateAsync(async db =>
        {
            var slot = await db.ParkingSlots.FirstAsync(s => s.Id == zone.Slots[1].Id);
            slot.Status = ParkingSlotStatus.DaGanHo;
            await db.SaveChangesAsync();
        }));
        Assert.Equal(PostgresErrorCodes.CheckViolation, await SqlStateAsync(async db =>
        {
            var slot = await db.ParkingSlots.FirstAsync(s => s.Id == zone.Slots[1].Id);
            slot.Status = ParkingSlotStatus.ChoGuiXe;
            slot.HouseholdId = household.Id;
            await db.SaveChangesAsync();
        }));

        // Dữ liệu hợp lệ ban đầu không đổi
        var raw = await RawVehicleAsync(existing.Id);
        Assert.Equal(slotId, raw.SlotId);
        Assert.True(raw.IsActive);
        Assert.Equal(2, await VehicleCountOfAsync(household.Id));
    }

    // ===== Phân quyền (AC-016, G6-4), CSRF và cổng cờ (AC-013) =====

    [Trait("Acceptance", "V9")]
    [SkippableFact]
    [Trait("PBI", "PBI-039")]
    public async Task Accountant_CanReadButEveryWrite_IsForbidden_AndDataStaysTheSame()
    {
        SkipIfNoDatabase();
        var actors = await StartAsync();
        var household = await NewHouseholdAsync("A1");
        var motorbike = await TypeIdAsync(actors.Bqt, "Xe máy");
        var (zone, slotId) = await ZoneWithAssignedSlotAsync(actors.Bqt, "A", household.Id);
        var vehicle = await CreateVehicleAsync(actors.Bqt, household.Id, motorbike, Plate, slotId);
        var typesBefore = (await ReadAsync<List<VehicleTypeResponse>>(await actors.Bqt.GetAsync("/api/gui-xe/loai-xe"))).Count;

        var writes = new[]
        {
            await PostAsync(actors.Accountant, "/api/gui-xe/khu", new { code = ZoneCode("N"), name = "Mới", rows = 1, cols = 1 }),
            await PutAsync(actors.Accountant, $"/api/gui-xe/khu/{zone.Id}/o", new { slotIds = new[] { zone.Slots[1].Id }, status = "ChoGuiXe" }),
            await PutAsync(actors.Accountant, $"/api/gui-xe/o/{slotId}/ho", new { householdId = (int?)null }),
            await PostAsync(actors.Accountant, "/api/gui-xe/loai-xe", new { name = Prefix + "Moi", requiresPlate = false }),
            await PutAsync(actors.Accountant, "/api/gui-xe/loai-xe/1", new { name = "Sửa", requiresPlate = false, isActive = false }),
            await PostAsync(actors.Accountant, "/api/gui-xe/xe", new { householdId = household.Id, vehicleTypeId = motorbike, plate = "30A12345" }),
            await PutAsync(actors.Accountant, $"/api/gui-xe/xe/{vehicle.Id}", new { vehicleTypeId = motorbike, plate = "30A12345" }),
            await PostAsync(actors.Accountant, $"/api/gui-xe/xe/{vehicle.Id}/ngung")
        };

        Assert.All(writes, r => Assert.Equal(HttpStatusCode.Forbidden, r.StatusCode));
        Assert.Equal(1, await ZoneCountAsync());
        Assert.Equal(1, await VehicleCountOfAsync(household.Id));
        var raw = await RawVehicleAsync(vehicle.Id);
        Assert.True(raw.IsActive);
        Assert.Equal(slotId, raw.SlotId);
        Assert.Equal(typesBefore, (await ReadAsync<List<VehicleTypeResponse>>(await actors.Bqt.GetAsync("/api/gui-xe/loai-xe"))).Count);
        var firstSlot = (await ReadAsync<ParkingZoneDetail>(await actors.Bqt.GetAsync($"/api/gui-xe/khu/{zone.Id}"))).Slots[0];
        Assert.Equal(ParkingSlotStatus.DaGanHo, firstSlot.Status);

        foreach (var read in new[]
        {
            "/api/gui-xe", $"/api/gui-xe/khu/{zone.Id}", "/api/gui-xe/loai-xe", "/api/gui-xe/xe",
            "/api/gui-xe/ho", $"/api/gui-xe/o?hoGiaDinh={household.Id}"
        })
            Assert.Equal(HttpStatusCode.OK, (await actors.Accountant.GetAsync(read)).StatusCode);
    }

    [Trait("Acceptance", "V9")]
    [SkippableFact]
    [Trait("PBI", "PBI-039")]
    public async Task Resident_IsForbidden_AnonymousIsUnauthorized_OnEveryEndpoint()
    {
        SkipIfNoDatabase();
        var actors = await StartAsync();
        var reads = new[]
        {
            "/api/gui-xe", "/api/gui-xe/khu/1", "/api/gui-xe/loai-xe", "/api/gui-xe/xe",
            "/api/gui-xe/ho", "/api/gui-xe/o?hoGiaDinh=1"
        };

        foreach (var url in reads)
        {
            Assert.Equal(HttpStatusCode.Forbidden, (await actors.Resident.GetAsync(url)).StatusCode);
            Assert.Equal(HttpStatusCode.Unauthorized, (await actors.Anonymous.GetAsync(url)).StatusCode);
        }
        Assert.Equal(HttpStatusCode.Forbidden,
            (await PostAsync(actors.Resident, "/api/gui-xe/khu", new { code = ZoneCode("R"), name = "Cư dân", rows = 1, cols = 1 })).StatusCode);
        Assert.Equal(0, await ZoneCountAsync());
    }

    [Trait("Acceptance", "V9")]
    [SkippableFact]
    [Trait("PBI", "PBI-039")]
    public async Task WriteWithoutAntiforgeryToken_IsRejected_BeforeAnyChange()
    {
        SkipIfNoDatabase();
        var actors = await StartAsync();
        actors.Bqt.DefaultRequestHeaders.Remove("RequestVerificationToken");

        var response = await PostAsync(actors.Bqt, "/api/gui-xe/khu", new { code = ZoneCode("C"), name = "CSRF", rows = 1, cols = 1 });

        await AssertErrorAsync(response, HttpStatusCode.BadRequest, "ANTIFORGERY");
        Assert.Equal(0, await ZoneCountAsync());
    }

    [Trait("Acceptance", "V8")]
    [SkippableFact]
    [Trait("PBI", "PBI-039")]
    public async Task FlagOff_TokenIsCheckedFirst_ThenFeatureUnavailable_AndNothingIsWritten()
    {
        SkipIfNoDatabase();
        await using var app = ServicesTestSupport.WithServicesV2(factory, enabled: false);
        var actors = await StartAsync(app);
        var body = new { code = ZoneCode("F"), name = "Cờ tắt", rows = 1, cols = 1 };

        var withToken = await PostAsync(actors.Bqt, "/api/gui-xe/khu", body);
        var read = await actors.Accountant.GetAsync("/api/gui-xe/loai-xe");
        actors.Bqt.DefaultRequestHeaders.Remove("RequestVerificationToken");
        var withoutToken = await PostAsync(actors.Bqt, "/api/gui-xe/khu", body);

        await AssertErrorAsync(withToken, HttpStatusCode.BadRequest, "FEATURE_UNAVAILABLE");
        await AssertErrorAsync(read, HttpStatusCode.BadRequest, "FEATURE_UNAVAILABLE");
        await AssertErrorAsync(withoutToken, HttpStatusCode.BadRequest, "ANTIFORGERY");
        Assert.Equal("Tính năng không khả dụng.", await ErrorMessageAsync(withToken));
        Assert.Equal(0, await ZoneCountAsync());
        Assert.Equal(HttpStatusCode.Forbidden, (await actors.Resident.GetAsync("/api/gui-xe")).StatusCode);
    }

    [Trait("Acceptance", "V4")]
    [SkippableFact]
    [Trait("PBI", "PBI-039")]
    public async Task InvalidBodies_AreReportedInVietnamese_WithErrorCode()
    {
        SkipIfNoDatabase();
        var actors = await StartAsync();

        var noFields = await PostAsync(actors.Bqt, "/api/gui-xe/xe");
        var tooLongPlate = await PostAsync(actors.Bqt, "/api/gui-xe/xe",
            new { householdId = 1, vehicleTypeId = 1, plate = new string('9', 21) });
        var noName = await PostAsync(actors.Bqt, "/api/gui-xe/loai-xe", new { requiresPlate = true });

        foreach (var response in new[] { noFields, tooLongPlate, noName })
        {
            await AssertErrorAsync(response, HttpStatusCode.BadRequest, "INVALID");
            var message = await ErrorMessageAsync(response);
            Assert.DoesNotContain("required", message, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("field", message, StringComparison.OrdinalIgnoreCase);
        }
        Assert.Contains("Hộ gia đình", await ErrorMessageAsync(noFields));
        Assert.Contains("Biển số", await ErrorMessageAsync(tooLongPlate));
        Assert.Contains("Tên", await ErrorMessageAsync(noName));
    }

    // ===== Nhật ký (NFR-009, G6-7) =====

    [Trait("Acceptance", "V11")]
    [SkippableFact]
    [Trait("PBI", "PBI-039")]
    public async Task EveryWrite_IsAudited_WithoutPlateOrCiphertext()
    {
        SkipIfNoDatabase();
        var actors = await StartAsync();
        var household = await NewHouseholdAsync("L1");
        var motorbike = await TypeIdAsync(actors.Bqt, "Xe máy");
        var mark = await _accounts.LastLogIdAsync();

        var type = await ReadAsync<VehicleTypeResponse>(await PostAsync(actors.Bqt, "/api/gui-xe/loai-xe",
            new { name = Prefix + "Xe ba bánh", requiresPlate = false }));
        await ReadAsync<VehicleTypeResponse>(await PutAsync(actors.Bqt, $"/api/gui-xe/loai-xe/{type.Id}",
            new { name = Prefix + "Xe ba bánh", requiresPlate = false, isActive = false }));
        var (zone, slotId) = await ZoneWithAssignedSlotAsync(actors.Bqt, "L", household.Id);
        var vehicle = await CreateVehicleAsync(actors.Bqt, household.Id, motorbike, PlateAsTyped, slotId);
        await ReadAsync<VehicleResponse>(await PutAsync(actors.Bqt, $"/api/gui-xe/xe/{vehicle.Id}",
            new { vehicleTypeId = motorbike, plate = "30B-543.21", slotId }));
        await ReadAsync<VehicleResponse>(await PostAsync(actors.Bqt, $"/api/gui-xe/xe/{vehicle.Id}/ngung"));

        var logs = (await _accounts.LogsAfterAsync(mark)).Where(l => l.Username == actors.Roles.Bqt.Username).ToList();
        Assert.Equal(
            [AuditAction.CreateVehicleType, AuditAction.UpdateVehicleType, AuditAction.CreateParkingZone,
             AuditAction.UpdateParkingSlots, AuditAction.AssignParkingSlot, AuditAction.CreateVehicle,
             AuditAction.UpdateVehicle, AuditAction.StopVehicle],
            logs.Select(l => l.Action));
        Assert.All(logs, l => Assert.Equal(actors.Roles.Bqt.Id, l.UserId));
        Assert.Equal(zone.Id.ToString(), logs.Single(l => l.Action == AuditAction.CreateParkingZone).Target);
        Assert.Equal(vehicle.Id.ToString(), logs.Single(l => l.Action == AuditAction.CreateVehicle).Target);
        var text = string.Join("\n", logs.Select(l => $"{l.Username}|{l.Target}|{l.Detail}"));
        foreach (var secret in new[] { "29A12345", "29a-123.45", "123.45", "30B54321", "543.21", PersonalDataEncryptor.Prefix })
            Assert.DoesNotContain(secret, text, StringComparison.OrdinalIgnoreCase);
    }

    [Trait("Acceptance", "V11")]
    [SkippableFact]
    [Trait("PBI", "PBI-039")]
    public async Task RejectedWrites_AreNotAudited()
    {
        SkipIfNoDatabase();
        var actors = await StartAsync();
        var household = await NewHouseholdAsync("L2");
        var motorbike = await TypeIdAsync(actors.Bqt, "Xe máy");
        await CreateVehicleAsync(actors.Bqt, household.Id, motorbike, Plate);
        var mark = await _accounts.LastLogIdAsync();

        await PostAsync(actors.Bqt, "/api/gui-xe/xe", new { householdId = household.Id, vehicleTypeId = motorbike, plate = PlateAsTyped });
        await PostAsync(actors.Bqt, "/api/gui-xe/xe", new { householdId = household.Id, vehicleTypeId = motorbike, plate = "ABC" });
        await PostAsync(actors.Accountant, "/api/gui-xe/khu", new { code = ZoneCode("L"), name = "Không quyền", rows = 1, cols = 1 });

        var logs = (await _accounts.LogsAfterAsync(mark))
            .Where(l => l.Username == actors.Roles.Bqt.Username || l.Username == actors.Roles.Accountant.Username);
        Assert.Empty(logs);
    }
}

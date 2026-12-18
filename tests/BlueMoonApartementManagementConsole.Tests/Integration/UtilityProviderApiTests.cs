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
/// API nhà cung cấp điện, nước, internet trên app và PostgreSQL thật (PBI-040; AC-012, AC-013; G6-4, G6-7):
/// số tài khoản lưu bản mã và không vào nhật ký, kiểm dữ liệu, phân quyền BQT/Kế toán/Cư dân, cổng cờ ServicesV2.
/// Nhà cung cấp của test có tiền tố riêng và bị xóa khi xong (để GET /api/dien-nuoc của test cổng cờ vẫn thấy danh sách rỗng).
/// Cần PostgreSQL: đặt BLUEMOON_TEST_CONNECTION, nếu không các test sẽ bị skip.
/// </summary>
[Collection(SequentialDatabaseCollection.Name)]
[Trait("PBI", "PBI-040")]
public class UtilityProviderApiTests(BlueMoonAppFactory factory) : IClassFixture<BlueMoonAppFactory>, IAsyncLifetime
{
    private const string Account = "1234567890";
    private const string OtherAccount = "9876543210";
    private const string Phone = "0901234567";

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter() }
    };

    private readonly TestAccounts _accounts = new(factory);
    private readonly string _tag = "UP" + Guid.NewGuid().ToString("N")[..6].ToUpperInvariant();

    public Task InitializeAsync() => Task.CompletedTask;

    public async Task DisposeAsync()
    {
        if (BlueMoonAppFactory.ConnectionString is null) return;

        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            await db.ServiceProviders.Where(p => p.Name.StartsWith(_tag)).ExecuteDeleteAsync();
        }
        await _accounts.CleanupAsync();
    }

    // ===== Thêm, sửa, số tài khoản =====

    [Trait("Acceptance", "V2")]
    [Trait("Acceptance", "V11")]
    [SkippableFact]
    public async Task CreateAndUpdate_StoreTheBankAccountEncrypted_AndNeverLogItOrThePhone()
    {
        SkipIfNoDatabase();
        var roles = await ServicesTestSupport.SeedRolesAsync(_accounts, "up");
        var bqt = await LoginAsync(factory, roles.Bqt, UserRole.BQT);
        var mark = await _accounts.LastLogIdAsync();

        var created = await ReadAsync<ServiceProviderResponse>(await bqt.PostAsJsonAsync("/api/dien-nuoc", new
        {
            name = _tag + " Điện lực",
            serviceType = "Dien",
            phone = "0901 234 567",
            bankAccount = "1234 5678 90",
            unit = "kWh"
        }, Json));

        Assert.Equal((UtilityServiceType.Dien, Phone, Account, "kWh", true),
            (created.ServiceType, created.Phone, created.BankAccount, created.Unit, created.IsActive));
        var (rawAccount, rawPhone) = await RawAsync(created.Id);
        Assert.StartsWith("v1:", rawAccount);
        Assert.DoesNotContain(Account, rawAccount);
        Assert.Equal(Phone, rawPhone);

        var updated = await ReadAsync<ServiceProviderResponse>(await bqt.PutAsJsonAsync($"/api/dien-nuoc/{created.Id}", new
        {
            name = created.Name,
            phone = Phone,
            bankAccount = OtherAccount,
            unit = "kWh",
            isActive = false
        }, Json));
        Assert.Equal((OtherAccount, false), (updated.BankAccount, updated.IsActive));
        Assert.DoesNotContain(OtherAccount, (await RawAsync(created.Id)).Account);

        var listed = await ReadAsync<List<ServiceProviderResponse>>(await bqt.GetAsync("/api/dien-nuoc"));
        Assert.Equal(OtherAccount, Assert.Single(listed, p => p.Id == created.Id).BankAccount);

        var logs = (await _accounts.LogsAfterAsync(mark)).Where(l => l.Detail is not null).ToList();
        Assert.Contains(logs, l => l.Action == AuditAction.CreateServiceProvider && l.Target == created.Id.ToString());
        var update = Assert.Single(logs, l => l.Action == AuditAction.UpdateServiceProvider);
        Assert.Contains("đổi số tài khoản", update.Detail);
        Assert.Contains("ngừng sử dụng", update.Detail);
        // Không dòng nhật ký nào chứa số tài khoản hay số điện thoại, cũ lẫn mới
        Assert.DoesNotContain(logs, l => new[] { Account, OtherAccount, Phone }.Any(secret => l.Detail!.Contains(secret)));
    }

    [Trait("Acceptance", "V6")]
    [SkippableFact]
    public async Task InvalidData_IsRejected_AndNothingIsStored()
    {
        SkipIfNoDatabase();
        var roles = await ServicesTestSupport.SeedRolesAsync(_accounts, "up");
        var bqt = await LoginAsync(factory, roles.Bqt, UserRole.BQT);
        var name = _tag + " Nước";
        object Body(string? n = null, string? type = "Nuoc", string? phone = null, string? account = null, string? unit = "m³") =>
            new { name = n ?? name, serviceType = type, phone, bankAccount = account, unit };

        var cases = new (string Case, object Body)[]
        {
            ("thiếu tên", Body(n: "")),
            ("thiếu loại dịch vụ", Body(type: null)),
            ("loại dịch vụ lạ", Body(type: "Gas")),
            ("thiếu đơn vị", Body(unit: "")),
            ("đơn vị quá dài", Body(unit: new string('x', 21))),
            ("số điện thoại có chữ", Body(phone: "090abc4567")),
            ("số điện thoại quá ngắn", Body(phone: "1234567")),
            ("số tài khoản có chữ", Body(account: "12345a")),
            ("số tài khoản quá ngắn", Body(account: "12345")),
            ("số tài khoản quá dài", Body(account: new string('1', 21)))
        };
        foreach (var (label, body) in cases)
        {
            var response = await bqt.PostAsJsonAsync("/api/dien-nuoc", body, Json);
            Assert.True(response.StatusCode == HttpStatusCode.BadRequest,
                $"{label}: {(int)response.StatusCode} {await response.Content.ReadAsStringAsync()}");
        }
        Assert.Equal(0, await OwnCountAsync());

        await ReadAsync<ServiceProviderResponse>(await bqt.PostAsJsonAsync("/api/dien-nuoc", Body(), Json));
        // Trùng tên trong cùng loại, không phân biệt hoa thường; khác loại thì được
        var duplicate = await bqt.PostAsJsonAsync("/api/dien-nuoc", Body(n: name.ToLowerInvariant()), Json);
        Assert.Equal(HttpStatusCode.Conflict, duplicate.StatusCode);
        await ReadAsync<ServiceProviderResponse>(await bqt.PostAsJsonAsync("/api/dien-nuoc", Body(type: "Internet", unit: "gói"), Json));
        Assert.Equal(2, await OwnCountAsync());

        var missing = await bqt.PutAsJsonAsync("/api/dien-nuoc/999999",
            new { name, phone = (string?)null, bankAccount = (string?)null, unit = "m³", isActive = true }, Json);
        Assert.Equal(HttpStatusCode.NotFound, missing.StatusCode);
    }

    [Trait("Acceptance", "V6")]
    [SkippableFact]
    public async Task UpdatingToAnExistingNameOfTheSameType_IsConflict_AndTheTypeCannotChange()
    {
        SkipIfNoDatabase();
        var roles = await ServicesTestSupport.SeedRolesAsync(_accounts, "up");
        var bqt = await LoginAsync(factory, roles.Bqt, UserRole.BQT);
        var first = await CreateAsync(bqt, "A", "Dien", "kWh");
        var second = await CreateAsync(bqt, "B", "Dien", "kWh");

        var clash = await bqt.PutAsJsonAsync($"/api/dien-nuoc/{second.Id}", new
        {
            name = first.Name.ToUpperInvariant(), phone = (string?)null, bankAccount = (string?)null, unit = "kWh", isActive = true
        }, Json);
        Assert.Equal(HttpStatusCode.Conflict, clash.StatusCode);

        // Loại dịch vụ không có trong yêu cầu sửa: gửi kèm cũng không đổi
        var same = await ReadAsync<ServiceProviderResponse>(await bqt.PutAsJsonAsync($"/api/dien-nuoc/{second.Id}", new
        {
            name = second.Name, serviceType = "Nuoc", phone = (string?)null, bankAccount = (string?)null, unit = "kWh", isActive = true
        }, Json));
        Assert.Equal(UtilityServiceType.Dien, same.ServiceType);
    }

    // ===== Phân quyền và cờ =====

    [Trait("Acceptance", "V9")]
    [SkippableFact]
    public async Task Accountant_CanRead_ButCannotCreateOrUpdate()
    {
        SkipIfNoDatabase();
        var roles = await ServicesTestSupport.SeedRolesAsync(_accounts, "up");
        var bqt = await LoginAsync(factory, roles.Bqt, UserRole.BQT);
        var accountant = await LoginAsync(factory, roles.Accountant, UserRole.KE_TOAN);
        var resident = await LoginAsync(factory, roles.Resident, UserRole.CU_DAN);
        var anonymous = ServicesTestSupport.NewBrowserOf(factory);
        var provider = await CreateAsync(bqt, "A", "Dien", "kWh", Account);

        var listed = await ReadAsync<List<ServiceProviderResponse>>(await accountant.GetAsync("/api/dien-nuoc"));
        Assert.Contains(listed, p => p.Id == provider.Id);

        var create = new { name = _tag + " Khác", serviceType = "Dien", unit = "kWh" };
        var update = new { name = "Đổi tên", phone = (string?)null, bankAccount = (string?)null, unit = "kWh", isActive = false };
        Assert.Equal(HttpStatusCode.Forbidden, (await accountant.PostAsJsonAsync("/api/dien-nuoc", create, Json)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await accountant.PutAsJsonAsync($"/api/dien-nuoc/{provider.Id}", update, Json)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await resident.GetAsync("/api/dien-nuoc")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await resident.PostAsJsonAsync("/api/dien-nuoc", create, Json)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await anonymous.GetAsync("/api/dien-nuoc")).StatusCode);

        var after = await ReadAsync<List<ServiceProviderResponse>>(await bqt.GetAsync("/api/dien-nuoc"));
        var unchanged = Assert.Single(after, p => p.Id == provider.Id);
        Assert.Equal((provider.Name, true), (unchanged.Name, unchanged.IsActive));
        Assert.Equal(1, await OwnCountAsync());
    }

    [Trait("Acceptance", "V8")]
    [SkippableFact]
    public async Task WhenServicesTurnedOff_WritesReturnFeatureUnavailable_AndStoreNothing()
    {
        SkipIfNoDatabase();
        var roles = await ServicesTestSupport.SeedRolesAsync(_accounts, "up");
        await using var off = ServicesTestSupport.WithServicesV2(factory, enabled: false);
        var bqt = await LoginAsync(off, roles.Bqt, UserRole.BQT);

        var response = await bqt.PostAsJsonAsync("/api/dien-nuoc",
            new { name = _tag + " Điện", serviceType = "Dien", unit = "kWh" }, Json);

        var body = await response.Content.ReadAsStringAsync();
        Assert.True(response.StatusCode == HttpStatusCode.BadRequest, body);
        Assert.Contains("FEATURE_UNAVAILABLE", body);
        Assert.Equal(0, await OwnCountAsync());
    }

    // ===== Hàm hỗ trợ =====

    private static void SkipIfNoDatabase() =>
        Skip.If(BlueMoonAppFactory.ConnectionString is null, BlueMoonAppFactory.SkipReason);

    private static Task<HttpClient> LoginAsync(WebApplicationFactory<Program> app, AppUserEntity user, UserRole role) =>
        ServicesTestSupport.LoginAsync(app, user, role, TestAccounts.Password);

    private static async Task<T> ReadAsync<T>(HttpResponseMessage response, HttpStatusCode expected = HttpStatusCode.OK)
    {
        var body = await response.Content.ReadAsStringAsync();
        Assert.True(response.StatusCode == expected,
            $"{response.RequestMessage?.Method} {response.RequestMessage?.RequestUri} trả {(int)response.StatusCode}: {body}");
        return JsonSerializer.Deserialize<T>(body, Json)!;
    }

    private async Task<ServiceProviderResponse> CreateAsync(
        HttpClient bqt, string suffix, string type, string unit, string? bankAccount = null) =>
        await ReadAsync<ServiceProviderResponse>(await bqt.PostAsJsonAsync("/api/dien-nuoc",
            new { name = $"{_tag} {suffix}", serviceType = type, unit, bankAccount }, Json));

    private async Task<int> OwnCountAsync()
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        return await db.ServiceProviders.CountAsync(p => p.Name.StartsWith(_tag));
    }

    /// <summary>Đọc thẳng cột bằng Npgsql, không qua EF nên số tài khoản không bị giải mã.</summary>
    private static async Task<(string? Account, string? Phone)> RawAsync(int id)
    {
        await using var connection = new NpgsqlConnection(BlueMoonAppFactory.ConnectionString);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand(
            "SELECT \"BankAccount\", \"Phone\" FROM service_providers WHERE \"Id\" = @id", connection);
        command.Parameters.AddWithValue("id", id);
        await using var reader = await command.ExecuteReaderAsync();
        Assert.True(await reader.ReadAsync(), $"Không thấy nhà cung cấp {id}");
        return (reader.IsDBNull(0) ? null : reader.GetString(0), reader.IsDBNull(1) ? null : reader.GetString(1));
    }
}

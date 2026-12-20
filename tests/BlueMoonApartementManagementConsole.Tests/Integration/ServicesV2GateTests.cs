using System.Net;
using BlueMoonApartementManagementConsole.Tests.Integration.Acceptance;

namespace BlueMoonApartementManagementConsole.Tests.Integration;

/// <summary>
/// Cờ phát hành Features:ServicesV2 (AC-013) và phân quyền của API dịch vụ (G6-4): chạy trên app thật.
/// Bật (mặc định): BQT và Kế toán xem được, Cư dân bị 403, chưa đăng nhập bị 401.
/// Tắt: BQT và Kế toán nhận 400 FEATURE_UNAVAILABLE; Cư dân vẫn 403 và chưa đăng nhập vẫn 401 (đăng nhập, phân quyền chạy trước cổng).
/// Chưa có API ghi nào, nên thứ tự ANTIFORGERY trước FEATURE_UNAVAILABLE được kiểm ở bước làm API ghi.
/// </summary>
[Collection(SequentialDatabaseCollection.Name)]
public class ServicesV2GateTests(BlueMoonAppFactory factory)
    : AcceptanceTestBase(factory), IClassFixture<BlueMoonAppFactory>
{
    private const string FeatureUnavailable = "FEATURE_UNAVAILABLE";
    private static readonly string[] ServiceApis = ["/api/gui-xe", "/api/dien-nuoc"];

    [Trait("Acceptance", "V9")]
    [SkippableFact]
    [Trait("PBI", "PBI-039")]
    public async Task FlagOn_BqtAndAccountantCanOpenServiceApis_ResidentIsForbidden_AnonymousIsUnauthorized()
    {
        SkipIfNoDatabase();
        var roles = await ServicesTestSupport.SeedRolesAsync(Accounts, "gate");
        var bqt = await LoginAsync(roles.Bqt.Username, UserRole.BQT);
        var accountant = await LoginAsync(roles.Accountant.Username, UserRole.KE_TOAN);
        var resident = await LoginAsync(roles.Resident.Username, UserRole.CU_DAN);
        var anonymous = NewBrowser();

        foreach (var api in ServiceApis)
        {
            foreach (var (name, client) in new[] { ("BQT", bqt), ("Kế toán", accountant) })
            {
                var response = await client.GetAsync(api);
                Assert.True(response.StatusCode == HttpStatusCode.OK, $"{name} gọi {api} nhận {(int)response.StatusCode}");
                Assert.Equal("[]", (await response.Content.ReadAsStringAsync()).Trim());
            }

            Assert.Equal(HttpStatusCode.Forbidden, (await resident.GetAsync(api)).StatusCode);
            Assert.Equal(HttpStatusCode.Unauthorized, (await anonymous.GetAsync(api)).StatusCode);
        }
    }

    [Trait("Acceptance", "V8")]
    [SkippableFact]
    [Trait("PBI", "PBI-039")]
    public async Task FlagOff_BqtAndAccountantGetFeatureUnavailable_ResidentStaysForbidden_AnonymousStaysUnauthorized()
    {
        SkipIfNoDatabase();
        var roles = await ServicesTestSupport.SeedRolesAsync(Accounts, "gate");
        await using var app = ServicesTestSupport.WithServicesV2(Factory, enabled: false);
        var bqt = await ServicesTestSupport.LoginAsync(app, roles.Bqt, UserRole.BQT, Pw);
        var accountant = await ServicesTestSupport.LoginAsync(app, roles.Accountant, UserRole.KE_TOAN, Pw);
        var resident = await ServicesTestSupport.LoginAsync(app, roles.Resident, UserRole.CU_DAN, Pw);
        var anonymous = ServicesTestSupport.NewBrowserOf(app);

        foreach (var api in ServiceApis)
        {
            foreach (var (name, client) in new[] { ("BQT", bqt), ("Kế toán", accountant) })
            {
                var response = await client.GetAsync(api);
                Assert.True(response.StatusCode == HttpStatusCode.BadRequest, $"{name} gọi {api} nhận {(int)response.StatusCode}");
                var (code, message) = await UiFlow.ReadErrorAsync(response);
                Assert.Equal(FeatureUnavailable, code);
                Assert.Equal("Tính năng không khả dụng.", message);
            }

            Assert.Equal(HttpStatusCode.Forbidden, (await resident.GetAsync(api)).StatusCode);
            Assert.Equal(HttpStatusCode.Unauthorized, (await anonymous.GetAsync(api)).StatusCode);
        }
    }

    [Trait("Acceptance", "V8")]
    [SkippableFact]
    [Trait("PBI", "PBI-039")]
    public void FlagWithInvalidValue_StopsStartup()
    {
        SkipIfNoDatabase();
        using var app = Factory.WithWebHostBuilder(builder => builder.UseSetting("Features:ServicesV2", "abc"));

        Assert.ThrowsAny<Exception>(() => app.CreateClient());
    }
}

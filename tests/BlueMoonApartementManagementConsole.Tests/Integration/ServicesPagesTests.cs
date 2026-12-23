using System.Net;
using System.Text.RegularExpressions;
using BlueMoonApartementManagementConsole.Tests.Integration.Acceptance;

namespace BlueMoonApartementManagementConsole.Tests.Integration;

/// <summary>
/// Menu "Dịch vụ khác" và 3 trang Gửi xe, Điện nước, Bảo trì riêng (PBI-039, PBI-040, AC-013, G6-6): chạy trên app thật.
/// Menu hiện cho BQT và Kế toán khi cờ Features:ServicesV2 bật; Cư dân không thấy; cờ tắt thì ẩn hẳn.
/// Phần JS (chuyển tab, gắn lại khi enhancedload) kiểm bằng tests/js; F5 và Back/Forward thật là bước chạy tay.
/// </summary>
[Collection(SequentialDatabaseCollection.Name)]
public class ServicesPagesTests(BlueMoonAppFactory factory)
    : AcceptanceTestBase(factory), IClassFixture<BlueMoonAppFactory>
{
    private const string Unavailable = "Tính năng không khả dụng.";
    private const string ServicesGroup = "Dịch vụ khác";

    private static readonly string[] ServiceLinks = ["/dich-vu/gui-xe", "/dich-vu/dien-nuoc", "/dich-vu/bao-tri"];

    private static string[] MenuGroups(string html) =>
        Regex.Matches(html, "<summary class=\"nav-title\">(.*?)</summary>", RegexOptions.Singleline)
            .Select(m => Regex.Replace(m.Groups[1].Value, "<[^>]+>", string.Empty).Trim())
            .ToArray();

    private static string Breadcrumb(string title) => $"<span class=\"crumb-current\">{title}</span>";

    [Trait("Acceptance", "V9")]
    [SkippableFact]
    [Trait("PBI", "PBI-039")]
    public async Task FlagOn_MenuShowsServicesGroup_NextToFinance_ForBqtAndAccountant_ButNotResident()
    {
        SkipIfNoDatabase();
        var roles = await ServicesTestSupport.SeedRolesAsync(Accounts, "pages");

        foreach (var (user, role) in new[] { (roles.Bqt, UserRole.BQT), (roles.Accountant, UserRole.KE_TOAN) })
        {
            var html = (await UiFlow.GetAsync(await LoginAsync(user.Username, role), "/")).Html;
            var groups = MenuGroups(html);

            Assert.Equal(ServicesGroup, groups[Array.IndexOf(groups, "Tài chính") + 1]);
            // Thứ tự cố định: Gửi xe, Điện nước, Bảo trì riêng (G6-6)
            var positions = ServiceLinks.Select(link => html.IndexOf($"href=\"{link}\"", StringComparison.Ordinal)).ToArray();
            Assert.All(positions, p => Assert.True(p >= 0, $"{user.Username} thiếu một link dịch vụ"));
            Assert.Equal(positions.Order().ToArray(), positions);
        }

        var residentHtml = (await UiFlow.GetAsync(await LoginAsync(roles.Resident.Username, UserRole.CU_DAN), "/")).Html;
        Assert.DoesNotContain(ServicesGroup, MenuGroups(residentHtml));
        Assert.DoesNotContain("href=\"/dich-vu/", residentHtml);
    }

    [Trait("Acceptance", "V8")]
    [SkippableFact]
    [Trait("PBI", "PBI-039")]
    public async Task FlagOff_MenuHidesServicesGroup_ForEveryRole()
    {
        SkipIfNoDatabase();
        var roles = await ServicesTestSupport.SeedRolesAsync(Accounts, "pages");
        await using var app = ServicesTestSupport.WithServicesV2(Factory, enabled: false);

        foreach (var (user, role) in new[]
                 {
                     (roles.Bqt, UserRole.BQT), (roles.Accountant, UserRole.KE_TOAN), (roles.Resident, UserRole.CU_DAN)
                 })
        {
            var client = await ServicesTestSupport.LoginAsync(app, user, role, Pw);
            var html = (await UiFlow.GetAsync(client, "/")).Html;

            Assert.DoesNotContain(ServicesGroup, MenuGroups(html));
            Assert.DoesNotContain("href=\"/dich-vu/", html);
        }
    }

    [Trait("Acceptance", "V9")]
    [SkippableFact]
    [Trait("PBI", "PBI-039")]
    public async Task FlagOn_BqtAndAccountantOpenServicePages_WithPageShellAndBreadcrumb()
    {
        SkipIfNoDatabase();
        var roles = await ServicesTestSupport.SeedRolesAsync(Accounts, "pages");

        foreach (var (user, role) in new[] { (roles.Bqt, UserRole.BQT), (roles.Accountant, UserRole.KE_TOAN) })
        {
            var browser = await LoginAsync(user.Username, role);

            var parking = await UiFlow.GetAsync(browser, "/dich-vu/gui-xe");
            Assert.Equal(HttpStatusCode.OK, parking.Status);
            Assert.Contains("id=\"parkingPage\"", parking.Html);
            Assert.Contains("data-pk-tab=\"pkTabZones\"", parking.Html);
            Assert.Contains("data-pk-tab=\"pkTabVehicles\"", parking.Html);
            Assert.Contains(Breadcrumb("Gửi xe"), parking.Html);
            Assert.DoesNotContain(Unavailable, parking.Html);

            var utilities = await UiFlow.GetAsync(browser, "/dich-vu/dien-nuoc");
            Assert.Equal(HttpStatusCode.OK, utilities.Status);
            Assert.Contains("id=\"utilityPage\"", utilities.Html);
            foreach (var tab in new[] { "utTabProviders", "utTabRates", "utTabReadings" })
                Assert.Contains($"data-ut-tab=\"{tab}\"", utilities.Html);
            Assert.Contains(Breadcrumb("Điện nước"), utilities.Html);
            Assert.DoesNotContain(Unavailable, utilities.Html);
        }
    }

    [Trait("Acceptance", "V9")]
    [SkippableFact]
    [Trait("PBI", "PBI-040")]
    public async Task UtilitiesPage_ShowsEditControlsOnlyToBqt_AccountantSeesTablesAndPriceLookup()
    {
        SkipIfNoDatabase();
        var roles = await ServicesTestSupport.SeedRolesAsync(Accounts, "pages");
        // Phần chỉ BQT có (AuthorizeView QuanTriHeThong); JS dựa vào việc có các id này để cho chỉnh sửa
        string[] adminOnly = ["utProviderForm", "utFeeCreateOpen", "utFeeChangeOpen", "utFeeForm", "utOwnRateForm", "utOwnStopForm"];
        string[] forEveryone = ["utProviderRows", "utFeeProvider", "utFeePrices", "utHistoryRows", "utOwnRateRows", "utLookupForm", "utLookupResult",
            // Tab Chỉ số: BQT và Kế toán đều nhập chỉ số (G6-4)
            "utReadingsEmpty", "utReadingsArea", "utReadingPickForm", "utStepMark1", "utStepMark2", "utStepMark3",
            "utReadingStep2", "utReadingTitle", "utReadingHint", "utReadingSearch", "utReadingPendingOnly", "utReadingRows",
            "utReadingEmpty", "utReadingCount", "utReadingBack2", "utReadingNext2",
            "utReadingStep3", "utReviewSummary", "utReviewRows", "utReadingBack3", "utReadingSave"];

        var bqt = (await UiFlow.GetAsync(await LoginAsync(roles.Bqt.Username, UserRole.BQT), "/dich-vu/dien-nuoc")).Html;
        var accountant = (await UiFlow.GetAsync(await LoginAsync(roles.Accountant.Username, UserRole.KE_TOAN), "/dich-vu/dien-nuoc")).Html;

        foreach (var id in forEveryone)
        {
            Assert.Contains($"id=\"{id}\"", bqt);
            Assert.Contains($"id=\"{id}\"", accountant);
        }
        foreach (var id in adminOnly)
        {
            Assert.Contains($"id=\"{id}\"", bqt);
            Assert.DoesNotContain($"id=\"{id}\"", accountant);
        }
        Assert.Contains("css/utilities.css", accountant);
    }

    [Trait("Acceptance", "V12")]
    [SkippableFact]
    [Trait("PBI", "PBI-040")]
    public async Task UtilitiesPage_HasEveryElementIdThatTheScriptLooksUp()
    {
        SkipIfNoDatabase();
        var roles = await ServicesTestSupport.SeedRolesAsync(Accounts, "pages");
        var html = (await UiFlow.GetAsync(await LoginAsync(roles.Bqt.Username, UserRole.BQT), "/dich-vu/dien-nuoc")).Html;

        // Mọi id viết thẳng trong el('...') của utilities.js phải có trên trang BQT (trang đầy đủ nhất); thiếu id thì JS lỗi lúc nạp
        var script = File.ReadAllText(FindRepoFile("BlueMoonApartementManagementConsole/wwwroot/js/utilities.js"));
        var ids = System.Text.RegularExpressions.Regex.Matches(script, @"\bel\('([A-Za-z0-9]+)'\)")
            .Select(m => m.Groups[1].Value).Distinct().ToList();

        Assert.True(ids.Count > 40, $"Chỉ tìm thấy {ids.Count} id trong utilities.js");
        var missing = ids.Where(id => !html.Contains($"id=\"{id}\"")).ToList();
        Assert.True(missing.Count == 0, "Trang Điện nước thiếu id mà utilities.js tìm: " + string.Join(", ", missing));
    }

    [Trait("Acceptance", "V12")]
    [SkippableFact]
    [Trait("PBI", "PBI-040")]
    public async Task BillingPeriodsPage_HasEveryElementIdThatTheScriptLooksUp_AndOffersBothKinds()
    {
        SkipIfNoDatabase();
        var roles = await ServicesTestSupport.SeedRolesAsync(Accounts, "pages");
        var script = File.ReadAllText(FindRepoFile("BlueMoonApartementManagementConsole/wwwroot/js/billing-periods.js"));
        var ids = System.Text.RegularExpressions.Regex.Matches(script, @"\$\('#([A-Za-z0-9]+)'\)")
            .Select(m => m.Groups[1].Value).Distinct().ToList();
        Assert.True(ids.Count > 25, $"Chỉ tìm thấy {ids.Count} id trong billing-periods.js");

        // Kế toán lập kỳ như BQT (policy TaiChinh), nên cả hai thấy đủ phần tử và đủ hai loại kỳ
        foreach (var (user, role) in new[] { (roles.Bqt, UserRole.BQT), (roles.Accountant, UserRole.KE_TOAN) })
        {
            var html = (await UiFlow.GetAsync(await LoginAsync(user.Username, role), "/ky-thu")).Html;
            var missing = ids.Where(id => !html.Contains($"id=\"{id}\"")).ToList();
            Assert.True(missing.Count == 0, "Trang Kỳ thu thiếu id mà billing-periods.js tìm: " + string.Join(", ", missing));
            Assert.Contains("name=\"kind\"", html);
            Assert.Contains("value=\"PhiChungCu\"", html);
            Assert.Contains("value=\"ThuHo\"", html);
        }
    }

    [Trait("Acceptance", "V7")]
    [SkippableFact]
    [Trait("PBI", "PBI-040")]
    public async Task DebtReportPage_OffersUtilityFees_ButTheIncomeReportPageDoesNot()
    {
        SkipIfNoDatabase();
        var roles = await ServicesTestSupport.SeedRolesAsync(Accounts, "pages");
        var bqt = await LoginAsync(roles.Bqt.Username, UserRole.BQT);

        var debts = (await UiFlow.GetAsync(bqt, "/bao-cao/thu-cong-no")).Html;
        Assert.Contains("name=\"loaiKhoan\"", debts);
        Assert.Contains("value=\"ThuHo\"", debts);
        Assert.Contains("Thu hộ (điện, nước, internet)", debts);
        Assert.Contains("value=\"BatBuoc\"", debts);

        // Tiền thu hộ không phải doanh thu (G6-8): trang thu chi không có cột hay ô lọc Thu hộ
        var income = (await UiFlow.GetAsync(bqt, "/bao-cao/thu-chi")).Html;
        Assert.DoesNotContain("ThuHo", income);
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

    [Trait("Acceptance", "V9")]
    [SkippableFact]
    [Trait("PBI", "PBI-039")]
    public async Task ParkingPage_ShowsEditControlsOnlyToBqt_AccountantSeesTheGridReadOnly()
    {
        SkipIfNoDatabase();
        var roles = await ServicesTestSupport.SeedRolesAsync(Accounts, "pages");
        // Phần chỉ BQT có (AuthorizeView QuanTriHeThong); JS dựa vào việc có các id này để cho chỉnh sửa
        string[] adminOnly = ["pkZoneForm", "pkToolbar", "pkAssignForm", "pkVehicleForm", "pkTypeForm",
            "pkFeeCreateForm", "pkFeeRateForm"];
        string[] forEveryone = ["pkZoneSelect", "pkZoom", "pkGrid", "pkSearchForm", "pkVehicleRows", "pkFeeRows"];

        var bqt = (await UiFlow.GetAsync(await LoginAsync(roles.Bqt.Username, UserRole.BQT), "/dich-vu/gui-xe")).Html;
        var accountant = (await UiFlow.GetAsync(await LoginAsync(roles.Accountant.Username, UserRole.KE_TOAN), "/dich-vu/gui-xe")).Html;

        foreach (var id in forEveryone)
        {
            Assert.Contains($"id=\"{id}\"", bqt);
            Assert.Contains($"id=\"{id}\"", accountant);
        }
        foreach (var id in adminOnly)
        {
            Assert.Contains($"id=\"{id}\"", bqt);
            Assert.DoesNotContain($"id=\"{id}\"", accountant);
        }
        foreach (var label in new[] { "Ô trống", "Chỗ gửi xe", "Đã gán hộ" })
            Assert.Contains(label, accountant);
        Assert.Contains("css/parking.css", accountant);
    }

    [Trait("Acceptance", "V8")]
    [SkippableFact]
    [Trait("PBI", "PBI-039")]
    public async Task MaintenancePage_ShowsFundUi_ForFinanceRoles()
    {
        SkipIfNoDatabase();
        var roles = await ServicesTestSupport.SeedRolesAsync(Accounts, "pages");

        var page = await UiFlow.GetAsync(await LoginAsync(roles.Bqt.Username, UserRole.BQT), "/dich-vu/bao-tri");
        Assert.Equal(HttpStatusCode.OK, page.Status);
        Assert.Contains(Breadcrumb("Bảo trì riêng"), page.Html);
        Assert.Contains("id=\"maintenancePage\"", page.Html);
        Assert.Contains("mtExpenseForm", page.Html);
        Assert.DoesNotContain(Unavailable, page.Html);

        // Kế toán cũng dùng được (policy TaiChinh)
        var byAccountant = await UiFlow.GetAsync(
            await LoginAsync(roles.Accountant.Username, UserRole.KE_TOAN), "/dich-vu/bao-tri");
        Assert.Equal(HttpStatusCode.OK, byAccountant.Status);
        Assert.Contains("id=\"maintenancePage\"", byAccountant.Html);
    }

    [Trait("Acceptance", "V8")]
    [SkippableFact]
    [Trait("PBI", "PBI-039")]
    public async Task FlagOff_ServicePagesShowUnavailable_WithoutPageShell()
    {
        SkipIfNoDatabase();
        var roles = await ServicesTestSupport.SeedRolesAsync(Accounts, "pages");
        await using var app = ServicesTestSupport.WithServicesV2(Factory, enabled: false);
        var browser = await ServicesTestSupport.LoginAsync(app, roles.Accountant, UserRole.KE_TOAN, Pw);

        foreach (var (path, shellId) in new[] { ("/dich-vu/gui-xe", "parkingPage"), ("/dich-vu/dien-nuoc", "utilityPage") })
        {
            var page = await UiFlow.GetAsync(browser, path);

            Assert.Equal(HttpStatusCode.OK, page.Status);
            Assert.Contains(Unavailable, page.Html);
            // Không có khung trang gốc nên JS của trang không chạy và không gọi API
            Assert.DoesNotContain($"id=\"{shellId}\"", page.Html);
        }
    }

    [Trait("Acceptance", "V9")]
    [SkippableFact]
    [Trait("PBI", "PBI-039")]
    public async Task ServicePages_AreBlockedForResident_AndAnonymousGoesToLogin()
    {
        SkipIfNoDatabase();
        var roles = await ServicesTestSupport.SeedRolesAsync(Accounts, "pages");
        var resident = await LoginAsync(roles.Resident.Username, UserRole.CU_DAN);
        var anonymous = NewBrowser();

        foreach (var path in ServiceLinks)
        {
            var denied = await UiFlow.GetAsync(resident, path);
            Assert.True(denied.IsRedirect, $"Cư dân mở được {path}");
            Assert.Equal("/403", denied.RedirectPath);

            Assert.Equal("/login?ReturnUrl=" + Uri.EscapeDataString(path), (await UiFlow.GetAsync(anonymous, path)).RedirectPath);
        }
    }

    [Trait("Acceptance", "V8")]
    [SkippableFact]
    [Trait("PBI", "PBI-039")]
    public async Task FeeItemsServiceTab_PointsToServicePages_WhenFlagOn_AndReportsUnavailable_WhenOff()
    {
        SkipIfNoDatabase();
        var roles = await ServicesTestSupport.SeedRolesAsync(Accounts, "pages");

        var on = (await UiFlow.GetAsync(await LoginAsync(roles.Bqt.Username, UserRole.BQT), "/tai-chinh/khoan-thu")).Html;
        Assert.Contains("được quản lý ở mục Dịch vụ khác", on);
        Assert.Contains("<a href=\"/dich-vu/gui-xe\">Gửi xe</a>", on);
        Assert.Contains("<a href=\"/dich-vu/dien-nuoc\">Điện nước</a>", on);

        await using var app = ServicesTestSupport.WithServicesV2(Factory, enabled: false);
        var off = (await UiFlow.GetAsync(await ServicesTestSupport.LoginAsync(app, roles.Bqt, UserRole.BQT, Pw), "/tai-chinh/khoan-thu")).Html;
        Assert.DoesNotContain("được quản lý ở mục Dịch vụ khác", off);
        Assert.DoesNotContain("href=\"/dich-vu/", off);
        Assert.Contains(Unavailable, off);
    }
}

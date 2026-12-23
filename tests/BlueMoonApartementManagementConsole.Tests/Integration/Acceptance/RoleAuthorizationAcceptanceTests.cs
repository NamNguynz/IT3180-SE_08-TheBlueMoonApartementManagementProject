using System.Net;
using System.Text.RegularExpressions;
using BlueMoonApartementManagementConsole.Models.DTOs;
using BlueMoonApartementManagementConsole.Models.Entities;

namespace BlueMoonApartementManagementConsole.Tests.Integration.Acceptance;

/// <summary>
/// Tự động hóa docs/testing/acceptance_role_authorization.md (B1 – B9).
/// Cây tài khoản ở mục 3.1 của tài liệu được tạo thẳng trong DB (trừ B2, B8: đi qua luồng thật).
/// </summary>
[Collection(SequentialDatabaseCollection.Name)]
public class RoleAuthorizationAcceptanceTests(BlueMoonAppFactory factory)
    : AcceptanceTestBase(factory), IClassFixture<BlueMoonAppFactory>
{
    private const string RegisterOk = UiFlow.RegisterOk;
    private const string UsernameTaken = "Tài khoản này đã tồn tại.";

    private static readonly (string Path, string Title)[] AdminPages =
    [
        ("/quan-tri/tai-khoan", "Tài khoản & phân quyền"),
        ("/quan-tri/duyet-tai-khoan", "Duyệt tài khoản"),
        ("/quan-tri/nhat-ky", "Nhật ký thao tác")
    ];

    private static readonly string[] AdminApis = ["/api/tai-khoan", "/api/tai-khoan/cho-xac-nhan", "/api/nhat-ky"];

    private const string AccessDeniedTitle = "<h1>Không có quyền truy cập</h1>";
    private const string NotFoundTitle = "<h1>Không tìm thấy trang</h1>";

    // Link menu nhóm "Căn hộ & cư dân" đã có trang thật, vẫn phải giữ phân quyền như menu
    private static readonly (string Path, string Title)[] ResidentPages =
        [
            ("/can-ho/danh-sach", "<h1>Danh sách căn hộ</h1>"),
            ("/nhan-khau/ho", "<h1>Danh sách nhân khẩu</h1>"),
            ("/nhan-khau/bien-dong", "<h1>Biến động nhân khẩu</h1>"),
            ("/nhan-khau/bao-cao-cu-tru", "<h1>Báo cáo cư trú</h1>")
        ];
    // 2 route tạm đã có trang thật thay thế nên đã xóa @page khỏi InDevelopmentFinancePage.
    // Không còn trong menu; gõ trực tiếp phải ra trang NotFound cho mọi vai trò.
    private static readonly string[] RemovedPlaceholderPaths =
        ["/khoan-thu/danh-muc", "/don-gia"];
    // Tương tự với nhóm Tài chính (PBI-014: BillingPeriodsPage, PBI-016: PaymentsPage, PBI-019: DebtsPage): Kế toán mở được, Cư dân bị chặn
    private static readonly (string Path, string Title)[] FinancePages =
        [
            ("/tai-chinh/khoan-thu", "<h1>Khoản thu và đơn giá</h1>"),
            ("/ky-thu", "<h1>Kỳ thu và bảng kê phải thu</h1>"),
            ("/thu-tien", "<h1>Ghi nhận thu tiền</h1>"),
            ("/cong-no", "<h1>Công nợ và nhắc nộp</h1>"),
            ("/dong-gop", "<h1>Đợt đóng góp tự nguyện</h1>"),
            ("/doi-soat", "<h1>Đối soát chuyển khoản</h1>"),
            ("/chung-tu", "<h1>Chứng từ thu phí</h1>"),
            ("/bao-cao/thu-cong-no", "<h1>Báo cáo thu và công nợ</h1>"),
            ("/bao-cao/thu-chi", "<h1>Báo cáo thu chi</h1>")
        ];

    private static string RoleLine(string label) => $"<span class=\"account-role\">{label}</span>";

    /// <summary>Các link trên trang chủ mà người dùng bấm được: menu bên trái, thẻ truy cập nhanh, tên tài khoản.</summary>
    private static async Task<string[]> LinksOnHomeAsync(HttpClient browser)
    {
        var html = (await UiFlow.GetAsync(browser, "/")).Html;
        return Regex.Matches(html, "<a\\b[^>]*>")
            .Select(m => m.Value)
            .Where(tag => Regex.IsMatch(tag, "class=\"[^\"]*\\b(nav-link|quick-card|user-name)\\b"))
            .Select(tag => Regex.Match(tag, "href=\"([^\"]*)\"").Groups[1].Value)
            .Distinct()
            .ToArray();
    }

    [SkippableFact]
    [Trait("Acceptance", "B1")]
    public async Task B1_OwnAccounts_DuplicateRejected_RoleShownAfterLogin()
    {
        SkipIfNoDatabase();
        var adminId = await Accounts.AdminIdAsync();
        var bqtA = await Accounts.SeedAsync("bqt_a", UserRole.BQT, grantedById: adminId);
        var ketoanA1 = await Accounts.SeedAsync("ketoan_a1", UserRole.KE_TOAN, grantedById: bqtA.Id);
        var cudan = Accounts.Name("cudan_01");
        var browser = NewBrowser();

        Assert.Equal(RegisterOk, (await UiFlow.RegisterAsync(browser, cudan, Pw, "Cu Dan 01", UserRole.CU_DAN)).Alert);
        Assert.Equal(UsernameTaken, (await UiFlow.RegisterAsync(browser, cudan, "Khac@1234", "Trung ten", UserRole.KE_TOAN)).Alert);
        Assert.Equal(UsernameTaken, (await UiFlow.RegisterAsync(browser, bqtA.Username, Pw, "Trung ten", UserRole.CU_DAN)).Alert);

        (string Username, UserRole Role, string Label, string FullName)[] cases =
        [
            (cudan, UserRole.CU_DAN, "Cư Dân", "Cu Dan 01"),
            (ketoanA1.Username, UserRole.KE_TOAN, "Kế Toán", ketoanA1.FullName),
            (bqtA.Username, UserRole.BQT, "Ban Quản Trị", bqtA.FullName)
        ];
        foreach (var c in cases)
        {
            var home = await UiFlow.GetAsync(await LoginAsync(c.Username, c.Role), "/");
            Assert.Contains(RoleLine(c.Label), home.Html);
            Assert.Contains(c.FullName, home.Html);
        }
    }

    [SkippableFact]
    [Trait("Acceptance", "B2")]
    public async Task B2_SelfRegistration_IsResident_AndAccountantRoleComesFromAdmin()
    {
        SkipIfNoDatabase();
        var name = Accounts.Name("ketoan_tudk");
        var browser = NewBrowser();

        // Tự đăng ký chỉ tạo được Cư dân và được xác nhận ngay
        Assert.Equal(RegisterOk,
            (await UiFlow.RegisterAsync(browser, name, Pw, "Ke toan tu dang ky", UserRole.KE_TOAN)).Alert);
        await UiFlow.LoginOkAsync(browser, name, Pw, UserRole.CU_DAN);
        Assert.Contains(RoleLine("Cư Dân"), (await UiFlow.GetAsync(browser, "/")).Html);

        // Vai trò Kế toán do BQT cấp trong cây quyền
        var admin = await AdminAsync();
        var id = (await Accounts.FindAsync(name))!.Id;
        await UiFlow.GrantRoleAsync(admin, id, UserRole.KE_TOAN);
        await UiFlow.LogoutAsync(browser);

        await UiFlow.LoginOkAsync(browser, name, Pw, UserRole.KE_TOAN);
        Assert.Contains(RoleLine("Kế Toán"), (await UiFlow.GetAsync(browser, "/")).Html);
    }

    [SkippableFact]
    [Trait("Acceptance", "B3")]
    public async Task B3_MenuGroups_DependOnRole()
    {
        SkipIfNoDatabase();
        var adminId = await Accounts.AdminIdAsync();
        var bqtA = await Accounts.SeedAsync("bqt_a", UserRole.BQT, grantedById: adminId);
        var ketoan = await Accounts.SeedAsync("ketoan_a1", UserRole.KE_TOAN, grantedById: bqtA.Id);
        var cudan = await Accounts.SeedAsync("cudan_01", UserRole.CU_DAN);

        var expected = new[]
        {
            (bqtA.Username, UserRole.BQT, new[] { "Căn hộ và cư dân", "Tài chính", "Dịch vụ khác", "Báo cáo", "Quản trị" }),
            (ketoan.Username, UserRole.KE_TOAN, new[] { "Tài chính", "Dịch vụ khác", "Báo cáo" }),
            (cudan.Username, UserRole.CU_DAN, new[] { "Hộ của tôi", "Khoản nộp", "Tương tác cư dân" })
        };
        foreach (var (username, role, groups) in expected)
        {
            var html = (await UiFlow.GetAsync(await LoginAsync(username, role), "/")).Html;
            var shown = Regex.Matches(html, "<summary class=\"nav-title\">(.*?)</summary>", RegexOptions.Singleline)
                .Select(m => Regex.Replace(m.Groups[1].Value, "<[^>]+>", string.Empty).Trim())
                .ToArray();

            Assert.Equal(groups, shown);
            // Menu có thể bọc thêm <span> cho/icon; chỉ cần đảm bảo link Trang chủ vẫn có chữ.
            Assert.Contains(">Trang chủ<", html);
        }
    }

    [SkippableFact]
    [Trait("Acceptance", "B4")]
    public async Task B4_AdminPages_BlockedByUrl_ForNonAdmin_AndAnonymous()
    {
        SkipIfNoDatabase();
        var adminId = await Accounts.AdminIdAsync();
        var bqtA = await Accounts.SeedAsync("bqt_a", UserRole.BQT, grantedById: adminId);
        var ketoan = await Accounts.SeedAsync("ketoan_a1", UserRole.KE_TOAN, grantedById: bqtA.Id);
        var cudan = await Accounts.SeedAsync("cudan_01", UserRole.CU_DAN);

        foreach (var (username, role) in new[] { (ketoan.Username, UserRole.KE_TOAN), (cudan.Username, UserRole.CU_DAN) })
        {
            var browser = await LoginAsync(username, role);
            foreach (var (path, title) in AdminPages)
            {
                var page = await UiFlow.GetAsync(browser, path);
                Assert.True(page.IsRedirect, $"{username} mở được {path}");
                Assert.DoesNotContain($"<h1>{title}</h1>", page.Html);
                Assert.Equal("/403", page.RedirectPath);
            }
            // F1 đã sửa: trang /403 báo "Không có quyền truy cập", không còn ra trang "Không tìm thấy"
            var denied = await UiFlow.GetAsync(browser, "/403");
            Assert.Equal(HttpStatusCode.Forbidden, denied.Status);
            Assert.Contains(AccessDeniedTitle, denied.Html);
            Assert.DoesNotContain(NotFoundTitle, denied.Html);
        }

        var anonymous = NewBrowser();
        foreach (var (path, _) in AdminPages)
            Assert.Equal("/login?ReturnUrl=" + Uri.EscapeDataString(path), (await UiFlow.GetAsync(anonymous, path)).RedirectPath);

        var bqt = await LoginAsync(bqtA.Username, UserRole.BQT);
        foreach (var (path, title) in AdminPages)
        {
            var page = await UiFlow.GetAsync(bqt, path);
            Assert.Equal(HttpStatusCode.OK, page.Status);
            Assert.Contains($"<h1>{title}</h1>", page.Html);
        }
    }

    [SkippableFact]
    [Trait("Acceptance", "B5")]
    public async Task B5_AdminApis_Return403ForNonAdmin_401ForAnonymous_200ForAdmin()
    {
        SkipIfNoDatabase();
        var adminId = await Accounts.AdminIdAsync();
        var bqtA = await Accounts.SeedAsync("bqt_a", UserRole.BQT, grantedById: adminId);
        var ketoan = await Accounts.SeedAsync("ketoan_a1", UserRole.KE_TOAN, grantedById: bqtA.Id);
        var cudan = await Accounts.SeedAsync("cudan_01", UserRole.CU_DAN);

        (HttpClient Browser, HttpStatusCode Expected)[] callers =
        [
            (await LoginAsync(ketoan.Username, UserRole.KE_TOAN), HttpStatusCode.Forbidden),
            (await LoginAsync(cudan.Username, UserRole.CU_DAN), HttpStatusCode.Forbidden),
            (NewBrowser(), HttpStatusCode.Unauthorized),
            (await LoginAsync(bqtA.Username, UserRole.BQT), HttpStatusCode.OK)
        ];
        foreach (var (browser, expected) in callers)
            foreach (var api in AdminApis)
            {
                var response = await browser.GetAsync(api);
                Assert.Equal(expected, response.StatusCode);
                if (expected == HttpStatusCode.OK)
                    Assert.Equal("application/json", response.Content.Headers.ContentType?.MediaType);
            }
    }

    [SkippableFact]
    [Trait("Acceptance", "B6")]
    public async Task B6_ManageScope_FollowsGrantTree()
    {
        SkipIfNoDatabase();
        var adminId = await Accounts.AdminIdAsync();
        var bqtA = await Accounts.SeedAsync("bqt_a", UserRole.BQT, grantedById: adminId);
        var bqtB = await Accounts.SeedAsync("bqt_b", UserRole.BQT, grantedById: adminId);
        var ketoanA1 = await Accounts.SeedAsync("ketoan_a1", UserRole.KE_TOAN, grantedById: bqtA.Id);
        var ketoanTudk = await Accounts.SeedAsync("ketoan_tudk", UserRole.KE_TOAN, grantedById: adminId);
        var cudan = await Accounts.SeedAsync("cudan_01", UserRole.CU_DAN);

        async Task<Dictionary<string, AccountDto>> RowsSeenBy(HttpClient browser) =>
            (await UiFlow.GetJsonAsync<List<AccountDto>>(browser, "/api/tai-khoan"))
                .Where(a => a.Username == TestAccounts.AdminUsername || a.Username.StartsWith(Accounts.Prefix))
                .ToDictionary(a => a.Username);

        var byBqtA = await RowsSeenBy(await LoginAsync(bqtA.Username, UserRole.BQT));
        var byBqtB = await RowsSeenBy(await LoginAsync(bqtB.Username, UserRole.BQT));
        var byAdmin = await RowsSeenBy(await AdminAsync());

        // Bảng ở B6: dòng tài khoản | bqt_a | bqt_b | admin (true = có nút thao tác)
        var expected = new[]
        {
            (TestAccounts.AdminUsername, false, false, false),
            (bqtA.Username, false, false, true),
            (bqtB.Username, false, false, true),
            (ketoanA1.Username, true, false, true),
            (ketoanTudk.Username, false, false, true),
            (cudan.Username, true, true, true)
        };
        foreach (var (row, a, b, admin) in expected)
        {
            Assert.True(byBqtA[row].CanManage == a, $"bqt_a với dòng {row}");
            Assert.True(byBqtB[row].CanManage == b, $"bqt_b với dòng {row}");
            Assert.True(byAdmin[row].CanManage == admin, $"admin với dòng {row}");
        }

        Assert.Equal(bqtA.Id, byAdmin[ketoanA1.Username].GrantedById);
        Assert.Equal(adminId, byAdmin[ketoanTudk.Username].GrantedById);
    }

    [SkippableFact]
    [Trait("Acceptance", "B7")]
    public async Task B7_DisableTakesEffectImmediately_EnableRestoresAccess()
    {
        SkipIfNoDatabase();
        var adminId = await Accounts.AdminIdAsync();
        var bqtA = await Accounts.SeedAsync("bqt_a", UserRole.BQT, grantedById: adminId);
        var ketoan = await Accounts.SeedAsync("ketoan_a1", UserRole.KE_TOAN, grantedById: bqtA.Id);

        var browser2 = await LoginAsync(ketoan.Username, UserRole.KE_TOAN);
        var browser1 = await LoginAsync(bqtA.Username, UserRole.BQT);

        Assert.Equal(HttpStatusCode.NoContent, (await UiFlow.PostAsync(browser1, $"/api/tai-khoan/{ketoan.Id}/vo-hieu-hoa")).StatusCode);
        var row = (await UiFlow.GetJsonAsync<List<AccountDto>>(browser1, "/api/tai-khoan")).Single(a => a.Id == ketoan.Id);
        Assert.False(row.IsActive);

        var refreshed = await UiFlow.GetAsync(browser2, "/");
        Assert.StartsWith("/login", refreshed.RedirectPath);
        Assert.Equal(UiFlow.WrongCredentials, (await UiFlow.LoginAsync(browser2, ketoan.Username, Pw, UserRole.KE_TOAN)).Alert);

        Assert.Equal(HttpStatusCode.NoContent, (await UiFlow.PostAsync(browser1, $"/api/tai-khoan/{ketoan.Id}/kich-hoat")).StatusCode);
        Assert.True((await UiFlow.LoginAsync(browser2, ketoan.Username, Pw, UserRole.KE_TOAN)).IsRedirect);
    }

    [SkippableFact]
    [Trait("Acceptance", "B8")]
    public async Task B8_AuditLog_RecordsTheRealActor()
    {
        SkipIfNoDatabase();
        var mark = await Accounts.LastLogIdAsync();
        var admin = await AdminAsync();

        // admin tạo bqt_a, bqt_b. bqt_a (được cấp BQT) đổi mật khẩu tạm rồi tạo ketoan_a1
        var bqtA = await UiFlow.CreateAccountAsync(admin, Accounts.Name("bqt_a"), UserRole.CU_DAN);
        await UiFlow.CreateAccountAsync(admin, Accounts.Name("bqt_b"), UserRole.BQT);
        await UiFlow.GrantRoleAsync(admin, bqtA.Id, UserRole.BQT);
        var browserA = await LoginAsync(Accounts.Name("bqt_a"), UserRole.BQT, bqtA.TempPassword);
        Assert.Equal(HttpStatusCode.NoContent, (await UiFlow.ChangePasswordAsync(browserA, bqtA.TempPassword, Pw)).StatusCode);
        var ketoanA1 = await UiFlow.CreateAccountAsync(browserA, Accounts.Name("ketoan_a1"), UserRole.KE_TOAN);

        // admin xác nhận một tài khoản đang chờ duyệt (dữ liệu chuẩn bị thẳng trong DB)
        var tudk = await Accounts.SeedAsync("ketoan_tudk", UserRole.KE_TOAN, UserStatus.PendingApproval);
        Assert.Equal(HttpStatusCode.NoContent, (await UiFlow.PostAsync(admin, $"/api/tai-khoan/{tudk.Id}/xac-nhan")).StatusCode);

        // bqt_a vô hiệu hóa rồi kích hoạt ketoan_a1
        Assert.Equal(HttpStatusCode.NoContent, (await UiFlow.PostAsync(browserA, $"/api/tai-khoan/{ketoanA1.Id}/vo-hieu-hoa")).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await UiFlow.PostAsync(browserA, $"/api/tai-khoan/{ketoanA1.Id}/kich-hoat")).StatusCode);

        // cudan_01 đăng nhập sai mật khẩu: nhật ký ghi đúng người thực hiện
        var cudan = Accounts.Name("cudan_01");
        await UiFlow.RegisterAsync(NewBrowser(), cudan, Pw, "Cu Dan 01", UserRole.CU_DAN);
        await UiFlow.LoginAsync(NewBrowser(), cudan, "SaiMatKhau@1", UserRole.CU_DAN);

        var logs = await Accounts.LogsAfterAsync(mark);
        void AssertLogged(AuditAction action, string actor, int? target)
        {
            Assert.Contains(logs, l => l.Action == action && l.Username == actor
                && (target is null || l.Target == target.Value.ToString()));
        }

        AssertLogged(AuditAction.CreateAccount, TestAccounts.AdminUsername, bqtA.Id);
        AssertLogged(AuditAction.GrantRole, TestAccounts.AdminUsername, bqtA.Id);
        AssertLogged(AuditAction.CreateAccount, Accounts.Name("bqt_a"), ketoanA1.Id);
        AssertLogged(AuditAction.ApproveAccount, TestAccounts.AdminUsername, tudk.Id);
        AssertLogged(AuditAction.DisableAccount, Accounts.Name("bqt_a"), ketoanA1.Id);
        AssertLogged(AuditAction.EnableAccount, Accounts.Name("bqt_a"), ketoanA1.Id);
        Assert.Contains(logs, l => l.Action == AuditAction.LoginFailed && l.Username == cudan
            && l.Detail!.StartsWith("Sai mật khẩu"));
    }

    [SkippableFact]
    [Trait("Acceptance", "B9")]
    public async Task B9_EveryLinkOnHome_Opens_AndInDevelopmentPages_KeepRoleRules()
    {
        SkipIfNoDatabase();
        var adminId = await Accounts.AdminIdAsync();
        var bqtA = await Accounts.SeedAsync("bqt_a", UserRole.BQT, grantedById: adminId);
        var ketoan = await Accounts.SeedAsync("ketoan_a1", UserRole.KE_TOAN, grantedById: bqtA.Id);
        var cudan = await Accounts.SeedAsync("cudan_01", UserRole.CU_DAN);

        var bqt = await LoginAsync(bqtA.Username, UserRole.BQT);
        var accountant = await LoginAsync(ketoan.Username, UserRole.KE_TOAN);
        var resident = await LoginAsync(cudan.Username, UserRole.CU_DAN);

        // Phần 1 (F3): mọi link người dùng thấy trên trang chủ đều mở được, không link nào ra "Không tìm thấy trang"
        (UserRole Role, HttpClient Browser)[] users = [(UserRole.BQT, bqt), (UserRole.KE_TOAN, accountant), (UserRole.CU_DAN, resident)];
        foreach (var (role, browser) in users)
        {
            var links = await LinksOnHomeAsync(browser);
            Assert.Contains("/", links);
            foreach (var link in links)
            {
                var page = await UiFlow.GetAsync(browser, link);
                Assert.True(page.Status == HttpStatusCode.OK, $"{role} mở {link}: trả {(int)page.Status} {page.RedirectPath}");
                Assert.DoesNotContain(NotFoundTitle, page.Html);
            }
        }
        // Mọi link trang thật trong danh sách kỳ vọng phải có trên trang chủ.
        // 2 đường dẫn tạm chỉ gõ trực tiếp, không còn ở menu nên không tính vào đây.
        var expectedRealPaths = ResidentPages.Select(p => p.Path).Concat(FinancePages.Select(p => p.Path)).ToHashSet();
        var homeLinks = (await LinksOnHomeAsync(bqt)).ToHashSet();
        Assert.True(expectedRealPaths.IsSubsetOf(homeLinks),
            "Link trang chủ thiếu trong danh sách kỳ vọng: " + string.Join(", ", expectedRealPaths.Except(homeLinks)));

        // Phần 2: 2 route tạm đã gỡ @page => không còn trên menu và không còn được bảo vệ bởi policy TaiChinh.
        // Gõ trực tiếp thì ai cũng thấy trang NotFound (không redirect /403 hay /login).
        var anonymous = NewBrowser();
        var accountantHomeLinks = (await LinksOnHomeAsync(accountant)).ToHashSet();
        foreach (var path in RemovedPlaceholderPaths)
        {
            Assert.DoesNotContain(path, homeLinks);
            Assert.DoesNotContain(path, accountantHomeLinks);

            foreach (var (_, browser) in users)
            {
                var page = await UiFlow.GetAsync(browser, path);
                Assert.Equal(HttpStatusCode.NotFound, page.Status);
                Assert.Null(page.RedirectPath);
                Assert.Contains(NotFoundTitle, page.Html);
            }
            var anonymousPage = await UiFlow.GetAsync(anonymous, path);
            Assert.Equal(HttpStatusCode.NotFound, anonymousPage.Status);
            Assert.Null(anonymousPage.RedirectPath);
            Assert.Contains(NotFoundTitle, anonymousPage.Html);
        }

        // Phần 3: trang thật giữ phân quyền như menu: BQT mở được, Kế toán chỉ mở được trang
        // nhóm Tài chính, Cư dân bị chặn, khách phải đăng nhập
        foreach (var (path, title) in ResidentPages.Concat(FinancePages))
        {
            Assert.Contains(title, (await UiFlow.GetAsync(bqt, path)).Html);

            var byAccountant = await UiFlow.GetAsync(accountant, path);
            if (FinancePages.Any(p => p.Path == path))
                Assert.Contains(title, byAccountant.Html);
            else
                Assert.Equal("/403", byAccountant.RedirectPath);

            Assert.Equal("/403", (await UiFlow.GetAsync(resident, path)).RedirectPath);
            Assert.Equal("/login?ReturnUrl=" + Uri.EscapeDataString(path), (await UiFlow.GetAsync(anonymous, path)).RedirectPath);
        }
    }
}

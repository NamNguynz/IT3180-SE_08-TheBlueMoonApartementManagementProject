using System.Reflection;
using BlueMoonApartementManagementConsole.Controllers;
using BlueMoonApartementManagementConsole.Components.Pages;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc.Routing;
using ComponentRoute = Microsoft.AspNetCore.Components.RouteAttribute;

namespace BlueMoonApartementManagementConsole.Tests.Security;

/// <summary>
/// Kiểm tra controller và trang có gắn đúng [Authorize] / policy, bằng reflection, không cần chạy app.
/// Việc policy nào ứng với vai trò nào nằm trong Program.cs, được kiểm bằng acceptance test.
/// </summary>
public class AuthorizationMetadataTests
{
    private const string AdminPolicy = "QuanTriHeThong";
    private const string FinancePolicy = "TaiChinh";

    /// <summary>Các trang được phép truy cập khi chưa đăng nhập.</summary>
    private static readonly Type[] PublicPages = [typeof(Login), typeof(NotFound), typeof(Error), typeof(AccessDenied)];

    private static AuthorizeAttribute[] AuthorizeOf(Type type) =>
        type.GetCustomAttributes<AuthorizeAttribute>(inherit: true).ToArray();

    // ===== R16: API controller =====

    [Theory]
    [Trait("TestId", "R16")]
    [InlineData(typeof(AccountController))]
    [InlineData(typeof(AccountApprovalController))]
    [InlineData(typeof(AuditLogController))]
    [InlineData(typeof(ApartmentProfileController))]
    [InlineData(typeof(HouseholdProfileController))]
    [InlineData(typeof(ResidentChangeController))]
    [InlineData(typeof(ResidentController))]
    [InlineData(typeof(ResidenceReportController))]
    public void AdminControllers_RequireAdminPolicy(Type controller)
    {
        var attrs = AuthorizeOf(controller);

        Assert.Contains(attrs, a => a.Policy == AdminPolicy);
    }

    [Theory]
    [Trait("TestId", "R16")]
    [InlineData(typeof(BillingPeriodController))]
    [InlineData(typeof(PaymentController))]
    [InlineData(typeof(DebtController))]
    [InlineData(typeof(ReportController))]
    [InlineData(typeof(ParkingController))]
    [InlineData(typeof(UtilityController))]
    public void FinanceControllers_RequireFinancePolicy(Type controller)
    {
        var attrs = AuthorizeOf(controller);

        Assert.Contains(attrs, a => a.Policy == FinancePolicy);
    }

    /// <summary>
    /// G6-4: BQT sửa cấu hình dịch vụ, Kế toán chỉ xem và ghi nhận phí. Controller dịch vụ gắn TaiChinh ở cấp lớp
    /// (BQT và Kế toán), nên mọi API ghi (không phải GET) phải gắn thêm QuanTriHeThong; hai policy cùng thỏa thì chỉ BQT gọi được.
    /// Ngoại lệ là API "ghi nhận phí" Kế toán được làm, liệt kê ở đây: nhập và sửa chỉ số công tơ điện, nước.
    /// </summary>
    private static readonly string[] AccountantWriteActions =
    [
        $"{nameof(UtilityController)}.{nameof(UtilityController.RecordUsage)}",
        $"{nameof(UtilityController)}.{nameof(UtilityController.UpdateUsage)}"
    ];

    [Fact]
    [Trait("TestId", "R16")]
    public void AccountantWriteActions_AreFinanceOnly_NotAdminOnly()
    {
        foreach (var name in AccountantWriteActions)
        {
            var method = typeof(UtilityController).GetMethod(name[(name.IndexOf('.') + 1)..])!;
            var policies = method.GetCustomAttributes<AuthorizeAttribute>().Select(a => a.Policy).ToList();
            Assert.DoesNotContain(AdminPolicy, policies);
        }
    }

    [Theory]
    [Trait("TestId", "R16")]
    [InlineData(typeof(ParkingController))]
    [InlineData(typeof(UtilityController))]
    public void ServiceControllers_WriteActions_RequireAdminPolicy_ExceptAccountantFeeRecording(Type controller)
    {
        var writeActions = controller
            .GetMethods(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly)
            .Where(m => m.GetCustomAttributes<HttpMethodAttribute>().Any(a => !a.HttpMethods.All(IsReadMethod)))
            .Where(m => !AccountantWriteActions.Contains($"{controller.Name}.{m.Name}"))
            .ToList();

        var missing = writeActions
            .Where(m => !m.GetCustomAttributes<AuthorizeAttribute>().Any(a => a.Policy == AdminPolicy))
            .Select(m => $"{controller.Name}.{m.Name}")
            .ToList();

        Assert.True(missing.Count == 0, "API ghi thiếu policy QuanTriHeThong: " + string.Join(", ", missing));
    }

    private static bool IsReadMethod(string method) =>
        method is "GET" or "HEAD" or "OPTIONS";

    [Fact]
    [Trait("TestId", "R16")]
    public void ProfileController_RequiresAuthenticatedUser()
    {
        Assert.NotEmpty(AuthorizeOf(typeof(ProfileController)));
    }

    [Theory]
    [Trait("TestId", "R16")]
    [InlineData(typeof(AccountController))]
    [InlineData(typeof(AccountApprovalController))]
    [InlineData(typeof(AuditLogController))]
    [InlineData(typeof(ApartmentProfileController))]
    [InlineData(typeof(HouseholdProfileController))]
    [InlineData(typeof(ResidentChangeController))]
    [InlineData(typeof(ResidentController))]
    [InlineData(typeof(ResidenceReportController))]
    [InlineData(typeof(BillingPeriodController))]
    [InlineData(typeof(PaymentController))]
    [InlineData(typeof(DebtController))]
    [InlineData(typeof(ReportController))]
    [InlineData(typeof(ParkingController))]
    [InlineData(typeof(UtilityController))]
    [InlineData(typeof(ProfileController))]
    public void ControllerActions_DoNotBypassAuthorization(Type controller)
    {
        var anonymousActions = controller
            .GetMethods(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly)
            .Where(m => m.GetCustomAttribute<AllowAnonymousAttribute>() is not null)
            .Select(m => m.Name)
            .ToList();

        Assert.Empty(anonymousActions);
    }

    // ===== R17: Trang =====

    [Theory]
    [Trait("TestId", "R17")]
    [InlineData(typeof(AccountManagementPage))]
    [InlineData(typeof(AccountApprovalPage))]
    [InlineData(typeof(AuditLogPage))]
    [InlineData(typeof(ApartmentListPage))]
    [InlineData(typeof(ResidentListPage))]
    [InlineData(typeof(ResidentChangesPage))]
    [InlineData(typeof(ResidenceReportPage))]
    public void AdminPages_RequireAdminPolicy(Type page)
    {
        var attrs = AuthorizeOf(page);

        Assert.Contains(attrs, a => a.Policy == AdminPolicy);
    }

    [Theory]
    [Trait("TestId", "R17")]
    [InlineData(typeof(FeeItems))]
    [InlineData(typeof(BillingPeriodsPage))]
    [InlineData(typeof(PaymentsPage))]
    [InlineData(typeof(ParkingPage))]
    [InlineData(typeof(UtilitiesPage))]
    [InlineData(typeof(PrivateMaintenancePage))]
    [InlineData(typeof(DebtsPage))]
    [InlineData(typeof(DebtReportPage))]
    [InlineData(typeof(IncomeReportPage))]
    public void FinancePages_RequireFinancePolicy(Type page)
    {
        var attrs = AuthorizeOf(page);

        Assert.Contains(attrs, a => a.Policy == FinancePolicy);
    }

    [Theory]
    [Trait("TestId", "R17")]
    [InlineData(typeof(ProfilePage))]
    [InlineData(typeof(WelcomePage))]
    public void UserPages_RequireAuthenticatedUser(Type page)
    {
        Assert.NotEmpty(AuthorizeOf(page));
    }

    // ===== R18: Chống quên gắn quyền khi thêm trang mới =====

    [Fact]
    [Trait("TestId", "R18")]
    public void EveryRoutablePage_ExceptPublicOnes_RequiresAuthorization()
    {
        var routablePages = typeof(Login).Assembly.GetTypes()
            .Where(t => t.GetCustomAttributes<ComponentRoute>(inherit: false).Any())
            .ToList();

        // Đảm bảo test thực sự tìm thấy các trang, không pass vì danh sách rỗng
        Assert.True(routablePages.Count >= PublicPages.Length + 5,
            $"Chỉ tìm thấy {routablePages.Count} trang có @page.");

        var unprotected = routablePages
            .Where(t => !PublicPages.Contains(t))
            .Where(t => AuthorizeOf(t).Length == 0)
            .Select(t => t.FullName)
            .ToList();

        Assert.True(unprotected.Count == 0,
            "Các trang sau có @page nhưng thiếu [Authorize]: " + string.Join(", ", unprotected));
    }

    [Fact]
    [Trait("TestId", "R18")]
    public void PublicPages_AreReallyPublic()
    {
        // Nếu sau này trang Login bị gắn [Authorize] thì không ai đăng nhập được
        Assert.All(PublicPages, p => Assert.Empty(AuthorizeOf(p)));
    }

    // ===== R19: Mỗi route chỉ thuộc một trang =====

    /// <summary>
    /// Trang tạm (nếu còn) và trang thật không được cùng một route.
    /// Khi làm trang thật mà quên xóa dòng @page ở trang tạm thì app lỗi khi mở link đó.
    /// </summary>
    [Fact]
    [Trait("TestId", "R19")]
    public void EachRoute_BelongsToOnlyOnePage()
    {
        var duplicated = typeof(Login).Assembly.GetTypes()
            .SelectMany(t => t.GetCustomAttributes<ComponentRoute>(inherit: false)
                .Select(r => (Route: r.Template.TrimEnd('/').ToLowerInvariant(), Page: t.Name)))
            .GroupBy(x => x.Route)
            .Where(g => g.Count() > 1)
            .Select(g => $"{g.Key} ({string.Join(", ", g.Select(x => x.Page))})")
            .ToList();

        Assert.True(duplicated.Count == 0,
            "Các route sau thuộc nhiều trang, hãy xóa dòng @page ở trang tạm InDevelopment*Page: " + string.Join("; ", duplicated));
    }
}

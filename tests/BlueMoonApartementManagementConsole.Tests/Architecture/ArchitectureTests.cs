using System.Reflection;
using BlueMoonApartementManagementConsole.Components;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using NetArchTest.Rules;

namespace BlueMoonApartementManagementConsole.Tests.Architecture;

/// <summary>
/// Luật kiến trúc A6 trong .claude/refactor/01-layering.md (NetArchTest).
/// Các vi phạm đã biết được khai báo đúng bằng danh sách dưới đây: sửa xong vi phạm thì cập nhật danh sách,
/// nhưng không được thêm ngoại lệ mới mà không có lý do và mã L tương ứng.
/// Luật module ghi chéo (A6.10) và kiểu chết (A6.12) kiểm bằng review thủ công, không tự động hoàn toàn.
/// </summary>
public class ArchitectureTests
{
    private static readonly Assembly AppAssembly = typeof(App).Assembly;

    private const string Components = "BlueMoonApartementManagementConsole.Components";
    private const string Services = "BlueMoonApartementManagementConsole.BackEnd.Services";
    private const string Repositories = "BlueMoonApartementManagementConsole.BackEnd.Repositories";
    private const string Controllers = "BlueMoonApartementManagementConsole.BackEnd.Controllers";
    private const string DbContexts = "BlueMoonApartementManagementConsole.BackEnd.Infrastructures.Persistences.DBContexts";

    /// <summary>Các type trong namespace <paramref name="layer"/> có phụ thuộc vào <paramref name="dependency"/>.</summary>
    private static string[] DependingOn(string layer, string dependency) =>
        Types.InAssembly(AppAssembly)
            .That().ResideInNamespace(layer)
            .And().HaveDependencyOn(dependency)
            .GetTypes()
            .Select(t => t.Name)
            .Order(StringComparer.Ordinal)
            .ToArray();

    // ===== A6.1–A6.3: View không biết DbContext/Repository/Service =====

    [Fact]
    public void View_DoesNotDependOn_DbContext_ExceptKnownViolations()
    {
        // Ngoại lệ đã biết L1–L3, sẽ xóa ở giai đoạn G2 (P2c/P2d)
        Assert.Equal(["DashboardLayout", "ProfilePage", "WelcomePage"], DependingOn(Components, DbContexts));
    }

    [Fact]
    public void View_DoesNotDependOn_Repositories()
    {
        Assert.Empty(DependingOn(Components, Repositories));
    }

    [Fact]
    public void View_DoesNotDependOn_Services_ExceptLogin()
    {
        // Ngoại lệ L4: Login.razor gọi IAuthService, sẽ xử lý ở G2 (P2e)
        Assert.Equal(["Login"], DependingOn(Components, Services));
    }

    // ===== A6.4: Controller chỉ phụ thuộc Service =====

    [Fact]
    public void Controller_DoesNotDependOn_Repositories_ExceptProfileController()
    {
        // Ngoại lệ L6: ProfileController dùng IAppUserRepo, sẽ sửa ở G1 (P2b)
        Assert.Equal(["ProfileController"], DependingOn(Controllers, Repositories));
    }

    [Fact]
    public void Controller_DoesNotDependOn_DbContext()
    {
        Assert.Empty(DependingOn(Controllers, DbContexts));
    }

    // ===== A6.5–A6.6: Service không biết DbContext/Controller/View =====

    [Fact]
    public void Service_DoesNotDependOn_DbContext_ExceptBuildingService()
    {
        // Ngoại lệ L5: BuildingService dùng AppDbContext, sẽ sửa ở G1 (P2a)
        Assert.Equal(["BuildingService"], DependingOn(Services, DbContexts));
    }

    [Fact]
    public void Service_DoesNotDependOn_ControllersOrView()
    {
        Assert.Empty(DependingOn(Services, Controllers));
        Assert.Empty(DependingOn(Services, Components));
    }

    // ===== A6.7–A6.8: Repository/DbContext không phụ thuộc ngược =====

    [Fact]
    public void Repository_DoesNotDependOn_ServicesControllersOrView()
    {
        Assert.Empty(DependingOn(Repositories, Services));
        Assert.Empty(DependingOn(Repositories, Controllers));
        Assert.Empty(DependingOn(Repositories, Components));
    }

    [Fact]
    public void DbContext_DoesNotDependOn_ServicesControllersOrView()
    {
        Assert.Empty(DependingOn(DbContexts, Services));
        Assert.Empty(DependingOn(DbContexts, Controllers));
        Assert.Empty(DependingOn(DbContexts, Components));
    }

    // ===== A6.11: endpoint công khai phải có [Authorize] =====

    [Fact]
    public void EveryControllerAction_HasAuthorize()
    {
        var controllers = AppAssembly.GetTypes()
            .Where(t => !t.IsAbstract && typeof(ControllerBase).IsAssignableFrom(t))
            .ToList();
        Assert.NotEmpty(controllers);

        var missing = new List<string>();
        foreach (var controller in controllers)
        {
            var classHasAuthorize = controller.GetCustomAttributes<AuthorizeAttribute>(inherit: true).Any();
            var actions = controller.GetMethods(
                BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly);
            foreach (var action in actions)
            {
                if (action.IsSpecialName) continue;
                var methodHasAuthorize = action.GetCustomAttributes<AuthorizeAttribute>(inherit: true).Any();
                if (!classHasAuthorize && !methodHasAuthorize)
                    missing.Add($"{controller.Name}.{action.Name}");
            }
        }

        Assert.True(missing.Count == 0, "Thiếu [Authorize]: " + string.Join(", ", missing));
    }
}

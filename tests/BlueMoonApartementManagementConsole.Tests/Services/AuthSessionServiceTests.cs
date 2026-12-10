using System.Security.Claims;
using BlueMoonApartementManagementConsole.Infrastructure.Security;
using BlueMoonApartementManagementConsole.Models;
using BlueMoonApartementManagementConsole.Models.Entities;
using BlueMoonApartementManagementConsole.Services;

namespace BlueMoonApartementManagementConsole.Tests.Services;

/// <summary>Claim đăng nhập do AuthSessionService dựng: vai trò mạnh nhất làm active, giữ đủ danh sách vai trò.</summary>
public class AuthSessionServiceTests
{
    [Fact]
    public void BuildPrincipal_UsesStrongestRole_AndListsAllRoles()
    {
        var user = new AppUserEntity
        {
            Id = 5,
            Username = "nguoidung",
            FullName = "Nguyễn Văn Dùng",
            Role = UserRole.BQT,
            SecurityStamp = "stamp-01"
        };
        user.AddRole(UserRole.CU_DAN);

        var principal = new AuthSessionService().BuildPrincipal(user);

        Assert.Equal("5", principal.FindFirst(ClaimTypes.NameIdentifier)?.Value);
        Assert.Equal("nguoidung", principal.FindFirst(ClaimTypes.Name)?.Value);
        Assert.Equal("Nguyễn Văn Dùng", principal.FindFirst("full_name")?.Value);
        Assert.Equal("BQT", principal.FindFirst(ClaimTypes.Role)?.Value);
        Assert.Equal("BQT", principal.FindFirst("active_role")?.Value);
        Assert.Equal("BQT,CU_DAN", principal.FindFirst("available_roles")?.Value);
        Assert.Equal("stamp-01", principal.FindFirst(AppClaimTypes.SecurityStamp)?.Value);
    }
}

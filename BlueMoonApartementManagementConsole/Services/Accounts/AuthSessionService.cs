using System.Security.Claims;
using BlueMoonApartementManagementConsole.Infrastructure.Security;
using BlueMoonApartementManagementConsole.Models;
using BlueMoonApartementManagementConsole.Models.Entities;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;

namespace BlueMoonApartementManagementConsole.Services;

/// <summary>
/// Dựng claim đăng nhập và ký cookie. Tách khỏi Login.razor để phần bảo mật của luồng đăng nhập
/// nằm ở service; View chỉ còn gọi service (ngoại lệ RX2 đã ghi trong .claude/docs/architecture.md).
/// </summary>
public interface IAuthSessionService
{
    ClaimsPrincipal BuildPrincipal(AppUserEntity user);
    Task SignInAsync(HttpContext httpContext, AppUserEntity user);
}

public sealed class AuthSessionService : IAuthSessionService
{
    public ClaimsPrincipal BuildPrincipal(AppUserEntity user)
    {
        var available = user.RoleList;
        var active = AppUserEntity.StrongestRole(available);
        var claims = new List<Claim>
        {
            new(ClaimTypes.NameIdentifier, user.Id.ToString()),
            new(ClaimTypes.Name, user.Username),
            new("full_name", user.FullName),
            new(ClaimTypes.Role, active.ToString()),
            new("active_role", active.ToString()),
            new("available_roles", string.Join(",", available)),
            new(AppClaimTypes.SecurityStamp, user.SecurityStamp)
        };

        return new ClaimsPrincipal(
            new ClaimsIdentity(claims, CookieAuthenticationDefaults.AuthenticationScheme));
    }

    public Task SignInAsync(HttpContext httpContext, AppUserEntity user) =>
        httpContext.SignInAsync(
            CookieAuthenticationDefaults.AuthenticationScheme,
            BuildPrincipal(user),
            new AuthenticationProperties { IsPersistent = false });
}

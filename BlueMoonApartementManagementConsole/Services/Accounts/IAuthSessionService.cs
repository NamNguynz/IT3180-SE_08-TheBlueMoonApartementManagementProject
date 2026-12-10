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

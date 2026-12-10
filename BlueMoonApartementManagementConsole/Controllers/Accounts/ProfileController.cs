using System.Security.Claims;
using BlueMoonApartementManagementConsole.Infrastructure.Security;
using BlueMoonApartementManagementConsole.Models;
using BlueMoonApartementManagementConsole.Models.DTOs;
using BlueMoonApartementManagementConsole.Services;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace BlueMoonApartementManagementConsole.Controllers;

[ApiController]
[Route("api/ho-so")]
[Authorize]
public class ProfileController(IAccountManagementService accounts) : ControllerBase
{
    [HttpPost("doi-mat-khau")]
    public async Task<IActionResult> ChangePassword([FromBody] ChangePasswordRequest req, CancellationToken ct)
    {
        var userId = int.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!);
        var r = await accounts.ChangeOwnPasswordAsync(userId, req, ct);
        if (r.Status == ManageStatus.Locked)
        {
            // Sai mật khẩu hiện tại quá số lần cho phép (G3, issue #69): tài khoản bị khóa tạm, mọi phiên bị đăng xuất,
            // kể cả phiên đang gửi yêu cầu này
            await HttpContext.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);
            return StatusCode(StatusCodes.Status423Locked, new ApiError("ACCOUNT_LOCKED", r.Message ?? "Tài khoản tạm bị khóa."));
        }
        if (r.Status != ManageStatus.Success)
            return BadRequest(new ApiError("INVALID", r.Message ?? "Không đổi được mật khẩu."));

        // Đổi mật khẩu đã đổi SecurityStamp, nên mọi phiên khác bị đăng xuất (G2).
        // Cấp lại cookie với mã mới cho chính phiên đang đổi để người dùng không bị đăng xuất theo.
        if (r.SecurityStamp is { } securityStamp)
        {
            var claims = User.Claims
                .Where(c => c.Type is not (AppClaimTypes.SecurityStamp or "must_change_password"))
                .Append(new Claim(AppClaimTypes.SecurityStamp, securityStamp))
                .Append(new Claim("must_change_password", "0"));
            await SignInAsync(claims);
        }

        return NoContent();
    }

    /// <summary>BQT/Kế toán tự cộng vai trò Cư dân vào chính tài khoản đang đăng nhập.</summary>
    [HttpPost("them-cu-dan")]
    public async Task<IActionResult> AddResidentRole(CancellationToken ct)
    {
        var userId = int.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!);
        var r = await accounts.AddResidentRoleAsync(userId, ct);
        if (r.Status == ManageStatus.Success) return NoContent();

        return r.Status switch
        {
            ManageStatus.Conflict => Conflict(new ApiError("CONFLICT", r.Message ?? "Tài khoản đã có vai trò Cư dân.")),
            ManageStatus.NotFound => NotFound(new ApiError("NOT_FOUND", "Không tìm thấy tài khoản.")),
            ManageStatus.Forbidden => StatusCode(StatusCodes.Status403Forbidden,
                new ApiError("FORBIDDEN", "Chỉ Ban quản trị hoặc Kế toán mới thêm được vai trò Cư dân.")),
            _ => BadRequest(new ApiError("INVALID", r.Message ?? "Không thêm được vai trò Cư dân."))
        };
    }

    /// <summary>Thông tin tài khoản đang đăng nhập cho trang Hồ sơ (ngày tạo, vai trò, cờ mật khẩu tạm).</summary>
    [HttpGet("thong-tin")]
    public async Task<IActionResult> GetOwnInfo(CancellationToken ct)
    {
        var userId = int.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!);
        var info = await accounts.GetOwnInfoAsync(userId, ct);
        return info is null
            ? NotFound(new ApiError("NOT_FOUND", "Không tìm thấy tài khoản."))
            : Ok(info);
    }

    /// <summary>Đổi vai trò đang dùng trong phiên hiện tại; không thay đổi danh sách vai trò được cấp.</summary>
    [HttpPost("doi-vai-tro")]
    public async Task<IActionResult> SwitchRole([FromBody] SwitchRoleRequest req, CancellationToken ct)
    {
        var userId = int.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!);
        var r = await accounts.SwitchRoleAsync(userId, req.Role, ct);
        if (r.Status != ManageStatus.Success)
        {
            return r.Status switch
            {
                ManageStatus.NotFound => NotFound(new ApiError("NOT_FOUND", r.Message ?? "Không tìm thấy tài khoản.")),
                _ => BadRequest(new ApiError("ROLE_NOT_AVAILABLE", r.Message ?? "Tài khoản không có vai trò này."))
            };
        }

        var claims = User.Claims
            .Where(c => c.Type is not (ClaimTypes.Role or "active_role" or "available_roles"))
            .ToList();
        claims.Add(new Claim(ClaimTypes.Role, req.Role.ToString()));
        claims.Add(new Claim("active_role", req.Role.ToString()));
        claims.Add(new Claim("available_roles", string.Join(",", r.AvailableRoles!)));
        await SignInAsync(claims);

        return Ok(new { role = req.Role.ToString() });
    }
    /// <summary>Ký lại cookie cho phiên hiện tại sau khi claim thay đổi (đổi mật khẩu, đổi vai trò).</summary>
    private Task SignInAsync(IEnumerable<Claim> claims) =>
        HttpContext.SignInAsync(
            CookieAuthenticationDefaults.AuthenticationScheme,
            new ClaimsPrincipal(new ClaimsIdentity(claims, CookieAuthenticationDefaults.AuthenticationScheme)),
            new AuthenticationProperties { IsPersistent = false });
}

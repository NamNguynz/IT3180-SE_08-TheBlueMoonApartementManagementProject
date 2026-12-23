using System.Security.Claims;
using BlueMoonApartementManagementConsole.Infrastructure.Features;
using BlueMoonApartementManagementConsole.Models.DTOs;
using BlueMoonApartementManagementConsole.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace BlueMoonApartementManagementConsole.Controllers;

/// <summary>Cổng cư dân: chỉ trả dữ liệu của hộ gắn với tài khoản đang đăng nhập, không nhận id từ client.</summary>
[ApiController]
[Route("api/cu-dan")]
[Authorize(Policy = "CuDan")]
public sealed class ResidentPortalController(IResidentPortalService portal, IResidentServicesService services) : ControllerBase
{
    private int UserId => int.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!);
    private string ActorName => User.Identity?.Name ?? "unknown";

    [HttpGet("ho-cua-toi")]
    public async Task<IActionResult> GetMyHousehold(CancellationToken ct)
    {
        var household = await portal.GetMyHouseholdAsync(UserId, ct);
        return household is null
            ? NotFound(new ApiError("NOT_FOUND", "Tài khoản chưa được liên kết với hộ gia đình nào."))
            : Ok(household);
    }

    /// <summary>Trang chủ cư dân: lời chào, căn hộ đang ở và các căn hộ sở hữu/thuê của chính tài khoản.</summary>
    [HttpGet("trang-chu")]
    public async Task<IActionResult> GetMyHome(CancellationToken ct)
    {
        var home = await portal.GetMyHomeAsync(UserId, ct);
        return home is null
            ? NotFound(new ApiError("NOT_FOUND", "Tài khoản chưa được liên kết với nhân khẩu nào."))
            : Ok(home);
    }

    [HttpPost("yeu-cau-lien-ket")]
    public async Task<IActionResult> SubmitClaim(
        [FromBody] SubmitResidentClaimRequest request, CancellationToken ct) =>
        ToResult(await portal.SubmitLinkClaimAsync(UserId, ActorName, request, ct));

    [HttpPost("yeu-cau-ho-so-moi")]
    public async Task<IActionResult> SubmitNewResidentClaim(
        [FromBody] SubmitNewResidentClaimRequest request, CancellationToken ct) =>
        ToResult(await portal.SubmitNewResidentClaimAsync(UserId, ActorName, request, ct));

    [HttpGet("yeu-cau")]
    public async Task<ActionResult<IReadOnlyList<ResidentClaimResponse>>> GetMyClaims(CancellationToken ct) =>
        Ok(await portal.GetMyClaimsAsync(UserId, ct));

    /// <summary>Dịch vụ của hộ mình (G6-5). Không nhận mã hộ: mọi tham số truy vấn khác đều bị bỏ qua.</summary>
    [HttpGet("dich-vu")]
    [ServicesV2Gate]
    public async Task<IActionResult> GetMyServices(CancellationToken ct)
    {
        var result = await services.GetMyServicesAsync(UserId, ct);
        return result is null
            ? NotFound(new ApiError("NOT_FOUND", "Tài khoản chưa được liên kết với hộ gia đình nào."))
            : Ok(result);
    }

    [HttpGet("khoan-can-dong")]
    public async Task<ActionResult<IReadOnlyList<ResidentDueResponse>>> GetMyDues(CancellationToken ct) =>
        Ok(await portal.GetMyDuesAsync(UserId, ct));

    [HttpGet("lich-su-thanh-toan")]
    public async Task<ActionResult<IReadOnlyList<ResidentPaymentResponse>>> GetMyPaymentHistory(CancellationToken ct) =>
        Ok(await portal.GetMyPaymentHistoryAsync(UserId, ct));

    private IActionResult ToResult(ProfileOperationResult<ResidentClaimResponse> result) =>
        result.Status switch
        {
            ProfileStatus.Success => Ok(result.Data),
            ProfileStatus.NotFound => NotFound(new ApiError("NOT_FOUND", result.Message ?? "Không tìm thấy.")),
            ProfileStatus.Conflict => Conflict(new ApiError("CONFLICT", result.Message ?? "Dữ liệu đã thay đổi.")),
            _ => BadRequest(new ApiError("INVALID", result.Message ?? "Dữ liệu không hợp lệ."))
        };
}

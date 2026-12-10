using System.Security.Claims;
using BlueMoonApartementManagementConsole.Models.DTOs;
using BlueMoonApartementManagementConsole.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace BlueMoonApartementManagementConsole.Controllers;

/// <summary>Ban quản trị duyệt yêu cầu liên kết tài khoản cư dân với nhân khẩu.</summary>
[ApiController]
[Route("api/yeu-cau-cu-dan")]
[Authorize(Policy = "QuanTriHeThong")]
public sealed class ResidentClaimController(IResidentPortalService portal) : ControllerBase
{
    private int ActorId => int.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!);
    private string ActorName => User.Identity?.Name ?? "unknown";

    [HttpGet]
    public async Task<ActionResult<IReadOnlyList<ResidentClaimResponse>>> GetPending(CancellationToken ct) =>
        Ok(await portal.GetPendingClaimsAsync(ct));

    [HttpPost("{id:int}/chap-nhan")]
    public async Task<IActionResult> Approve(
        int id, [FromBody] ReviewResidentClaimRequest request, CancellationToken ct) =>
        ToResult(await portal.ApproveAsync(ActorId, ActorName, id, request, ct));

    [HttpPost("{id:int}/tu-choi")]
    public async Task<IActionResult> Reject(
        int id, [FromBody] ReviewResidentClaimRequest request, CancellationToken ct) =>
        ToResult(await portal.RejectAsync(ActorId, ActorName, id, request, ct));

    private IActionResult ToResult(ProfileOperationResult<ResidentClaimResponse> result) =>
        result.Status switch
        {
            ProfileStatus.Success => Ok(result.Data),
            ProfileStatus.NotFound => NotFound(new ApiError("NOT_FOUND", result.Message ?? "Không tìm thấy yêu cầu.")),
            ProfileStatus.Conflict => Conflict(new ApiError("CONFLICT", result.Message ?? "Dữ liệu đã thay đổi.")),
            _ => BadRequest(new ApiError("INVALID", result.Message ?? "Dữ liệu không hợp lệ."))
        };
}

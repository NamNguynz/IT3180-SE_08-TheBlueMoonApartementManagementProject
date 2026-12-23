using System.Security.Claims;
using BlueMoonApartementManagementConsole.Models.DTOs;
using BlueMoonApartementManagementConsole.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace BlueMoonApartementManagementConsole.Controllers;

[ApiController]
[Route("api/can-ho")]
[Authorize(Policy = "QuanTriHeThong")]
public sealed class ApartmentProfileController(IApartmentProfileService profiles) : ControllerBase
{
    private int ActorId => int.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!);
    private string ActorName => User.Identity?.Name ?? "unknown";

    [HttpGet]
    public async Task<ActionResult<IReadOnlyList<ApartmentProfileResponse>>> GetAll(CancellationToken ct) =>
        Ok(await profiles.GetApartmentsAsync(ct));

    /// <summary>API riêng cho trang Danh sách căn hộ: lọc + phân trang, không đổi endpoint cũ.</summary>
    [HttpGet("danh-sach")]
    public async Task<ActionResult<PagedResult<ApartmentListRow>>> List(
        [FromQuery] ApartmentListQuery query, CancellationToken ct) =>
        Ok(await profiles.QueryApartmentsAsync(query, ct));

    [HttpGet("{id:int}")]
    public async Task<ActionResult<ApartmentProfileResponse>> GetById(int id, CancellationToken ct)
    {
        var apartment = await profiles.GetApartmentByIdAsync(id, ct);
        return apartment is null ? NotFound(new ApiError("NOT_FOUND", "Không tìm thấy căn hộ.")) : Ok(apartment);
    }

    [HttpPost]
    public async Task<IActionResult> Create([FromBody] CreateApartmentRequest request, CancellationToken ct)
    {
        var result = await profiles.CreateApartmentAsync(ActorId, ActorName, request, ct);
        if (result.Status != ProfileStatus.Success)
            return ToError(result.Status, result.Message);

        return CreatedAtAction(nameof(GetById), new { id = result.Data!.Id }, result.Data);
    }

    [HttpPut("{id:int}")]
    public async Task<IActionResult> Update(int id, [FromBody] UpdateApartmentRequest request, CancellationToken ct)
    {
        var result = await profiles.UpdateApartmentAsync(ActorId, ActorName, id, request, ct);
        return result.Status == ProfileStatus.Success
            ? Ok(result.Data)
            : ToError(result.Status, result.Message);
    }

    /// <summary>Đổi riêng trạng thái căn hộ (kéo thả cột trạng thái trên trang Hồ sơ căn hộ).</summary>
    [HttpPatch("{id:int}/trang-thai")]
    public async Task<IActionResult> UpdateStatus(
        int id, [FromBody] UpdateApartmentStatusRequest request, CancellationToken ct)
    {
        var result = await profiles.UpdateApartmentStatusAsync(ActorId, ActorName, id, request, ct);
        return result.Status == ProfileStatus.Success
            ? Ok(result.Data)
            : ToError(result.Status, result.Message);
    }

    // ===== Quyền sở hữu căn hộ (độc lập với hộ khẩu nơi ở) =====

    [HttpGet("{id:int}/so-huu")]
    public async Task<ActionResult<IReadOnlyList<ApartmentOwnershipResponse>>> GetOwnerships(
        int id, CancellationToken ct) =>
        Ok(await profiles.GetOwnershipsAsync(id, ct));

    [HttpPost("{id:int}/so-huu")]
    public async Task<IActionResult> AddOwnership(
        int id, [FromBody] CreateApartmentOwnershipRequest request, CancellationToken ct)
    {
        var result = await profiles.AddOwnershipAsync(ActorId, ActorName, id, request, ct);
        return result.Status == ProfileStatus.Success
            ? Created($"/api/can-ho/{id}/so-huu", result.Data)
            : ToError(result.Status, result.Message);
    }

    /// <summary>Kết thúc quyền sở hữu (ghi ngày kết thúc, giữ lịch sử); không xóa bản ghi.</summary>
    [HttpDelete("{id:int}/so-huu/{ownershipId:int}")]
    public async Task<IActionResult> EndOwnership(int id, int ownershipId, CancellationToken ct)
    {
        var result = await profiles.EndOwnershipAsync(ActorId, ActorName, id, ownershipId, ct);
        return result.Status == ProfileStatus.Success
            ? Ok(result.Data)
            : ToError(result.Status, result.Message);
    }

    private IActionResult ToError(ProfileStatus status, string? message) => status switch
    {
        ProfileStatus.NotFound => NotFound(new ApiError("NOT_FOUND", message ?? "Không tìm thấy căn hộ.")),
        ProfileStatus.Conflict => Conflict(new ApiError("CONFLICT", message ?? "Dữ liệu đã tồn tại.")),
        _ => BadRequest(new ApiError("INVALID", message ?? "Dữ liệu không hợp lệ."))
    };
}

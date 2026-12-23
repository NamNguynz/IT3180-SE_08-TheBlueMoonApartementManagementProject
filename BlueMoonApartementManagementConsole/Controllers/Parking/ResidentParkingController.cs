using System.Security.Claims;
using BlueMoonApartementManagementConsole.Infrastructure.Features;
using BlueMoonApartementManagementConsole.Models.DTOs;
using BlueMoonApartementManagementConsole.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace BlueMoonApartementManagementConsole.Controllers;

/// <summary>
/// Cư dân tự chọn chỗ gửi xe: xem lưới chỗ đỗ, đăng ký xe vào chỗ trống và tự hủy.
/// Chỉ trả dữ liệu của nhân khẩu gắn tài khoản đang đăng nhập, không nhận id từ client.
/// </summary>
[ApiController]
[Route("api/cu-dan/gui-xe")]
[Authorize(Policy = "CuDan")]
[ServicesV2Gate]
public sealed class ResidentParkingController(IResidentParkingService parking) : ControllerBase
{
    private int UserId => int.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!);
    private string ActorName => User.Identity?.Name ?? "unknown";

    [HttpGet]
    public async Task<IActionResult> GetMyParking(CancellationToken ct)
    {
        var result = await parking.GetMyParkingAsync(UserId, ct);
        return result is null
            ? NotFound(new ApiError("NOT_FOUND", "Tài khoản chưa được liên kết với nhân khẩu nào."))
            : Ok(result);
    }

    [HttpPost]
    public async Task<IActionResult> Register(
        [FromBody] RegisterResidentVehicleRequest request, CancellationToken ct) =>
        ToActionResult(await parking.RegisterAsync(UserId, ActorName, request, ct));

    /// <summary>Tự hủy gửi xe của chính mình: xe ngừng gửi và nhả chỗ đỗ.</summary>
    [HttpDelete("{vehicleId:int}")]
    public async Task<IActionResult> Cancel(int vehicleId, CancellationToken ct) =>
        ToActionResult(await parking.CancelAsync(UserId, ActorName, vehicleId, ct));

    private IActionResult ToActionResult(ParkingOperationResult<ResidentParkingVehicleResponse> result) =>
        result.Status switch
        {
            ParkingStatus.Success => Ok(result.Data),
            ParkingStatus.NotFound => NotFound(new ApiError("NOT_FOUND", result.Message ?? "Không tìm thấy dữ liệu.")),
            ParkingStatus.Conflict => Conflict(new ApiError("CONFLICT", result.Message ?? "Dữ liệu đã thay đổi.")),
            ParkingStatus.LimitExceeded => Conflict(new ApiError("VEHICLE_LIMIT", result.Message ?? "Đã đủ số chỗ được gửi.")),
            _ => BadRequest(new ApiError("INVALID", result.Message ?? "Dữ liệu không hợp lệ."))
        };
}

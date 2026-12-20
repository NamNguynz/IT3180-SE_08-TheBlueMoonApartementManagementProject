using System.ComponentModel.DataAnnotations;
using System.Security.Claims;
using BlueMoonApartementManagementConsole.Infrastructure.Features;
using BlueMoonApartementManagementConsole.Models.DTOs;
using BlueMoonApartementManagementConsole.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace BlueMoonApartementManagementConsole.Controllers;

/// <summary>
/// API gửi xe (PBI-039). Xem được: BQT và Kế toán (policy TaiChinh). API ghi chỉ BQT (QuanTriHeThong, G6-4).
/// Cờ Features:ServicesV2 tắt thì mọi API trả 400 FEATURE_UNAVAILABLE (AC-013).
/// </summary>
[ApiController]
[Route("api/gui-xe")]
[Authorize(Policy = "TaiChinh")]
[ServicesV2Gate]
public sealed class ParkingController(IParkingService service) : ControllerBase
{
    private int ActorId => int.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!);
    private string ActorName => User.Identity?.Name ?? "unknown";

    // ===== Bãi và chỗ đỗ =====

    [HttpGet]
    public async Task<ActionResult<IReadOnlyList<ParkingZoneSummary>>> GetZones(CancellationToken ct) =>
        Ok(await service.GetZonesAsync(ct));

    [HttpGet("khu/{id:int}")]
    public async Task<IActionResult> GetZone(int id, CancellationToken ct)
    {
        var zone = await service.GetZoneAsync(id, ct);
        return zone is null
            ? NotFound(new ApiError("NOT_FOUND", "Không tìm thấy bãi gửi xe."))
            : Ok(zone);
    }

    [HttpPost("khu")]
    [Authorize(Policy = "QuanTriHeThong")]
    public async Task<IActionResult> CreateZone([FromBody] CreateParkingZoneRequest request, CancellationToken ct) =>
        ToResult(await service.CreateZoneAsync(ActorId, ActorName, request, ct));

    [HttpPut("khu/{id:int}/o")]
    [Authorize(Policy = "QuanTriHeThong")]
    public async Task<IActionResult> UpdateSlots(
        int id, [FromBody] UpdateParkingSlotsRequest request, CancellationToken ct) =>
        ToResult(await service.UpdateSlotsAsync(ActorId, ActorName, id, request, ct));

    [HttpPut("o/{id:int}/ho")]
    [Authorize(Policy = "QuanTriHeThong")]
    public async Task<IActionResult> AssignSlot(
        int id, [FromBody] AssignParkingSlotRequest request, CancellationToken ct) =>
        ToResult(await service.AssignSlotAsync(ActorId, ActorName, id, request, ct));

    // ===== Hạn mức và chỗ đỗ của hộ =====

    /// <summary>Mỗi hộ kèm số nhân khẩu, số xe được gửi và số xe đang gửi.</summary>
    [HttpGet("ho")]
    public async Task<ActionResult<IReadOnlyList<HouseholdParkingQuota>>> GetHouseholds(CancellationToken ct) =>
        Ok(await service.GetHouseholdQuotasAsync(ct));

    /// <summary>Các chỗ đỗ đã gán cho hộ (hoGiaDinh).</summary>
    [HttpGet("o")]
    public async Task<ActionResult<IReadOnlyList<HouseholdSlot>>> GetHouseholdSlots(
        [FromQuery, Required] int? hoGiaDinh, CancellationToken ct) =>
        Ok(await service.GetHouseholdSlotsAsync(hoGiaDinh!.Value, ct));

    // ===== Loại xe =====

    [HttpGet("loai-xe")]
    public async Task<ActionResult<IReadOnlyList<VehicleTypeResponse>>> GetVehicleTypes(CancellationToken ct) =>
        Ok(await service.GetVehicleTypesAsync(ct));

    [HttpPost("loai-xe")]
    [Authorize(Policy = "QuanTriHeThong")]
    public async Task<IActionResult> CreateVehicleType(
        [FromBody] CreateVehicleTypeRequest request, CancellationToken ct) =>
        ToResult(await service.CreateVehicleTypeAsync(ActorId, ActorName, request, ct));

    [HttpPut("loai-xe/{id:int}")]
    [Authorize(Policy = "QuanTriHeThong")]
    public async Task<IActionResult> UpdateVehicleType(
        int id, [FromBody] UpdateVehicleTypeRequest request, CancellationToken ct) =>
        ToResult(await service.UpdateVehicleTypeAsync(ActorId, ActorName, id, request, ct));

    // ===== Phương tiện =====

    /// <summary>Lọc theo hộ (hoGiaDinh) hoặc theo biển số (bienSo, phải nhập đủ cả biển).</summary>
    [HttpGet("xe")]
    public async Task<ActionResult<IReadOnlyList<VehicleResponse>>> GetVehicles(
        [FromQuery] int? hoGiaDinh, [FromQuery] string? bienSo, CancellationToken ct) =>
        Ok(await service.GetVehiclesAsync(hoGiaDinh, bienSo, ct));

    [HttpPost("xe")]
    [Authorize(Policy = "QuanTriHeThong")]
    public async Task<IActionResult> CreateVehicle([FromBody] CreateVehicleRequest request, CancellationToken ct) =>
        ToResult(await service.CreateVehicleAsync(ActorId, ActorName, request, ct));

    [HttpPut("xe/{id:int}")]
    [Authorize(Policy = "QuanTriHeThong")]
    public async Task<IActionResult> UpdateVehicle(
        int id, [FromBody] UpdateVehicleRequest request, CancellationToken ct) =>
        ToResult(await service.UpdateVehicleAsync(ActorId, ActorName, id, request, ct));

    [HttpPost("xe/{id:int}/ngung")]
    [Authorize(Policy = "QuanTriHeThong")]
    public async Task<IActionResult> StopVehicle(int id, CancellationToken ct) =>
        ToResult(await service.StopVehicleAsync(ActorId, ActorName, id, ct));

    private IActionResult ToResult<T>(ParkingOperationResult<T> result) => result.Status switch
    {
        ParkingStatus.Success => Ok(result.Data),
        ParkingStatus.NotFound => NotFound(new ApiError("NOT_FOUND", result.Message ?? "Không tìm thấy dữ liệu.")),
        ParkingStatus.Conflict => Conflict(new ApiError("CONFLICT", result.Message ?? "Dữ liệu đã tồn tại.")),
        ParkingStatus.LimitExceeded => Conflict(new ApiError("VEHICLE_LIMIT", result.Message ?? "Hộ đã đủ số xe được gửi.")),
        _ => BadRequest(new ApiError("INVALID", result.Message ?? "Dữ liệu không hợp lệ."))
    };
}

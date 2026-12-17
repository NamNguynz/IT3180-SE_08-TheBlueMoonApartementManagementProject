using System.Security.Claims;
using BlueMoonApartementManagementConsole.Infrastructure.Features;
using BlueMoonApartementManagementConsole.Models.DTOs;
using BlueMoonApartementManagementConsole.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace BlueMoonApartementManagementConsole.Controllers;

/// <summary>
/// API nhà cung cấp điện, nước, internet (PBI-040). Xem được: BQT và Kế toán (policy TaiChinh).
/// Thêm, sửa chỉ BQT (QuanTriHeThong, G6-4). Đơn giá và chỉ số do API khoản thu và kỳ thu xử lý.
/// Cờ Features:ServicesV2 tắt thì mọi API trả 400 FEATURE_UNAVAILABLE (AC-013).
/// </summary>
[ApiController]
[Route("api/dien-nuoc")]
[Authorize(Policy = "TaiChinh")]
[ServicesV2Gate]
public sealed class UtilityController(IUtilityService service) : ControllerBase
{
    private int ActorId => int.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!);
    private string ActorName => User.Identity?.Name ?? "unknown";

    [HttpGet]
    public async Task<ActionResult<IReadOnlyList<ServiceProviderResponse>>> GetProviders(CancellationToken ct) =>
        Ok(await service.GetProvidersAsync(ct));

    [HttpPost]
    [Authorize(Policy = "QuanTriHeThong")]
    public async Task<IActionResult> CreateProvider([FromBody] CreateServiceProviderRequest request, CancellationToken ct) =>
        ToResult(await service.CreateProviderAsync(ActorId, ActorName, request, ct));

    [HttpPut("{id:int}")]
    [Authorize(Policy = "QuanTriHeThong")]
    public async Task<IActionResult> UpdateProvider(
        int id, [FromBody] UpdateServiceProviderRequest request, CancellationToken ct) =>
        ToResult(await service.UpdateProviderAsync(ActorId, ActorName, id, request, ct));

    private IActionResult ToResult<T>(UtilityOperationResult<T> result) => result.Status switch
    {
        UtilityStatus.Success => Ok(result.Data),
        UtilityStatus.NotFound => NotFound(new ApiError("NOT_FOUND", result.Message ?? "Không tìm thấy dữ liệu.")),
        UtilityStatus.Conflict => Conflict(new ApiError("CONFLICT", result.Message ?? "Dữ liệu đã tồn tại.")),
        _ => BadRequest(new ApiError("INVALID", result.Message ?? "Dữ liệu không hợp lệ."))
    };
}

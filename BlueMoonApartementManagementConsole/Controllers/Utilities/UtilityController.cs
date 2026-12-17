using System.Security.Claims;
using BlueMoonApartementManagementConsole.Infrastructure.Features;
using BlueMoonApartementManagementConsole.Models.DTOs;
using BlueMoonApartementManagementConsole.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace BlueMoonApartementManagementConsole.Controllers;

/// <summary>
/// API nhà cung cấp điện, nước, internet (PBI-040). Xem được: BQT và Kế toán (policy TaiChinh).
/// Thêm, sửa nhà cung cấp chỉ BQT (QuanTriHeThong, G6-4). Nhập, sửa chỉ số công tơ: BQT và Kế toán (TaiChinh, G6-4).
/// Đơn giá do API khoản thu xử lý. Cờ Features:ServicesV2 tắt thì mọi API trả 400 FEATURE_UNAVAILABLE (AC-013).
/// </summary>
[ApiController]
[Route("api/dien-nuoc")]
[Authorize(Policy = "TaiChinh")]
[ServicesV2Gate]
public sealed class UtilityController(IUtilityService service, IUtilityUsageService usage) : ControllerBase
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

    /// <summary>GET api/dien-nuoc/chi-so?nhaCungCap=1&amp;nam=2026&amp;thang=11: bảng nhập chỉ số của mọi hộ.</summary>
    [HttpGet("chi-so")]
    public async Task<IActionResult> GetReadings(
        [FromQuery(Name = "nhaCungCap")] int? providerId,
        [FromQuery(Name = "nam")] int? year,
        [FromQuery(Name = "thang")] int? month,
        CancellationToken ct) =>
        ToResult(await usage.GetReadingsAsync(providerId, year, month, ct));

    [HttpPost("chi-so")]
    public async Task<IActionResult> RecordUsage([FromBody] RecordUtilityUsageRequest request, CancellationToken ct) =>
        ToResult(await usage.RecordAsync(ActorId, ActorName, request, ct));

    [HttpPut("chi-so/{id:int}")]
    public async Task<IActionResult> UpdateUsage(
        int id, [FromBody] UpdateUtilityUsageRequest request, CancellationToken ct) =>
        ToResult(await usage.UpdateAsync(ActorId, ActorName, id, request, ct));

    private IActionResult ToResult<T>(UtilityOperationResult<T> result) => result.Status switch
    {
        UtilityStatus.Success => Ok(result.Data),
        UtilityStatus.NotFound => NotFound(new ApiError("NOT_FOUND", result.Message ?? "Không tìm thấy dữ liệu.")),
        UtilityStatus.Conflict => Conflict(new ApiError("CONFLICT", result.Message ?? "Dữ liệu đã tồn tại.")),
        _ => BadRequest(new ApiError("INVALID", result.Message ?? "Dữ liệu không hợp lệ."))
    };
}

using System.Security.Claims;
using BlueMoonApartementManagementConsole.Models.DTOs;
using BlueMoonApartementManagementConsole.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace BlueMoonApartementManagementConsole.Controllers;

// Read: BQT and accountant (TaiChinh). Create fee item and change rate: BQT only (QuanTriHeThong).
[ApiController]
[Route("api/khoan-thu")]
[Authorize(Policy = "TaiChinh")]
public sealed class FeeItemController(IFeeItemService service) : ControllerBase
{
    private int ActorId => int.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!);
    private string ActorName => User.Identity?.Name ?? "unknown";

    [HttpGet]
    public async Task<ActionResult<IReadOnlyList<FeeItemResponse>>> GetAll(CancellationToken ct) =>
        Ok(await service.GetAllAsync(ct));

    [HttpGet("{id:int}")]
    public async Task<ActionResult<FeeItemResponse>> GetById(int id, CancellationToken ct)
    {
        var entity = await service.GetByIdAsync(id, ct);
        return entity is null
            ? NotFound(new ApiError("NOT_FOUND", "Không tìm thấy khoản thu."))
            : Ok(entity);
    }

    [HttpGet("{id:int}/don-gia")]
    public async Task<ActionResult<FeeRateLookupResponse>> GetRateOnDate(
    int id, [FromQuery(Name = "ngay")] DateOnly? date, CancellationToken ct)
    {
        var result = await service.GetRateOnDateAsync(id, date, ct);
        return result is null
            ? NotFound(new ApiError("NOT_FOUND", "Không có đơn giá hiệu lực vào ngày này."))
            : Ok(result);
    }

    /// <summary>Ba giá theo loại căn hộ có hiệu lực vào một ngày, để xem trước khi lập kỳ.</summary>
    [HttpGet("{id:int}/don-gia-theo-loai")]
    public async Task<ActionResult<FeeTypeRateLookupResponse>> GetTypeRatesOnDate(
        int id, [FromQuery(Name = "ngay")] DateOnly? date, CancellationToken ct)
    {
        var result = await service.GetTypeRatesOnDateAsync(id, date, ct);
        return result is null
            ? NotFound(new ApiError("NOT_FOUND", "Không tìm thấy khoản thu."))
            : Ok(result);
    }

    [HttpPost]
    [Authorize(Policy = "QuanTriHeThong")]
    public async Task<IActionResult> Create([FromBody] CreateFeeItemRequest request, CancellationToken ct)
    {
        var result = await service.CreateAsync(ActorId, ActorName, request, ct);
        if (result.Status != FeeItemStatus.Success)
            return ToError(result.Status, result.Message);

        return CreatedAtAction(nameof(GetById), new { id = result.Data!.Id }, result.Data);
    }

    [HttpPost("{id:int}/don-gia")]
    [Authorize(Policy = "QuanTriHeThong")]
    public async Task<IActionResult> ChangeRate(
        int id, [FromBody] ChangeRateRequest request, CancellationToken ct)
    {
        var result = await service.ChangeRateAsync(ActorId, ActorName, id, request, ct);
        return result.Status == FeeItemStatus.Success
            ? Ok(result.Data)
            : ToError(result.Status, result.Message);
    }

    /// <summary>Đặt giá riêng cho một căn hộ của khoản thu hộ (G6-3). Chỉ BQT.</summary>
    [HttpPost("{id:int}/gia-rieng")]
    [Authorize(Policy = "QuanTriHeThong")]
    public async Task<IActionResult> SetApartmentRate(
        int id, [FromBody] SetApartmentRateRequest request, CancellationToken ct)
    {
        var result = await service.SetApartmentRateAsync(ActorId, ActorName, id, request, ct);
        return result.Status == FeeItemStatus.Success
            ? Ok(result.Data)
            : ToError(result.Status, result.Message);
    }

    /// <summary>Ngừng giá riêng của căn hộ từ một ngày: căn quay về cách tính chung của khoản. Chỉ BQT.</summary>
    [HttpPost("{id:int}/gia-rieng/{apartmentId:int}/ngung")]
    [Authorize(Policy = "QuanTriHeThong")]
    public async Task<IActionResult> StopApartmentRate(
        int id, int apartmentId, [FromBody] StopApartmentRateRequest request, CancellationToken ct)
    {
        var result = await service.StopApartmentRateAsync(ActorId, ActorName, id, apartmentId, request, ct);
        return result.Status == FeeItemStatus.Success
            ? Ok(result.Data)
            : ToError(result.Status, result.Message);
    }

    /// <summary>Đơn giá một căn hộ được áp dụng vào một ngày: giá riêng > bậc thang hoặc theo loại > chung (G6-13).</summary>
    [HttpGet("{id:int}/gia-ap-dung")]
    public async Task<IActionResult> GetAppliedPrice(
        int id,
        [FromQuery(Name = "canHo")] int? apartmentId,
        [FromQuery(Name = "ngay")] DateOnly? date,
        CancellationToken ct)
    {
        if (apartmentId is null)
            return BadRequest(new ApiError("INVALID", "Hãy chọn căn hộ (canHo) cần tra giá."));

        var result = await service.GetAppliedPriceAsync(id, apartmentId.Value, date, ct);
        return result.Status == FeeItemStatus.Success
            ? Ok(result.Data)
            : ToError(result.Status, result.Message);
    }

    private IActionResult ToError(FeeItemStatus status, string? message) => status switch
    {
        FeeItemStatus.NotFound => NotFound(new ApiError("NOT_FOUND", message ?? "Không tìm thấy khoản thu.")),
        FeeItemStatus.Conflict => Conflict(new ApiError("CONFLICT", message ?? "Dữ liệu đã tồn tại.")),
        FeeItemStatus.FeatureUnavailable => BadRequest(new ApiError("FEATURE_UNAVAILABLE", message ?? "Tính năng không khả dụng.")),
        _ => BadRequest(new ApiError("INVALID", message ?? "Dữ liệu không hợp lệ."))
    };
}

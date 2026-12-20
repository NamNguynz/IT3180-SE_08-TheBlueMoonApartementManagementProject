using System.Security.Claims;
using BlueMoonApartementManagementConsole.Models.DTOs;
using BlueMoonApartementManagementConsole.Models.Entities;
using BlueMoonApartementManagementConsole.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace BlueMoonApartementManagementConsole.Controllers;

/// <summary>Kỳ thu và bảng kê phải thu theo hộ (PBI-014). Kế toán lập kỳ thu (US-014); BQT cũng thuộc policy TaiChinh.</summary>
[ApiController]
[Route("api/ky-thu")]
[Authorize(Policy = "TaiChinh")]
public sealed class BillingPeriodController(IBillingPeriodService billingPeriods) : ControllerBase
{
    private int ActorId => int.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!);
    private string ActorName => User.Identity?.Name ?? "unknown";

    [HttpGet]
    public async Task<ActionResult<IReadOnlyList<BillingPeriodSummaryResponse>>> GetAll(CancellationToken ct) =>
        Ok(await billingPeriods.GetAllAsync(ct));

    /// <summary>Danh sách hộ cho pop-up chọn hộ của khoản thu chỉ định (Kế toán không xem được api/can-ho).</summary>
    [HttpGet("ho-gia-dinh")]
    public async Task<ActionResult<IReadOnlyList<HouseholdOptionResponse>>> GetHouseholdOptions(CancellationToken ct) =>
        Ok(await billingPeriods.GetHouseholdOptionsAsync(ct));

    [HttpGet("{id:int}")]
    public async Task<ActionResult<BillingPeriodResponse>> GetById(int id, CancellationToken ct)
    {
        var period = await billingPeriods.GetByIdAsync(id, ct);
        return period is null
            ? NotFound(new ApiError("NOT_FOUND", "Không tìm thấy kỳ thu."))
            : Ok(period);
    }

    /// <summary>
    /// Tính thử (PBI-015): GET api/ky-thu/tinh-phi?khoanThu=1&amp;hoGiaDinh=2&amp;ngay=2026-11-12, không lưu gì.
    /// Bỏ trống ngày thì tính theo hôm nay; cheDo=TheoLoai dùng giá của loại căn hộ (mặc định Chung).
    /// </summary>
    [HttpGet("tinh-phi")]
    public async Task<IActionResult> Calculate(
        [FromQuery(Name = "khoanThu")] int? feeItemId,
        [FromQuery(Name = "hoGiaDinh")] int? householdId,
        [FromQuery(Name = "ngay")] DateOnly? date,
        [FromQuery(Name = "cheDo")] string? cheDo,
        CancellationToken ct)
    {
        // Tự kiểm thay vì [BindRequired], để thông báo tiếng Việt và cùng dạng ApiError với các lỗi khác (AC-002)
        if (feeItemId is null || householdId is null)
            return BadRequest(new ApiError("INVALID", "Hãy chọn khoản thu (khoanThu) và hộ gia đình (hoGiaDinh) cần tính phí."));

        if (!TryParseRateMode(cheDo, out var mode))
            return BadRequest(new ApiError("INVALID", "Chế độ đơn giá chỉ nhận Chung hoặc TheoLoai."));

        var result = await billingPeriods.CalculateAsync(feeItemId.Value, householdId.Value, date, mode, ct);
        return result.Status == FeeItemStatus.Success
            ? Ok(result.Data)
            : ToError(result.Status, result.Message);
    }

    [HttpPost]
    public async Task<IActionResult> Create([FromBody] CreateBillingPeriodRequest request, CancellationToken ct)
    {
        var result = await billingPeriods.CreateAsync(ActorId, ActorName, request, ct);
        if (result.Status != FeeItemStatus.Success)
            return ToError(result.Status, result.Message);

        return CreatedAtAction(nameof(GetById), new { id = result.Data!.Id }, result.Data);
    }

    /// <summary>
    /// POST api/ky-thu/{id}/bo-sung: bổ sung hộ nhập chỉ số muộn vào kỳ thu hộ đã lập (G6-15). Kế toán và BQT đều làm được.
    /// </summary>
    [HttpPost("{id:int}/bo-sung")]
    public async Task<IActionResult> Supplement(int id, CancellationToken ct)
    {
        var result = await billingPeriods.SupplementAsync(ActorId, ActorName, id, ct);
        return result.Status == FeeItemStatus.Success ? Ok(result.Data) : ToError(result.Status, result.Message);
    }

    private static bool TryParseRateMode(string? value, out RateMode mode)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            mode = RateMode.Chung;
            return true;
        }
        return Enum.TryParse(value, ignoreCase: true, out mode) && Enum.IsDefined(mode);
    }

    private IActionResult ToError(FeeItemStatus status, string? message) => status switch
    {
        FeeItemStatus.NotFound => NotFound(new ApiError("NOT_FOUND", message ?? "Không tìm thấy kỳ thu.")),
        FeeItemStatus.Conflict => Conflict(new ApiError("CONFLICT", message ?? "Dữ liệu đã tồn tại.")),
        FeeItemStatus.FeatureUnavailable => BadRequest(new ApiError("FEATURE_UNAVAILABLE", message ?? "Tính năng không khả dụng.")),
        _ => BadRequest(new ApiError("INVALID", message ?? "Dữ liệu không hợp lệ."))
    };
}

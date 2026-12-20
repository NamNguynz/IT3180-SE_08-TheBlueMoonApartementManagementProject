using System.Security.Claims;
using BlueMoonApartementManagementConsole.Infrastructure.Features;
using BlueMoonApartementManagementConsole.Models.DTOs;
using BlueMoonApartementManagementConsole.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Options;

namespace BlueMoonApartementManagementConsole.Controllers;

/// <summary>
/// Cư dân thanh toán QR (PBI-020): tạo mã cho một kỳ của hộ mình, xem trạng thái (trang gọi lại vài giây một lần),
/// lấy ảnh QR. Hộ lấy từ tài khoản đang đăng nhập, không nhận id hộ từ client; mã của hộ khác trả 404.
/// Cờ Features:DemoBank tắt thì không tạo được mã mới (400 FEATURE_UNAVAILABLE).
/// </summary>
[ApiController]
[Route("api/cu-dan/thanh-toan")]
[Authorize(Policy = "CuDan")]
public sealed class ResidentPaymentController(
    IResidentPaymentService service,
    IOptions<FeatureOptions> features) : ControllerBase
{
    private int UserId => int.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!);

    [HttpPost]
    public async Task<IActionResult> Create([FromBody] CreatePaymentIntentRequest request, CancellationToken ct)
    {
        if (!features.Value.DemoBank)
            return BadRequest(new ApiError("FEATURE_UNAVAILABLE", "Thanh toán QR chưa được bật."));

        var result = await service.CreateAsync(UserId, request, ct);
        return result.Status switch
        {
            FeeItemStatus.Success => Created($"/api/cu-dan/thanh-toan/{result.Data!.Id}", result.Data),
            FeeItemStatus.NotFound => NotFound(new ApiError("NOT_FOUND", result.Message ?? "Không tìm thấy.")),
            FeeItemStatus.Conflict => Conflict(new ApiError("CONFLICT", result.Message ?? "Dữ liệu đã thay đổi.")),
            _ => BadRequest(new ApiError("INVALID", result.Message ?? "Dữ liệu không hợp lệ."))
        };
    }

    [HttpGet("dang-cho")]
    public async Task<ActionResult<IReadOnlyList<PaymentIntentResponse>>> GetPending(CancellationToken ct) =>
        Ok(await service.GetPendingAsync(UserId, ct));

    [HttpGet("{intentId:int}")]
    public async Task<ActionResult<PaymentIntentResponse>> Get(int intentId, CancellationToken ct)
    {
        var intent = await service.GetAsync(UserId, intentId, ct);
        return intent is null ? NotFound(new ApiError("NOT_FOUND", "Không tìm thấy mã thanh toán.")) : Ok(intent);
    }

    [HttpGet("{intentId:int}/qr")]
    public async Task<IActionResult> GetQr(int intentId, CancellationToken ct)
    {
        var svg = await service.GetQrSvgAsync(UserId, intentId, SiteOrigin(), ct);
        if (svg is null)
            return NotFound(new ApiError("NOT_FOUND", "Không tìm thấy mã thanh toán."));

        Response.Headers.CacheControl = "private, no-store";
        return Content(svg, "image/svg+xml");
    }

    /// <summary>
    /// Địa chỉ trang mà cư dân đang mở, để QR mở trang ngân hàng demo trên cùng tên miền. Khi chạy sau proxy
    /// (Render, Vercel chuyển tiếp) thì scheme/host gốc nằm trong header X-Forwarded-*. Header này chỉ ảnh hưởng
    /// tới ảnh QR trả cho chính người gửi, không dùng cho việc gì khác.
    /// </summary>
    private string SiteOrigin()
    {
        static string? First(string? header) => header?.Split(',')[0].Trim() is { Length: > 0 } value ? value : null;

        var forwardedScheme = First(Request.Headers["X-Forwarded-Proto"]);
        var scheme = forwardedScheme is "http" or "https" ? forwardedScheme : Request.Scheme;
        var host = First(Request.Headers["X-Forwarded-Host"]) ?? Request.Host.Value;
        return $"{scheme}://{host}";
    }
}

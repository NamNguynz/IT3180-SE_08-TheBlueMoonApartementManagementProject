using System.Security.Claims;
using BlueMoonApartementManagementConsole.Infrastructure.Features;
using BlueMoonApartementManagementConsole.Models.DTOs;
using BlueMoonApartementManagementConsole.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Options;

namespace BlueMoonApartementManagementConsole.Controllers;

/// <summary>
/// Ngân hàng demo (PBI-020, nhóm chốt G5): quét QR mở trang ngân hàng demo trên cùng tên miền. Chỉ cư dân của hộ tạo mã
/// mới giả lập chuyển khoản được (mã của hộ khác trả 404), nên điện thoại quét QR phải đăng nhập trước.
/// Cờ Features:DemoBank tắt thì trả 404 như không tồn tại.
/// </summary>
[ApiController]
[Route("api/ngan-hang-demo")]
[Authorize(Policy = "CuDan")]
public sealed class DemoBankController(
    IBankTransactionService bank,
    IOptions<FeatureOptions> features) : ControllerBase
{
    private int UserId => int.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!);

    [HttpGet("{reference}")]
    public async Task<IActionResult> Get(string reference, CancellationToken ct)
    {
        if (!features.Value.DemoBank)
            return NotFound(new ApiError("NOT_FOUND", "Trang ngân hàng chưa được bật."));

        var intent = await bank.GetDemoIntentAsync(UserId, reference, ct);
        return intent is null ? NotFound(new ApiError("NOT_FOUND", "Không tìm thấy mã thanh toán.")) : Ok(intent);
    }

    [HttpPost("{reference}/chuyen-khoan")]
    public async Task<IActionResult> Transfer(string reference, [FromBody] DemoTransferRequest request, CancellationToken ct)
    {
        if (!features.Value.DemoBank)
            return NotFound(new ApiError("NOT_FOUND", "Trang ngân hàng chưa được bật."));

        var result = await bank.DemoTransferAsync(UserId, reference, request.Kind!.Value, ct);
        return result.Status switch
        {
            FeeItemStatus.Success => Ok(result.Data),
            FeeItemStatus.NotFound => NotFound(new ApiError("NOT_FOUND", result.Message ?? "Không tìm thấy.")),
            _ => BadRequest(new ApiError("INVALID", result.Message ?? "Dữ liệu không hợp lệ."))
        };
    }
}

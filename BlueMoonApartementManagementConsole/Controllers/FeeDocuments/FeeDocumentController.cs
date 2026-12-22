using System.Security.Claims;
using BlueMoonApartementManagementConsole.Models;
using BlueMoonApartementManagementConsole.Models.DTOs;
using BlueMoonApartementManagementConsole.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace BlueMoonApartementManagementConsole.Controllers;

/// <summary>
/// Chứng từ thu phí cho Kế toán và BQT (PBI-021): xem các hộ và biên nhận của một kỳ, tải giấy báo phí PDF
/// (một hộ hoặc cả kỳ), tải biên nhận PDF, gửi giấy báo lên cổng cư dân. Mỗi lần xuất PDF đều ghi nhật ký.
/// Không có hóa đơn điện tử: chưa có mẫu được xác nhận (AC-026).
/// </summary>
[ApiController]
[Route("api/chung-tu")]
[Authorize(Policy = "TaiChinh")]
public sealed class FeeDocumentController(IFeeDocumentService service, IAuditService audit) : ControllerBase
{
    private const string PdfContentType = "application/pdf";

    private int ActorId => int.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!);
    private string ActorName => User.Identity?.Name ?? "unknown";

    [HttpGet("ky-thu/{periodId:int}")]
    public async Task<ActionResult<FeeDocumentPeriodResponse>> GetPeriod(int periodId, CancellationToken ct)
    {
        var period = await service.GetPeriodAsync(periodId, ct);
        return period is null ? NotFound(new ApiError("NOT_FOUND", "Không tìm thấy kỳ thu.")) : Ok(period);
    }

    /// <summary>Giấy báo của mọi hộ trong kỳ, mỗi hộ một trang, trong một file.</summary>
    [HttpGet("ky-thu/{periodId:int}/giay-bao")]
    public async Task<IActionResult> GetAllNotices(int periodId, CancellationToken ct)
    {
        var notices = await service.BuildNoticesAsync(periodId, null, ct);
        if (notices is null)
            return NotFound(new ApiError("NOT_FOUND", "Không tìm thấy kỳ thu."));
        if (notices.Count == 0)
            return BadRequest(new ApiError("INVALID", "Kỳ thu chưa có khoản phải thu của hộ nào."));

        await audit.LogAsync(AuditAction.ExportFeeDocument, ActorName, ActorId, periodId.ToString(),
            $"Xuất giấy báo phí của {notices.Count} hộ, {PeriodPhrase(notices[0].Period)}", ct);
        return Pdf(FeeDocumentPdf.Notices(notices), FeeDocumentFileNames.AllNotices(notices[0].Period));
    }

    [HttpGet("ky-thu/{periodId:int}/giay-bao/{householdId:int}")]
    public async Task<IActionResult> GetNotice(int periodId, int householdId, CancellationToken ct)
    {
        var notices = await service.BuildNoticesAsync(periodId, householdId, ct);
        if (notices is null || notices.Count == 0)
            return NotFound(new ApiError("NOT_FOUND", "Hộ không có khoản phải thu trong kỳ này."));

        var notice = notices[0];
        await audit.LogAsync(AuditAction.ExportFeeDocument, ActorName, ActorId, periodId.ToString(),
            $"Xuất giấy báo phí hộ {notice.Household.HouseholdNumber}, {PeriodPhrase(notice.Period)}", ct);
        return Pdf(FeeDocumentPdf.Notices(notices), FeeDocumentFileNames.Notice(notice.Period, notice.Household.ApartmentCode));
    }

    [HttpGet("bien-nhan/{paymentId:int}")]
    public async Task<IActionResult> GetReceipt(int paymentId, CancellationToken ct)
    {
        var receipt = await service.BuildReceiptAsync(paymentId, ct);
        if (receipt is null)
            return NotFound(new ApiError("NOT_FOUND", "Không tìm thấy lần nộp."));

        await audit.LogAsync(AuditAction.ExportFeeDocument, ActorName, ActorId, receipt.ReceiptNumber,
            $"Xuất biên nhận {receipt.ReceiptNumber} của hộ {receipt.Household.HouseholdNumber}", ct);
        return Pdf(FeeDocumentPdf.Receipt(receipt), FeeDocumentFileNames.Receipt(receipt.ReceiptNumber));
    }

    [HttpPost("ky-thu/{periodId:int}/gui-giay-bao")]
    public async Task<IActionResult> SendNotices(int periodId, CancellationToken ct)
    {
        var result = await service.SendNoticesAsync(ActorId, ActorName, periodId, ct);
        return result.Status switch
        {
            FeeItemStatus.Success => Ok(result.Data),
            FeeItemStatus.NotFound => NotFound(new ApiError("NOT_FOUND", result.Message ?? "Không tìm thấy kỳ thu.")),
            FeeItemStatus.Conflict => Conflict(new ApiError("CONFLICT", result.Message ?? "Dữ liệu đã thay đổi.")),
            _ => BadRequest(new ApiError("INVALID", result.Message ?? "Dữ liệu không hợp lệ."))
        };
    }

    /// <summary>"kỳ thu tháng 12/2026" thay cho id kỳ, để người đọc nhật ký biết ngay là kỳ nào.</summary>
    private static string PeriodPhrase(DocumentPeriod period) =>
        BillingPeriodLabels.Phrase(period.Kind, period.Year, period.Month);

    private FileContentResult Pdf(byte[] bytes, string fileName)
    {
        // Chứng từ có tên chủ hộ và số tiền: không để trình duyệt hay proxy lưu lại
        Response.Headers.CacheControl = "private, no-store";
        return File(bytes, PdfContentType, fileName);
    }
}

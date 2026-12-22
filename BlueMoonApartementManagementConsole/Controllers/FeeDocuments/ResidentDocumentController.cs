using System.Security.Claims;
using BlueMoonApartementManagementConsole.Models.DTOs;
using BlueMoonApartementManagementConsole.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace BlueMoonApartementManagementConsole.Controllers;

/// <summary>
/// Cư dân tải giấy báo phí và biên nhận PDF của hộ mình (PBI-021). Hộ lấy từ tài khoản đang đăng nhập,
/// không nhận id hộ từ client; kỳ hoặc lần nộp của hộ khác, hoặc kỳ mới sau khi đã chuyển đi, trả 404.
/// </summary>
[ApiController]
[Route("api/cu-dan/chung-tu")]
[Authorize(Policy = "CuDan")]
public sealed class ResidentDocumentController(IFeeDocumentService service) : ControllerBase
{
    private const string PdfContentType = "application/pdf";

    private int UserId => int.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!);

    /// <summary>Các kỳ có giấy báo và các lần nộp có biên nhận mà tài khoản được tải (trang dùng để hiện nút tải).</summary>
    [HttpGet]
    public async Task<ActionResult<ResidentDocumentsResponse>> GetDocuments(CancellationToken ct) =>
        Ok(await service.GetResidentDocumentsAsync(UserId, ct));

    [HttpGet("giay-bao/{periodId:int}")]
    public async Task<IActionResult> GetNotice(int periodId, CancellationToken ct)
    {
        var notice = await service.BuildResidentNoticeAsync(UserId, periodId, ct);
        if (notice is null)
            return NotFound(new ApiError("NOT_FOUND", "Không tìm thấy giấy báo phí của hộ trong kỳ này."));

        return Pdf(FeeDocumentPdf.Notices([notice]), FeeDocumentFileNames.Notice(notice.Period, notice.Household.ApartmentCode));
    }

    [HttpGet("bien-nhan/{paymentId:int}")]
    public async Task<IActionResult> GetReceipt(int paymentId, CancellationToken ct)
    {
        var receipt = await service.BuildResidentReceiptAsync(UserId, paymentId, ct);
        if (receipt is null)
            return NotFound(new ApiError("NOT_FOUND", "Không tìm thấy biên nhận của hộ."));

        return Pdf(FeeDocumentPdf.Receipt(receipt), FeeDocumentFileNames.Receipt(receipt.ReceiptNumber));
    }

    private FileContentResult Pdf(byte[] bytes, string fileName)
    {
        Response.Headers.CacheControl = "private, no-store";
        return File(bytes, PdfContentType, fileName);
    }
}

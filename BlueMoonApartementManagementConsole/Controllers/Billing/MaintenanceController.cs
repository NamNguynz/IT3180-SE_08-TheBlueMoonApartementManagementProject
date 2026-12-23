using System.Security.Claims;
using BlueMoonApartementManagementConsole.Models.DTOs;
using BlueMoonApartementManagementConsole.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace BlueMoonApartementManagementConsole.Controllers;

/// <summary>Quỹ bảo trì riêng: số liệu quỹ, phiếu chi (không duyệt 2 cấp) và xuất Excel. BQT và Kế toán dùng được.</summary>
[ApiController]
[Route("api/bao-tri")]
[Authorize(Policy = "TaiChinh")]
public sealed class MaintenanceController(IMaintenanceService maintenance) : ControllerBase
{
    private const string ExcelContentType =
        "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet";

    private int ActorId => int.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!);
    private string ActorName => User.Identity?.Name ?? "unknown";

    [HttpGet("quy")]
    public async Task<ActionResult<MaintenanceOverviewResponse>> GetOverview(CancellationToken ct) =>
        Ok(await maintenance.GetOverviewAsync(ct));

    [HttpGet("quy/excel")]
    public async Task<IActionResult> Export(CancellationToken ct) =>
        File(await maintenance.ExportExcelAsync(ct), ExcelContentType,
            $"bao-cao-bao-tri-{DateTime.Now:yyyyMMdd-HHmmss}.xlsx");

    [HttpGet("chi")]
    public async Task<ActionResult<IReadOnlyList<MaintenanceExpenseResponse>>> GetExpenses(CancellationToken ct) =>
        Ok(await maintenance.GetExpensesAsync(ct));

    /// <summary>Chứng từ của phiếu chi; chỉ người có quyền tài chính mới tải được.</summary>
    [HttpGet("chi/{expenseId:int}/anh")]
    public async Task<IActionResult> GetProof(int expenseId, CancellationToken ct)
    {
        var proof = await maintenance.GetProofAsync(expenseId, ct);
        if (proof is null)
            return NotFound(new ApiError("NOT_FOUND", "Không tìm thấy chứng từ."));

        Response.Headers.CacheControl = "private, no-store";
        return File(proof.Value.Stream, proof.Value.ContentType, enableRangeProcessing: true);
    }

    [HttpPost("chi")]
    [RequestSizeLimit(6 * 1024 * 1024)] // ảnh tối đa 5 MB + phần form
    public async Task<IActionResult> AddExpense(
        [FromForm] MaintenanceExpenseSaveRequest request, IFormFile? proofImage, CancellationToken ct)
    {
        await using var stream = proofImage?.OpenReadStream() ?? Stream.Null;
        var proof = proofImage is null
            ? null
            : new PaymentProofUpload(proofImage.FileName, proofImage.ContentType, proofImage.Length, stream);

        var result = await maintenance.AddExpenseAsync(ActorId, ActorName, request, proof, ct);
        return result.Status switch
        {
            ProfileStatus.Success => Ok(result.Data),
            ProfileStatus.NotFound => NotFound(new ApiError("NOT_FOUND", result.Message ?? "Không tìm thấy.")),
            ProfileStatus.Conflict => Conflict(new ApiError("CONFLICT", result.Message ?? "Dữ liệu đã thay đổi.")),
            _ => BadRequest(new ApiError("INVALID", result.Message ?? "Dữ liệu không hợp lệ."))
        };
    }
}

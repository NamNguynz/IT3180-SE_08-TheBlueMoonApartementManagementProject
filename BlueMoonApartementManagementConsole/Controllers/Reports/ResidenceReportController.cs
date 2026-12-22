using System.Security.Claims;
using BlueMoonApartementManagementConsole.Models.DTOs;
using BlueMoonApartementManagementConsole.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace BlueMoonApartementManagementConsole.Controllers;

/// <summary>
/// Báo cáo cư trú cho cơ quan chức năng qua BQT (PBI-025, gộp PBI-045). Dữ liệu nhân khẩu nên chỉ BQT được xem và xuất
/// (AC-025): Kế toán và Cư dân nhận 403. JSON, Excel và PDF dựng từ cùng một báo cáo nên số liệu luôn khớp nhau.
/// </summary>
[ApiController]
[Route("api/bao-cao/cu-tru")]
[Authorize(Policy = "QuanTriHeThong")]
public sealed class ResidenceReportController(IResidenceReportService reports) : ControllerBase
{
    private int ActorId => int.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!);
    private string ActorName => User.Identity?.Name ?? "unknown";

    [HttpGet]
    public async Task<IActionResult> Get([FromQuery] ResidenceReportQuery query, CancellationToken ct)
    {
        try
        {
            return Ok(await reports.GetAsync(query, ct));
        }
        catch (ArgumentException ex)
        {
            return BadRequest(new ApiError("INVALID", ex.Message));
        }
    }

    [HttpGet("excel")]
    public Task<IActionResult> Excel([FromQuery] ResidenceReportQuery query, CancellationToken ct) =>
        ExportAsync(query, ResidenceReportFormat.Excel, ct);

    [HttpGet("pdf")]
    public Task<IActionResult> Pdf([FromQuery] ResidenceReportQuery query, CancellationToken ct) =>
        ExportAsync(query, ResidenceReportFormat.Pdf, ct);

    private async Task<IActionResult> ExportAsync(ResidenceReportQuery query, ResidenceReportFormat format, CancellationToken ct)
    {
        try
        {
            var file = await reports.ExportAsync(ActorId, ActorName, query, format, ct);
            // File có dữ liệu cá nhân: không cho trình duyệt hay proxy lưu lại, giống chứng từ PBI-021
            Response.Headers.CacheControl = "private, no-store";
            return File(file.Content, file.ContentType, file.FileName);
        }
        catch (ArgumentException ex)
        {
            return BadRequest(new ApiError("INVALID", ex.Message));
        }
    }
}

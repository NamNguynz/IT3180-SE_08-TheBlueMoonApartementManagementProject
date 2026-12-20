using System.Security.Claims;
using BlueMoonApartementManagementConsole.Models.DTOs;
using BlueMoonApartementManagementConsole.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace BlueMoonApartementManagementConsole.Controllers;

/// <summary>API cho trang Hộ &amp; nhân khẩu (PBI-008): lọc, phân trang và xuất danh sách nhân khẩu.</summary>
[ApiController]
[Route("api/nhan-khau")]
[Authorize(Policy = "QuanTriHeThong")]
public sealed class ResidentController(IResidentListService residents) : ControllerBase
{
    private const string ExcelContentType =
        "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet";

    [HttpGet]
    public async Task<ActionResult<PagedResult<ResidentListRow>>> List(
        [FromQuery] ResidentListQuery query, CancellationToken ct) =>
        Ok(await residents.QueryAsync(query, ct));

    /// <summary>Xuất danh sách theo bộ lọc hiện tại (trừ người đã chuyển đi), không giới hạn theo trang.</summary>
    [HttpGet("xuat")]
    public async Task<IActionResult> Export([FromQuery] ResidentListQuery query, CancellationToken ct)
    {
        var actorId = int.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!);
        var actorName = User.Identity?.Name ?? "unknown";
        var bytes = await residents.ExportAsync(actorId, actorName, query, ct);

        return File(bytes, ExcelContentType,
            $"danh-sach-nhan-khau-{DateTime.Now:yyyyMMdd-HHmmss}.xlsx");
    }
}

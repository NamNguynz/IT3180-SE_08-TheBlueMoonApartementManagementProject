using BlueMoonApartementManagementConsole.BackEnd.Models.DTOs;
using BlueMoonApartementManagementConsole.BackEnd.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace BlueMoonApartementManagementConsole.BackEnd.Controllers;

/// <summary>Số liệu tổng quan dùng chung cho sidebar và trang chủ.</summary>
[ApiController]
[Route("api")]
[Authorize]
public sealed class DashboardController(IDashboardService dashboard) : ControllerBase
{
    /// <summary>Đếm tòa nhà/căn hộ cho sidebar: mọi vai trò đã đăng nhập đều xem được.</summary>
    [HttpGet("tong-quan/thong-ke")]
    public async Task<ActionResult<OverviewStatsResponse>> GetStats(CancellationToken ct) =>
        Ok(await dashboard.GetOverviewAsync(ct));

    /// <summary>Số liệu trang chủ dành cho Ban quản trị và Kế toán.</summary>
    [HttpGet("trang-chu")]
    [Authorize(Policy = "TaiChinh")]
    public async Task<ActionResult<DashboardResponse>> GetHome(CancellationToken ct) =>
        Ok(await dashboard.GetHomeAsync(ct));
}

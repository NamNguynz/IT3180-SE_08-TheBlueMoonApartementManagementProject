using BlueMoonApartementManagementConsole.BackEnd.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace BlueMoonApartementManagementConsole.BackEnd.Controllers;

/// <summary>Số liệu tổng quan dùng chung cho sidebar và trang chủ (mọi vai trò đã đăng nhập).</summary>
[ApiController]
[Route("api/tong-quan")]
[Authorize]
public sealed class DashboardController(IDashboardService dashboard) : ControllerBase
{
    [HttpGet("thong-ke")]
    public async Task<ActionResult<OverviewStatsResponse>> GetStats(CancellationToken ct) =>
        Ok(await dashboard.GetOverviewAsync(ct));
}

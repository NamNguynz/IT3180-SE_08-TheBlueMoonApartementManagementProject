using BlueMoonApartementManagementConsole.Infrastructure.Features;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace BlueMoonApartementManagementConsole.Controllers;

/// <summary>
/// API gửi xe (PBI-039). Hiện chỉ có khung phân quyền và cổng phát hành: danh sách rỗng, chưa có dữ liệu phương tiện.
/// Xem được: BQT và Kế toán (policy TaiChinh). API sửa cấu hình phải thêm [Authorize(Policy = "QuanTriHeThong")].
/// </summary>
[ApiController]
[Route("api/gui-xe")]
[Authorize(Policy = "TaiChinh")]
[ServicesV2Gate]
public sealed class ParkingController : ControllerBase
{
    [HttpGet]
    public IActionResult GetAll() => Ok(Array.Empty<object>());
}

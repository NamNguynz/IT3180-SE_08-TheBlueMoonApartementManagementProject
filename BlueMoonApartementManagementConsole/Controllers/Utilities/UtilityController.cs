using BlueMoonApartementManagementConsole.Infrastructure.Features;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace BlueMoonApartementManagementConsole.Controllers;

/// <summary>
/// API điện, nước, internet (PBI-040). Hiện chỉ có khung phân quyền và cổng phát hành: danh sách rỗng, chưa có dữ liệu nhà cung cấp.
/// Xem và ghi nhận phí: BQT và Kế toán (policy TaiChinh). API sửa cấu hình phải thêm [Authorize(Policy = "QuanTriHeThong")].
/// </summary>
[ApiController]
[Route("api/dien-nuoc")]
[Authorize(Policy = "TaiChinh")]
[ServicesV2Gate]
public sealed class UtilityController : ControllerBase
{
    [HttpGet]
    public IActionResult GetAll() => Ok(Array.Empty<object>());
}

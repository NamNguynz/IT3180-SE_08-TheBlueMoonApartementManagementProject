using BlueMoonApartementManagementConsole.Models.DTOs;
using BlueMoonApartementManagementConsole.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace BlueMoonApartementManagementConsole.Controllers;

[ApiController]
[Route("api/nhat-ky")]
[Authorize(Policy = "QuanTriHeThong")]
public class AuditLogController(IAuditService audit) : ControllerBase
{
    [HttpGet]
    public async Task<IActionResult> Get([FromQuery] AuditQuery query, CancellationToken ct)
    {
        try
        {
            return Ok(await audit.QueryAsync(query, ct));
        }
        catch (ArgumentException ex)
        {
            return BadRequest(new ApiError("INVALID_DATE_RANGE", ex.Message));
        }
    }
}
using System.Security.Claims;
using BlueMoonApartementManagementConsole.Models.DTOs;
using BlueMoonApartementManagementConsole.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace BlueMoonApartementManagementConsole.Controllers;

/// <summary>
/// Đợt đóng góp tự nguyện (PBI-012). Xem đợt và ghi nhận đóng góp: Kế toán và BQT (policy TaiChinh);
/// tạo đợt: chỉ BQT (thêm policy QuanTriHeThong, phải thỏa cả hai).
/// </summary>
[ApiController]
[Route("api/dong-gop")]
[Authorize(Policy = "TaiChinh")]
public sealed class ContributionController(IContributionService contributions) : ControllerBase
{
    private int ActorId => int.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!);
    private string ActorName => User.Identity?.Name ?? "unknown";

    [HttpGet]
    public async Task<ActionResult<IReadOnlyList<ContributionCampaignResponse>>> GetAll(CancellationToken ct) =>
        Ok(await contributions.GetCampaignsAsync(ct));

    [HttpGet("{campaignId:int}")]
    public async Task<ActionResult<ContributionCampaignDetailResponse>> Get(int campaignId, CancellationToken ct)
    {
        var campaign = await contributions.GetCampaignAsync(campaignId, ct);
        return campaign is null
            ? NotFound(new ApiError("NOT_FOUND", "Không tìm thấy đợt đóng góp."))
            : Ok(campaign);
    }

    [HttpPost]
    [Authorize(Policy = "QuanTriHeThong")]
    public async Task<IActionResult> Create([FromBody] CreateContributionCampaignRequest request, CancellationToken ct)
    {
        var result = await contributions.CreateCampaignAsync(ActorId, ActorName, request, ct);
        return result.Status switch
        {
            FeeItemStatus.Success => CreatedAtAction(nameof(Get), new { campaignId = result.Data!.Id }, result.Data),
            FeeItemStatus.Conflict => Conflict(new ApiError("CONFLICT", result.Message ?? "Đợt đóng góp đã tồn tại.")),
            _ => BadRequest(new ApiError("INVALID", result.Message ?? "Dữ liệu không hợp lệ."))
        };
    }

    [HttpPost("{campaignId:int}/ghi-nhan")]
    [RequestSizeLimit(6 * 1024 * 1024)] // ảnh tối đa 5 MB + phần form, chặn request quá sớm
    public async Task<IActionResult> Record(
        int campaignId, [FromForm] RecordContributionRequest request, IFormFile? proofImage, CancellationToken ct)
    {
        await using var stream = proofImage?.OpenReadStream() ?? Stream.Null;
        var proof = proofImage is null
            ? null
            : new PaymentProofUpload(proofImage.FileName, proofImage.ContentType, proofImage.Length, stream);

        var result = await contributions.RecordAsync(ActorId, ActorName, campaignId, request, proof, ct);
        return result.Status switch
        {
            FeeItemStatus.Success => CreatedAtAction(nameof(Get), new { campaignId }, result.Data),
            FeeItemStatus.NotFound => NotFound(new ApiError("NOT_FOUND", result.Message ?? "Không tìm thấy đợt đóng góp.")),
            _ => BadRequest(new ApiError("INVALID", result.Message ?? "Dữ liệu không hợp lệ."))
        };
    }

    /// <summary>Phục vụ ảnh minh chứng cho người có quyền tài chính. Không lộ đường dẫn file vật lý.</summary>
    [HttpGet("ghi-nhan/{contributionId:int}/anh-minh-chung")]
    public async Task<IActionResult> GetProofImage(int contributionId, CancellationToken ct)
    {
        var proof = await contributions.GetProofAsync(contributionId, ct);
        if (proof is null)
            return NotFound(new ApiError("NOT_FOUND", "Không tìm thấy ảnh minh chứng."));

        Response.Headers.CacheControl = "private, no-store";
        // FileStreamResult sẽ đóng stream sau khi ghi xong, không đóng ở đây.
        return File(proof.Value.Stream, proof.Value.ContentType, enableRangeProcessing: true);
    }
}

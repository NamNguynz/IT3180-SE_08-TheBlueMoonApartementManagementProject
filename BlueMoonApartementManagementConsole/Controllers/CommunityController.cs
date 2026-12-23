using System.Security.Claims;
using BlueMoonApartementManagementConsole.Infrastructure.FileStorage;
using BlueMoonApartementManagementConsole.Models.DTOs;
using BlueMoonApartementManagementConsole.Models.Entities;
using BlueMoonApartementManagementConsole.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace BlueMoonApartementManagementConsole.Controllers;

[ApiController]
[Route("api/cong-dong")]
[Authorize]
public sealed class CommunityController(ICommunityService community) : ControllerBase
{
    private int UserId => int.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!);
    private int ActorId => UserId;
    private bool IsBqt => User.IsInRole(UserRole.BQT.ToString());

    [HttpGet("ho-gia-dinh")]
    [Authorize(Policy = "QuanTriHeThong")]
    public async Task<ActionResult<IReadOnlyList<HouseholdChoiceResponse>>> GetHouseholds(CancellationToken ct) =>
        Ok(await community.GetHouseholdChoicesAsync(ct));

    [HttpGet("thong-bao")]
    [Authorize(Roles = "BQT,CU_DAN")]
    public async Task<ActionResult<IReadOnlyList<NotificationResponse>>> GetNotifications(CancellationToken ct) =>
        Ok(await community.GetNotificationsAsync(UserId, IsBqt, ct));

    /// <summary>API đếm riêng cho badge: chỉ trả số chưa đọc, không tải cả danh sách thông báo.</summary>
    [HttpGet("thong-bao/chua-doc")]
    [Authorize(Roles = "BQT,CU_DAN")]
    public async Task<ActionResult<UnreadNotificationCountResponse>> GetUnreadNotificationCount(CancellationToken ct) =>
        Ok(new UnreadNotificationCountResponse(await community.GetUnreadNotificationCountAsync(UserId, IsBqt, ct)));

    [HttpPost("thong-bao")]
    [Authorize(Policy = "QuanTriHeThong")]
    public async Task<IActionResult> CreateNotification(
        [FromBody] NotificationCreateRequest request, CancellationToken ct) =>
        ToActionResult(await community.CreateNotificationAsync(ActorId, request, ct));

    [HttpPost("thong-bao/{notificationId:int}/da-doc")]
    [Authorize(Roles = "BQT,CU_DAN")]
    public async Task<IActionResult> MarkNotificationRead(int notificationId, CancellationToken ct) =>
        ToActionResult(await community.MarkNotificationReadAsync(UserId, IsBqt, notificationId, ct));

    [HttpGet("phan-anh")]
    [Authorize(Roles = "BQT,CU_DAN")]
    public async Task<ActionResult<IReadOnlyList<ComplaintResponse>>> GetComplaints(CancellationToken ct) =>
        Ok(await community.GetComplaintsAsync(UserId, IsBqt, ct));

    [HttpPost("phan-anh")]
    [Authorize(Roles = "CU_DAN")]
    [Consumes("multipart/form-data")]
    [RequestSizeLimit(16 * 1024 * 1024)]
    public async Task<IActionResult> CreateComplaint([FromForm] ComplaintCreateRequest request, CancellationToken ct)
    {
        var files = request.Attachments ?? [];
        var streams = files.Select(file => file.OpenReadStream()).ToList();
        try
        {
            var uploads = files.Select((file, index) =>
                new ComplaintAttachmentUpload(file.FileName, file.ContentType, file.Length, streams[index])).ToList();
            return ToActionResult(await community.CreateComplaintAsync(UserId, request, uploads, ct));
        }
        finally
        {
            foreach (var stream in streams)
                await stream.DisposeAsync();
        }
    }

    [HttpPut("phan-anh/{complaintId:int}")]
    [Authorize(Policy = "QuanTriHeThong")]
    public async Task<IActionResult> ReviewComplaint(
        int complaintId, [FromBody] ComplaintReviewRequest request, CancellationToken ct) =>
        ToActionResult(await community.ReviewComplaintAsync(ActorId, complaintId, request, ct));

    [HttpGet("phan-anh/{complaintId:int}/tep/{storedName}")]
    [Authorize(Roles = "BQT,CU_DAN")]
    public async Task<IActionResult> GetComplaintAttachment(
        int complaintId, string storedName, CancellationToken ct)
    {
        var result = await community.OpenComplaintAttachmentAsync(UserId, IsBqt, complaintId, storedName, ct);
        if (result is null)
            return NotFound(new ApiError("NOT_FOUND", "Không tìm thấy tệp đính kèm."));

        Response.Headers.CacheControl = "private, no-store";
        return File(result.Value.Stream, result.Value.ContentType, enableRangeProcessing: true);
    }

    [HttpGet("bieu-quyet")]
    [Authorize(Roles = "BQT,CU_DAN")]
    public async Task<ActionResult<IReadOnlyList<VoteCampaignResponse>>> GetVoteCampaigns(CancellationToken ct) =>
        Ok(await community.GetVoteCampaignsAsync(UserId, IsBqt, ct));

    [HttpPost("bieu-quyet")]
    [Authorize(Policy = "QuanTriHeThong")]
    public async Task<IActionResult> CreateVoteCampaign(
        [FromBody] VoteCampaignCreateRequest request, CancellationToken ct) =>
        ToActionResult(await community.CreateVoteCampaignAsync(ActorId, request, ct));

    [HttpPost("bieu-quyet/{campaignId:int}/phieu")]
    [Authorize(Roles = "CU_DAN")]
    public async Task<IActionResult> SubmitBallot(
        int campaignId, [FromBody] BallotCreateRequest request, CancellationToken ct) =>
        ToActionResult(await community.SubmitBallotAsync(UserId, campaignId, request, ct));

    [HttpPost("bieu-quyet/{campaignId:int}/dong")]
    [Authorize(Policy = "QuanTriHeThong")]
    public async Task<IActionResult> CloseVoteCampaign(int campaignId, CancellationToken ct) =>
        ToActionResult(await community.CloseVoteCampaignAsync(campaignId, ct));

    [HttpGet("co-so-vat-chat")]
    [Authorize(Policy = "QuanTriHeThong")]
    public async Task<ActionResult<IReadOnlyList<FacilityItemResponse>>> GetFacilityItems(CancellationToken ct) =>
        Ok(await community.GetFacilityItemsAsync(ct));

    [HttpPost("co-so-vat-chat")]
    [Authorize(Policy = "QuanTriHeThong")]
    public async Task<IActionResult> CreateFacilityItem(
        [FromBody] FacilityItemSaveRequest request, CancellationToken ct) =>
        ToActionResult(await community.SaveFacilityItemAsync(0, request, ct));

    [HttpPut("co-so-vat-chat/{itemId:int}")]
    [Authorize(Policy = "QuanTriHeThong")]
    public async Task<IActionResult> UpdateFacilityItem(
        int itemId, [FromBody] FacilityItemSaveRequest request, CancellationToken ct) =>
        ToActionResult(await community.SaveFacilityItemAsync(itemId, request, ct));

    [HttpPost("co-so-vat-chat/{itemId:int}/bao-tri")]
    [Authorize(Policy = "QuanTriHeThong")]
    public async Task<IActionResult> CreateMaintenanceTask(
        int itemId, [FromBody] MaintenanceTaskSaveRequest request, CancellationToken ct) =>
        ToActionResult(await community.SaveMaintenanceTaskAsync(itemId, request, ct));

    private IActionResult ToActionResult<T>(CommunityResult<T> result) =>
        result.Status switch
        {
            CommunityResultStatus.Success => Ok(result.Data),
            CommunityResultStatus.NotFound => NotFound(new ApiError("NOT_FOUND", result.Message ?? "Không tìm thấy.")),
            CommunityResultStatus.Conflict => Conflict(new ApiError("CONFLICT", result.Message ?? "Dữ liệu đã thay đổi.")),
            CommunityResultStatus.Forbidden => StatusCode(
                StatusCodes.Status403Forbidden,
                new ApiError("FORBIDDEN", result.Message ?? "Bạn không có quyền thực hiện thao tác này.")),
            _ => BadRequest(new ApiError("INVALID", result.Message ?? "Dữ liệu không hợp lệ."))
        };
}

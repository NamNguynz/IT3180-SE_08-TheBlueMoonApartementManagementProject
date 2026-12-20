using System.Security.Claims;
using BlueMoonApartementManagementConsole.Models.DTOs;
using BlueMoonApartementManagementConsole.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace BlueMoonApartementManagementConsole.Controllers;

/// <summary>
/// Đối soát chuyển khoản (PBI-020, AC-021, AC-022): Kế toán và BQT xem giao dịch ngân hàng, khớp tay hoặc từ chối
/// các giao dịch chưa khớp (bắt buộc ghi lý do), xem các mã thanh toán cư dân tạo gần đây.
/// </summary>
[ApiController]
[Route("api/doi-soat")]
[Authorize(Policy = "TaiChinh")]
public sealed class ReconciliationController(IReconciliationService reconciliation) : ControllerBase
{
    private int ActorId => int.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!);
    private string ActorName => User.Identity?.Name ?? "unknown";

    /// <summary>Giao dịch theo trạng thái (mặc định: tất cả), mới nhất trước, tối đa 200.</summary>
    [HttpGet]
    public async Task<ActionResult<IReadOnlyList<BankTransactionResponse>>> GetTransactions(
        [FromQuery(Name = "trangThai")] BankTransactionStatus? status, CancellationToken ct) =>
        Ok(await reconciliation.GetTransactionsAsync(status, ct));

    [HttpGet("ma-thanh-toan")]
    public async Task<ActionResult<IReadOnlyList<PaymentIntentSummaryResponse>>> GetRecentIntents(CancellationToken ct) =>
        Ok(await reconciliation.GetRecentIntentsAsync(ct));

    [HttpPost("{transactionId:int}/khop")]
    public async Task<IActionResult> Match(int transactionId, [FromBody] MatchBankTransactionRequest request, CancellationToken ct) =>
        ToResult(await reconciliation.MatchAsync(ActorId, ActorName, transactionId, request, ct));

    [HttpPost("{transactionId:int}/tu-choi")]
    public async Task<IActionResult> Reject(int transactionId, [FromBody] RejectBankTransactionRequest request, CancellationToken ct) =>
        ToResult(await reconciliation.RejectAsync(ActorId, ActorName, transactionId, request, ct));

    private IActionResult ToResult(FeeItemOperationResult<BankTransactionResponse> result) =>
        result.Status switch
        {
            FeeItemStatus.Success => Ok(result.Data),
            FeeItemStatus.NotFound => NotFound(new ApiError("NOT_FOUND", result.Message ?? "Không tìm thấy.")),
            FeeItemStatus.Conflict => Conflict(new ApiError("CONFLICT", result.Message ?? "Dữ liệu đã thay đổi.")),
            _ => BadRequest(new ApiError("INVALID", result.Message ?? "Dữ liệu không hợp lệ."))
        };
}

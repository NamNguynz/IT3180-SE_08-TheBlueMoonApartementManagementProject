using BlueMoonApartementManagementConsole.Models;
using BlueMoonApartementManagementConsole.Models.DTOs;
using BlueMoonApartementManagementConsole.Models.Entities;
using BlueMoonApartementManagementConsole.Repositories;

namespace BlueMoonApartementManagementConsole.Services;

/// <summary>Cư dân tạo và theo dõi mã thanh toán QR cho các kỳ của hộ mình (PBI-020). Không nhận id hộ từ client.</summary>
public interface IResidentPaymentService
{
    Task<FeeItemOperationResult<PaymentIntentResponse>> CreateAsync(
        int userId, CreatePaymentIntentRequest request, CancellationToken ct = default);

    /// <summary>Các mã đang chờ thanh toán của hộ (để trang hiện lại khối QR sau khi tải lại).</summary>
    Task<IReadOnlyList<PaymentIntentResponse>> GetPendingAsync(int userId, CancellationToken ct = default);

    /// <summary>Một mã của hộ mình; null nếu không có hoặc thuộc hộ khác.</summary>
    Task<PaymentIntentResponse?> GetAsync(int userId, int intentId, CancellationToken ct = default);

    /// <summary>Ảnh QR (SVG) mở trang ngân hàng demo của mã; <paramref name="siteOrigin"/> dạng "https://ten-mien".</summary>
    Task<string?> GetQrSvgAsync(int userId, int intentId, string siteOrigin, CancellationToken ct = default);
}

/// <summary>
/// Quy tắc tạo mã thanh toán (hướng dẫn thanh toán A + B, mục 5):
///   1. Kỳ thu tồn tại, tài khoản được xem kỳ đó (người đã chuyển đi chỉ các kỳ trước khi chuyển, G5-14)
///      và hộ của tài khoản có khoản phải thu trong kỳ, còn thiếu &gt; 0.
///   2. Số tiền là đồng nguyên, từ 1.000 đ (hoặc đúng số còn thiếu nếu còn thiếu dưới 1.000 đ) tới số còn thiếu:
///      cho nộp một phần, không cho nộp thừa.
///   3. Mỗi hộ, mỗi kỳ chỉ một mã đang chờ: tạo mã mới thì mã cũ chuyển "Đã hủy" (tiền về theo mã cũ sẽ vào hàng đợi).
///   4. Mã có hạn 15 phút; quá hạn thì chuyển "Hết hạn", cư dân tạo mã khác.
/// Nộp xong một phần thì số còn thiếu giảm, cư dân tạo mã mới cho phần còn lại.
/// </summary>
public sealed class ResidentPaymentService(
    IOnlinePaymentRepository repo,
    IPaymentRepository payments,
    IResidentPeriodAccessService periodAccess,
    TimeProvider clock) : IResidentPaymentService
{
    private const decimal MinimumAmount = 1_000m;
    private const int ReferenceAttempts = 3;

    public async Task<FeeItemOperationResult<PaymentIntentResponse>> CreateAsync(
        int userId, CreatePaymentIntentRequest request, CancellationToken ct = default)
    {
        var access = await periodAccess.GetAsync(userId, ct);
        if (access is null)
            return new(FeeItemStatus.NotFound, Message: "Tài khoản chưa được liên kết với hộ gia đình nào.");
        var householdId = access.HouseholdId;

        if (request.Amount <= 0)
            return Invalid("Số tiền thanh toán phải lớn hơn 0.");
        if (request.Amount != decimal.Truncate(request.Amount))
            return Invalid("Số tiền thanh toán phải là số đồng nguyên.");

        // Kỳ sau ngày chuyển đi không hiện trên thẻ Khoản cần đóng nên cũng trả như không tồn tại
        var period = await payments.GetPeriodAsync(request.BillingPeriodId, ct);
        if (period is null || !access.CanSee(period.ChargeDate))
            return new(FeeItemStatus.NotFound, Message: "Không tìm thấy kỳ thu.");

        var phrase = BillingPeriodLabels.Phrase(period.Kind, period.Year, period.Month);
        var due = (await payments.GetDuesAsync(period.Id, householdId, ct)).SingleOrDefault();
        if (due is null)
            return Invalid($"Hộ của bạn không có khoản phải thu trong {phrase}.");

        var paid = (await payments.GetPaidAsync(period.Id, householdId, ct)).SingleOrDefault()?.AmountPaid ?? 0;
        var remaining = due.AmountDue - paid;
        if (remaining <= 0)
            return Invalid($"Hộ đã nộp đủ {phrase}.");
        if (request.Amount < Math.Min(MinimumAmount, remaining))
            return Invalid($"Số tiền thanh toán tối thiểu là {PaymentService.Money(MinimumAmount)} đ.");
        if (request.Amount > remaining)
            return Invalid($"Số tiền vượt số còn thiếu ({PaymentService.Money(remaining)} đ). Không nhận nộp thừa.");

        var now = clock.GetUtcNow();
        await repo.ExpireOverdueAsync(now, ct);

        // Mã ngẫu nhiên gần như không trùng; nếu trùng thì DB từ chối (index unique) và sinh mã khác
        for (var attempt = 0; attempt < ReferenceAttempts; attempt++)
        {
            var reference = PaymentReference.New();
            var intent = new PaymentIntentEntity
            {
                Reference = reference,
                HouseholdId = due.HouseholdId,
                BillingPeriodId = period.Id,
                Amount = request.Amount,
                TransferContent = PaymentReference.TransferContent(due.ApartmentCode, period.Year, period.Month, reference),
                Status = PaymentIntentStatus.ChoThanhToan,
                CreatedById = userId,
                CreatedAt = now,
                ExpiresAt = now + DemoBank.IntentLifetime
            };

            var saved = await repo.AddIntentReplacingPendingAsync(intent, ct);
            if (saved == IntentSaveResult.PendingExists)
                return new(FeeItemStatus.Conflict, Message:
                    "Vừa có mã thanh toán khác được tạo cho kỳ này. Hãy tải lại trang rồi thử lại.");
            if (saved == IntentSaveResult.Saved)
                return new(FeeItemStatus.Success, (await GetAsync(userId, intent.Id, ct))!);
        }

        return new(FeeItemStatus.Conflict, Message: "Không tạo được mã thanh toán. Vui lòng thử lại.");
    }

    public async Task<IReadOnlyList<PaymentIntentResponse>> GetPendingAsync(int userId, CancellationToken ct = default)
    {
        var access = await periodAccess.GetAsync(userId, ct);
        if (access is null)
            return [];

        await repo.ExpireOverdueAsync(clock.GetUtcNow(), ct);
        var intents = (await repo.GetPendingIntentsAsync(access.HouseholdId, ct))
            .Where(i => access.CanSee(i.BillingPeriod.ChargeDate))
            .ToList();
        var result = new List<PaymentIntentResponse>(intents.Count);
        foreach (var intent in intents)
            result.Add(Map(intent, await repo.GetLatestUnmatchedNoteAsync(intent.Id, ct)));
        return result;
    }

    public async Task<PaymentIntentResponse?> GetAsync(int userId, int intentId, CancellationToken ct = default)
    {
        var intent = await OwnIntentAsync(userId, intentId, expire: true, ct);
        return intent is null ? null : Map(intent, await repo.GetLatestUnmatchedNoteAsync(intent.Id, ct));
    }

    public async Task<string?> GetQrSvgAsync(int userId, int intentId, string siteOrigin, CancellationToken ct = default)
    {
        var intent = await OwnIntentAsync(userId, intentId, expire: false, ct);
        return intent is null ? null : DemoBank.QrSvg(siteOrigin.TrimEnd('/') + DemoBank.PagePath(intent.Reference));
    }

    private async Task<PaymentIntentEntity?> OwnIntentAsync(int userId, int intentId, bool expire, CancellationToken ct)
    {
        var access = await periodAccess.GetAsync(userId, ct);
        if (access is null)
            return null;
        if (expire)
            await repo.ExpireOverdueAsync(clock.GetUtcNow(), ct);

        var intent = await repo.GetIntentAsync(intentId, ct);
        // Mã của hộ khác trả như không tồn tại, để không dò được mã của hộ khác;
        // mã của kỳ người đã chuyển đi không còn xem được cũng vậy
        return intent is not null && intent.HouseholdId == access.HouseholdId && access.CanSee(intent.BillingPeriod.ChargeDate)
            ? intent
            : null;
    }

    internal static PaymentIntentResponse Map(PaymentIntentEntity intent, string? unmatchedNote) =>
        new(intent.Id, intent.Reference, intent.BillingPeriodId, intent.BillingPeriod.Year, intent.BillingPeriod.Month,
            intent.BillingPeriod.Kind, intent.Amount, intent.TransferContent, intent.Status, intent.CreatedAt, intent.ExpiresAt,
            intent.PaymentId is { } paymentId ? PaymentService.ReceiptNumber(paymentId) : null,
            $"/api/cu-dan/thanh-toan/{intent.Id}/qr",
            DemoBank.PagePath(intent.Reference),
            unmatchedNote);

    private static FeeItemOperationResult<PaymentIntentResponse> Invalid(string message) =>
        new(FeeItemStatus.Invalid, Message: message);
}

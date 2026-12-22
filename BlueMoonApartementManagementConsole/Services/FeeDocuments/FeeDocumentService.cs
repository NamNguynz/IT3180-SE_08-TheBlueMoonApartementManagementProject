using BlueMoonApartementManagementConsole.Models;
using BlueMoonApartementManagementConsole.Models.DTOs;
using BlueMoonApartementManagementConsole.Models.Entities;
using BlueMoonApartementManagementConsole.Repositories;

namespace BlueMoonApartementManagementConsole.Services;

/// <summary>
/// Giấy báo phí và biên nhận (PBI-021, AC-026). Nhóm chốt (G5): mẫu tự thiết kế, xuất PDF, gửi qua thông báo
/// trên cổng cư dân và tải ở trang Hộ của tôi.
///
/// Số liệu lấy thẳng từ kỳ thu, không lưu bản chụp, nên mỗi lần tải là số mới nhất:
///   giấy báo:  các dòng phải thu của hộ trong kỳ (gộp theo khoản như cổng cư dân), phải nộp = tổng thành tiền,
///              đã nộp = tổng các lần nộp tới lúc lập, còn phải nộp = phải nộp − đã nộp (không âm);
///   biên nhận: lần nộp đó, và tình hình kỳ tính tới hết lần nộp đó (các lần nộp có id ≤ id lần này).
///
/// Cư dân chỉ xem chứng từ của hộ mình. Người đã chuyển đi giữ chứng từ các kỳ cũ, không thấy kỳ mới (G5-14):
/// kỳ cũ là kỳ có ngày tính phí không sau ngày chuyển đi. Quy tắc dùng chung với thẻ Khoản cần đóng và mã QR,
/// nằm ở <see cref="ResidentPeriodAccessService"/>.
/// </summary>
public sealed class FeeDocumentService(
    IFeeDocumentRepository repo,
    IPaymentService payments,
    IResidentPeriodAccessService periodAccess,
    IAuditService audit,
    TimeProvider clock) : IFeeDocumentService
{
    // ---- Kế toán ----

    public async Task<FeeDocumentPeriodResponse?> GetPeriodAsync(int periodId, CancellationToken ct = default)
    {
        // Số phải thu, đã nộp của từng hộ lấy từ cùng chỗ với trang Ghi nhận thanh toán để hai trang luôn khớp
        var collection = await payments.GetPeriodAsync(periodId, ct);
        if (collection is null)
            return null;

        var sent = await repo.GetSentNoticesAsync(periodId, ct);
        var households = collection.Households
            .Select(h => new FeeDocumentHouseholdResponse(
                h.HouseholdId, h.HouseholdNumber, h.ApartmentCode, h.Building,
                h.AmountDue, h.AmountPaid, h.Remaining, h.Status,
                sent.TryGetValue(h.HouseholdId, out var sentAt) ? sentAt : null))
            .ToList();

        var receipts = (await repo.GetPaymentsAsync(periodId, null, ct))
            .OrderByDescending(p => p.Id)
            .Select(p => new FeeDocumentReceiptResponse(
                p.Id, PaymentService.ReceiptNumber(p.Id), p.HouseholdId, p.Household.HouseholdNumber,
                p.Household.Apartment.Code, p.Amount, p.PaidAt, p.Method))
            .ToList();

        return new FeeDocumentPeriodResponse(
            collection.BillingPeriodId, collection.Year, collection.Month, collection.Kind, collection.DueDate,
            households, receipts);
    }

    public async Task<IReadOnlyList<FeeNoticeDocument>?> BuildNoticesAsync(
        int periodId, int? householdId, CancellationToken ct = default)
    {
        var period = await repo.GetPeriodAsync(periodId, ct);
        if (period is null)
            return null;

        var receivables = await repo.GetReceivablesAsync(periodId, householdId, ct);
        var paidByHousehold = (await repo.GetPaymentsAsync(periodId, householdId, ct))
            .GroupBy(p => p.HouseholdId)
            .ToDictionary(g => g.Key, g => g.Sum(p => p.Amount));
        var issuedAt = clock.GetUtcNow();

        return receivables
            .GroupBy(r => r.HouseholdId)
            .Select(group =>
            {
                var lines = NoticeLines(group);
                var amountDue = lines.Sum(l => l.Amount);
                var amountPaid = paidByHousehold.GetValueOrDefault(group.Key);
                return new FeeNoticeDocument(
                    ToDocumentPeriod(period), ToDocumentHousehold(group.First().Household), lines,
                    amountDue, amountPaid, Math.Max(amountDue - amountPaid, 0), issuedAt);
            })
            .OrderBy(n => n.Household.Building)
            .ThenBy(n => n.Household.ApartmentCode)
            .ToList();
    }

    public async Task<PaymentReceiptDocument?> BuildReceiptAsync(int paymentId, CancellationToken ct = default)
    {
        var payment = await repo.GetPaymentAsync(paymentId, ct);
        if (payment is null)
            return null;

        var amountDue = (await repo.GetReceivablesAsync(payment.BillingPeriodId, payment.HouseholdId, ct)).Sum(r => r.Amount);
        // Id tăng theo thứ tự ghi nhận, nên "tính tới hết lần nộp này" là các lần nộp có id không lớn hơn
        var paidToDate = (await repo.GetPaymentsAsync(payment.BillingPeriodId, payment.HouseholdId, ct))
            .Where(p => p.Id <= payment.Id)
            .Sum(p => p.Amount);

        // Lần nộp tự khớp qua QR lưu người tạo mã (chính cư dân) làm người ghi, nên biên nhận ghi là hệ thống
        var recordedBy = await repo.IsAutoMatchedAsync(payment.Id, ct)
            ? FeeDocumentLabels.AutoMatchedRecorder
            : DisplayName(payment.RecordedBy);

        return new PaymentReceiptDocument(
            PaymentService.ReceiptNumber(payment.Id),
            ToDocumentPeriod(payment.BillingPeriod),
            ToDocumentHousehold(payment.Household),
            payment.Amount, payment.PaidAt, payment.Method, payment.Reference, payment.PayerName, payment.Note,
            recordedBy, payment.RecordedAt,
            amountDue, paidToDate, Math.Max(amountDue - paidToDate, 0),
            clock.GetUtcNow());
    }

    public async Task<FeeItemOperationResult<SendFeeNoticesResponse>> SendNoticesAsync(
        int actorId, string actorName, int periodId, CancellationToken ct = default)
    {
        var notices = await BuildNoticesAsync(periodId, null, ct);
        if (notices is null)
            return new(FeeItemStatus.NotFound, Message: "Không tìm thấy kỳ thu.");
        if (notices.Count == 0)
            return new(FeeItemStatus.Invalid, Message: "Kỳ thu chưa có khoản phải thu của hộ nào nên không có giấy báo để gửi.");

        // Hộ đã được gửi thì bỏ qua: bấm gửi lại chỉ gửi cho các hộ còn thiếu (ví dụ hộ vừa được bổ sung vào kỳ)
        var sent = await repo.GetSentNoticesAsync(periodId, ct);
        var now = clock.GetUtcNow();
        var newNotices = notices
            .Where(n => !sent.ContainsKey(n.Household.HouseholdId))
            .Select(n => new FeeNoticeEntity
            {
                BillingPeriodId = periodId,
                HouseholdId = n.Household.HouseholdId,
                SentById = actorId,
                SentAt = now,
                Notification = new NotificationEntity
                {
                    Title = NotificationTitle(n.Period),
                    Content = NotificationContent(n),
                    Audience = NotificationAudience.Household,
                    HouseholdId = n.Household.HouseholdId,
                    PublishedAt = now,
                    CreatedById = actorId
                }
            })
            .ToList();
        if (newNotices.Count == 0)
            return new(FeeItemStatus.Success, new SendFeeNoticesResponse(0, sent.Count));

        if (!await repo.AddNoticesAsync(newNotices, ct))
            return new(FeeItemStatus.Conflict,
                Message: "Giấy báo của kỳ này vừa được gửi từ một phiên khác. Tải lại trang rồi thử lại.");

        var period = notices[0].Period;
        await audit.LogAsync(AuditAction.SendFeeNotices, actorName, actorId, periodId.ToString(),
            $"Gửi giấy báo phí {BillingPeriodLabels.Phrase(period.Kind, period.Year, period.Month)} cho {newNotices.Count} hộ " +
            $"({sent.Count} hộ đã gửi trước đó)", ct);
        return new(FeeItemStatus.Success, new SendFeeNoticesResponse(newNotices.Count, sent.Count));
    }

    // ---- Cư dân ----

    public async Task<ResidentDocumentsResponse> GetResidentDocumentsAsync(int userId, CancellationToken ct = default)
    {
        var access = await ResidentAccessAsync(userId, ct);
        if (access is null)
            return new ResidentDocumentsResponse([], []);

        var receipts = (await repo.GetHouseholdPaymentsAsync(access.HouseholdId, ct))
            .Where(p => access.PeriodIds.Contains(p.BillingPeriodId))
            .Select(p => new ResidentReceiptDocumentResponse(p.Id, PaymentService.ReceiptNumber(p.Id)))
            .ToList();
        return new ResidentDocumentsResponse(access.PeriodIds.Order().ToList(), receipts);
    }

    public async Task<FeeNoticeDocument?> BuildResidentNoticeAsync(int userId, int periodId, CancellationToken ct = default)
    {
        var access = await ResidentAccessAsync(userId, ct);
        if (access is null || !access.PeriodIds.Contains(periodId))
            return null;

        var notices = await BuildNoticesAsync(periodId, access.HouseholdId, ct);
        return notices?.SingleOrDefault();
    }

    public async Task<PaymentReceiptDocument?> BuildResidentReceiptAsync(int userId, int paymentId, CancellationToken ct = default)
    {
        var access = await ResidentAccessAsync(userId, ct);
        if (access is null)
            return null;

        var payment = (await repo.GetHouseholdPaymentsAsync(access.HouseholdId, ct)).FirstOrDefault(p => p.Id == paymentId);
        if (payment is null || !access.PeriodIds.Contains(payment.BillingPeriodId))
            return null;

        return await BuildReceiptAsync(paymentId, ct);
    }

    // ---- Hỗ trợ ----

    private sealed record ResidentAccess(int HouseholdId, HashSet<int> PeriodIds);

    /// <summary>Hộ của tài khoản và các kỳ được xem chứng từ; null nếu tài khoản chưa gắn với nhân khẩu nào.</summary>
    private async Task<ResidentAccess?> ResidentAccessAsync(int userId, CancellationToken ct)
    {
        var access = await periodAccess.GetAsync(userId, ct);
        if (access is null)
            return null;

        var periods = await repo.GetHouseholdPeriodsAsync(access.HouseholdId, ct);
        return new ResidentAccess(access.HouseholdId,
            periods.Where(p => access.CanSee(p.ChargeDate)).Select(p => p.BillingPeriodId).ToHashSet());
    }

    /// <summary>Họ tên người ghi nhận trên biên nhận; tài khoản chưa có họ tên thì dùng tên đăng nhập.</summary>
    private static string DisplayName(AppUserEntity user) =>
        string.IsNullOrWhiteSpace(user.FullName) ? user.Username : user.FullName.Trim();

    /// <summary>Gộp theo khoản của kỳ như cổng cư dân (một khoản có thể có nhiều dòng phải thu, ví dụ nhiều xe).</summary>
    private static List<FeeNoticeLine> NoticeLines(IEnumerable<ReceivableEntity> receivables) =>
        receivables
            .GroupBy(r => r.BillingPeriodItemId)
            .Select(item =>
            {
                var feeItem = item.First().BillingPeriodItem.FeeItem;
                return new FeeNoticeLine(
                    feeItem.Code, feeItem.Name, feeItem.CalculationBasis,
                    item.Sum(r => r.Quantity), item.Max(r => r.Rate), item.First().RateSource, item.Sum(r => r.Amount));
            })
            .OrderBy(l => l.Code, StringComparer.Ordinal)
            .ToList();

    private static DocumentPeriod ToDocumentPeriod(BillingPeriodEntity period) =>
        new(period.Kind, period.Year, period.Month, period.ChargeDate, period.DueDate);

    private static DocumentHousehold ToDocumentHousehold(HouseholdEntity household) =>
        new(household.Id, household.HouseholdNumber, household.HeadName,
            household.Apartment?.Code ?? string.Empty, household.Apartment?.Building?.Name ?? string.Empty);

    private static string NotificationTitle(DocumentPeriod period) =>
        $"Giấy báo phí {BillingPeriodLabels.MonthPhrase(period.Kind, period.Year, period.Month)}";

    // Không chép số tiền vào thông báo: số đổi theo các lần nộp và lần bổ sung kỳ, còn thông báo thì giữ nguyên
    // và mỗi hộ chỉ nhận một lần. Số mới nhất luôn ở thẻ Khoản cần đóng và trong file PDF (lập lại mỗi lần tải).
    private static string NotificationContent(FeeNoticeDocument notice) =>
        $"Hộ {notice.Household.HouseholdNumber}, căn hộ {notice.Household.ApartmentCode}: đã có giấy báo phí, " +
        $"hạn nộp {FeeDocumentFormat.Date(notice.Period.DueDate)}. Số phải nộp, đã nộp và còn phải nộp mới nhất " +
        "xem ở thẻ Khoản cần đóng trên trang Hộ của tôi; tải giấy báo phí (PDF) cũng ở thẻ này.";
}

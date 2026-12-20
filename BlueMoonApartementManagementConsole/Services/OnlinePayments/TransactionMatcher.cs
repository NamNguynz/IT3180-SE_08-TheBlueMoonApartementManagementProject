namespace BlueMoonApartementManagementConsole.Services;

/// <summary>Những gì bộ khớp cần biết về mã thanh toán tìm thấy trong nội dung chuyển khoản.</summary>
public sealed record IntentSnapshot(PaymentIntentStatus Status, decimal Amount, DateTimeOffset ExpiresAt);

/// <summary>Kết quả khớp: tự ghi lần nộp, hoặc đưa vào hàng đợi đối soát kèm lý do cho Kế toán.</summary>
public sealed record MatchDecision(bool IsMatch, string? Reason)
{
    public static MatchDecision Match { get; } = new(true, null);
    public static MatchDecision Queue(string reason) => new(false, reason);
}

/// <summary>
/// Bộ khớp giao dịch (PBI-020, AC-021, AC-022), thuần logic để test riêng. Ngân hàng demo và webhook ngân hàng thật
/// (sau này) đều đi qua đây, nên demo chứng minh đúng logic chạy thật, không phải một nhánh if riêng.
///
/// Chỉ tự ghi lần nộp khi đủ cả bốn điều kiện: là tiền vào; nội dung có mã thanh toán còn hiệu lực (đang chờ, chưa quá hạn);
/// số tiền đúng bằng số của mã; và hộ vẫn còn thiếu ít nhất chừng đó. Mọi trường hợp khác (thiếu, thừa, sai nội dung,
/// hết hạn, mã đã dùng hoặc đã hủy, hộ vừa nộp ở quầy) đều vào hàng đợi để Kế toán quyết định, không tự ghi.
/// </summary>
public static class TransactionMatcher
{
    public static MatchDecision Decide(
        IntentSnapshot? intent, string transferType, decimal amount, decimal remaining, DateTimeOffset receivedAt)
    {
        if (!string.Equals(transferType, "in", StringComparison.OrdinalIgnoreCase))
            return MatchDecision.Queue("Không phải giao dịch tiền vào.");
        if (intent is null)
            return MatchDecision.Queue("Nội dung chuyển khoản không có mã thanh toán hợp lệ.");

        switch (intent.Status)
        {
            case PaymentIntentStatus.DaThanhToan:
                return MatchDecision.Queue("Mã thanh toán này đã được thanh toán trước đó.");
            case PaymentIntentStatus.Huy:
                return MatchDecision.Queue("Mã thanh toán đã bị hủy vì cư dân tạo mã mới cho kỳ này.");
            case PaymentIntentStatus.HetHan:
                return MatchDecision.Queue("Tiền về sau khi mã thanh toán đã hết hạn.");
        }
        if (receivedAt > intent.ExpiresAt)
            return MatchDecision.Queue("Tiền về sau khi mã thanh toán đã hết hạn.");

        if (amount < intent.Amount)
            return MatchDecision.Queue(
                $"Chuyển thiếu: nhận {PaymentService.Money(amount)} đ, mã thanh toán là {PaymentService.Money(intent.Amount)} đ.");
        if (amount > intent.Amount)
            return MatchDecision.Queue(
                $"Chuyển thừa: nhận {PaymentService.Money(amount)} đ, mã thanh toán là {PaymentService.Money(intent.Amount)} đ. Không tự ghi vượt.");

        if (remaining <= 0)
            return MatchDecision.Queue("Hộ đã nộp đủ kỳ này trong lúc chờ tiền về.");
        if (amount > remaining)
            return MatchDecision.Queue(
                $"Hộ chỉ còn thiếu {PaymentService.Money(remaining)} đ (đã nộp thêm trong lúc chờ tiền về).");

        return MatchDecision.Match;
    }
}

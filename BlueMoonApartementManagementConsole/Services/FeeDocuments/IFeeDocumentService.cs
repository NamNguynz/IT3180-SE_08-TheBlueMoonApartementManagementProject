using BlueMoonApartementManagementConsole.Models.DTOs;

namespace BlueMoonApartementManagementConsole.Services;

/// <summary>Giấy báo phí (theo hộ + kỳ) và biên nhận (theo lần nộp) cho Kế toán và cư dân (PBI-021).</summary>
public interface IFeeDocumentService
{
    // ---- Kế toán ----

    Task<FeeDocumentPeriodResponse?> GetPeriodAsync(int periodId, CancellationToken ct = default);

    /// <summary>
    /// Giấy báo của kỳ: một hộ (<paramref name="householdId"/>) hoặc mọi hộ có khoản phải thu.
    /// Null nếu kỳ không tồn tại; danh sách rỗng nếu hộ không có khoản phải thu trong kỳ.
    /// </summary>
    Task<IReadOnlyList<FeeNoticeDocument>?> BuildNoticesAsync(int periodId, int? householdId, CancellationToken ct = default);

    Task<PaymentReceiptDocument?> BuildReceiptAsync(int paymentId, CancellationToken ct = default);

    /// <summary>Gửi giấy báo lên cổng cư dân cho các hộ của kỳ chưa được gửi (mỗi hộ một thông báo riêng).</summary>
    Task<FeeItemOperationResult<SendFeeNoticesResponse>> SendNoticesAsync(
        int actorId, string actorName, int periodId, CancellationToken ct = default);

    // ---- Cư dân: chỉ hộ của tài khoản đang đăng nhập ----

    Task<ResidentDocumentsResponse> GetResidentDocumentsAsync(int userId, CancellationToken ct = default);

    /// <summary>Null nếu kỳ không thuộc hộ mình hoặc là kỳ mới sau khi đã chuyển đi.</summary>
    Task<FeeNoticeDocument?> BuildResidentNoticeAsync(int userId, int periodId, CancellationToken ct = default);

    /// <summary>Null nếu lần nộp không thuộc hộ mình hoặc thuộc kỳ mới sau khi đã chuyển đi.</summary>
    Task<PaymentReceiptDocument?> BuildResidentReceiptAsync(int userId, int paymentId, CancellationToken ct = default);
}

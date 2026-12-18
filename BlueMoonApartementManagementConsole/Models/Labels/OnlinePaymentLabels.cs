namespace BlueMoonApartementManagementConsole.Models;

/// <summary>
/// Nhãn tiếng Việt của mã thanh toán QR và giao dịch ngân hàng (PBI-020). Trang Hộ của tôi và trang Đối soát
/// sinh datalist từ các danh sách này, JS đọc nhãn từ đó. Thêm giá trị enum mới thì thêm nhãn ở đây;
/// test trong TransactionMatcherTests báo lỗi nếu quên.
/// </summary>
public static class OnlinePaymentLabels
{
    public static IReadOnlyList<(PaymentIntentStatus Status, string Label)> IntentStatuses { get; } =
    [
        (PaymentIntentStatus.ChoThanhToan, "Chờ thanh toán"),
        (PaymentIntentStatus.DaThanhToan, "Đã thanh toán"),
        (PaymentIntentStatus.HetHan, "Hết hạn"),
        (PaymentIntentStatus.Huy, "Đã hủy"),
    ];

    public static IReadOnlyList<(BankTransactionStatus Status, string Label)> TransactionStatuses { get; } =
    [
        (BankTransactionStatus.ChuaKhop, "Chưa khớp"),
        (BankTransactionStatus.DaKhop, "Đã khớp"),
        (BankTransactionStatus.TuChoi, "Đã từ chối"),
    ];

    public static IReadOnlyList<(DemoTransferKind Kind, string Label)> DemoTransfers { get; } =
    [
        (DemoTransferKind.Dung, "Chuyển đúng"),
        (DemoTransferKind.Thieu, "Chuyển thiếu (50%)"),
        (DemoTransferKind.Thua, "Chuyển thừa (+10.000 đ)"),
        (DemoTransferKind.SaiNoiDung, "Sai nội dung"),
        (DemoTransferKind.GuiTrung, "Gửi trùng giao dịch trước"),
    ];
}

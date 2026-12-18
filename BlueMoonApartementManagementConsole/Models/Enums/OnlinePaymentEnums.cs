namespace BlueMoonApartementManagementConsole.Models.Enums;

/// <summary>
/// Trạng thái mã thanh toán QR (PBI-020). Lưu trong DB dạng chuỗi; thêm giá trị mới thì sửa cả check constraint
/// ck_payment_intents_status và OnlinePaymentLabels.
/// </summary>
public enum PaymentIntentStatus
{
    /// <summary>Đang chờ tiền về, chưa quá hạn.</summary>
    ChoThanhToan,
    /// <summary>Đã có lần nộp được ghi nhận từ giao dịch của mã này.</summary>
    DaThanhToan,
    /// <summary>Quá hạn (15 phút) mà chưa có tiền về khớp.</summary>
    HetHan,
    /// <summary>Cư dân tạo mã mới cho cùng kỳ nên mã cũ bị hủy.</summary>
    Huy
}

/// <summary>
/// Trạng thái giao dịch ngân hàng nhận được (PBI-020, AC-021, AC-022). Lưu trong DB dạng chuỗi; thêm giá trị mới thì
/// sửa cả check constraint ck_bank_transactions_status và OnlinePaymentLabels.
/// </summary>
public enum BankTransactionStatus
{
    /// <summary>Chưa ghi được lần nộp: nằm trong hàng đợi đối soát chờ Kế toán.</summary>
    ChuaKhop,
    /// <summary>Đã ghi lần nộp (tự động hoặc Kế toán khớp tay).</summary>
    DaKhop,
    /// <summary>Kế toán từ chối, kèm lý do; không ghi lần nộp.</summary>
    TuChoi
}

/// <summary>Các kiểu chuyển khoản mà ngân hàng demo giả lập được (theo hướng dẫn thanh toán A + B, mục 8).</summary>
public enum DemoTransferKind
{
    /// <summary>Đúng số tiền, nội dung có mã thanh toán.</summary>
    Dung,
    /// <summary>Chuyển 50% số tiền.</summary>
    Thieu,
    /// <summary>Chuyển dư 10.000 đ.</summary>
    Thua,
    /// <summary>Nội dung không có mã thanh toán.</summary>
    SaiNoiDung,
    /// <summary>Ngân hàng gửi lại đúng giao dịch trước đó (cùng mã giao dịch ngân hàng).</summary>
    GuiTrung
}


namespace BlueMoonApartementManagementConsole.Models.Enums;

/// <summary>
/// Trạng thái thanh toán của một hộ trong một kỳ thu. Không lưu trong DB mà tính lại mỗi lần đọc
/// từ số phải thu và tổng các lần nộp, nên không thể lệch với các lần nộp thực tế (AC-018, AC-020).
/// </summary>
public enum PaymentStatus
{
    ChuaNop,
    NopMotPhan,
    DaNopDu
}

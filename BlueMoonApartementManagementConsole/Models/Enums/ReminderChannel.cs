
namespace BlueMoonApartementManagementConsole.Models.Enums;

/// <summary>
/// Kênh Kế toán đã dùng để nhắc nộp. Nhắc tự động qua thông báo của hệ thống phụ thuộc kênh thông báo
/// (FEA-028, v3.0) nên chưa có; ở đây chỉ ghi nhận các cách nhắc thủ công.
/// Lưu trong DB dạng chuỗi; thêm giá trị mới thì sửa cả check constraint ck_debt_reminders_channel và DebtLabels.
/// </summary>
public enum ReminderChannel
{
    GiayBao,
    DienThoai,
    TrucTiep,
    TinNhan
}

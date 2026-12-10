
namespace BlueMoonApartementManagementConsole.Models.Enums;

/// <summary>
/// Phương thức thanh toán (OBS-002): tiền mặt tại văn phòng BQT/Kế toán, hoặc chuyển khoản.
/// Lưu trong DB dạng chuỗi; thêm giá trị mới thì sửa cả check constraint ck_payments_method và PaymentLabels.
/// </summary>
public enum PaymentMethod
{
    TienMat,
    ChuyenKhoan
}

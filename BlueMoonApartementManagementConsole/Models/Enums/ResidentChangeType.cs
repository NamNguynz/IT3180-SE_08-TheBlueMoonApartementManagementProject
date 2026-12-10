
namespace BlueMoonApartementManagementConsole.Models.Enums;

/// <summary>
/// Loại biến động nhân khẩu (PBI-007, US-007, FEA-006).
/// ChuyenDen, TamTru tạo nhân khẩu mới; TamVang, TroVe, ChuyenDi áp dụng cho nhân khẩu đã có trong hộ.
/// TroVe (kết thúc tạm vắng) không có trong danh sách của W02, thêm vào để nhân khẩu tạm vắng
/// có đường quay về thường trú (chờ PO xác nhận).
/// Lưu trong DB dạng chuỗi; thêm giá trị mới thì sửa cả check constraint ck_resident_changes_type
/// và ResidentChangeLabels.
/// </summary>
public enum ResidentChangeType
{
    ChuyenDen,
    TamTru,
    TamVang,
    TroVe,
    ChuyenDi
}

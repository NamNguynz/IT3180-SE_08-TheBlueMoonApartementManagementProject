
namespace BlueMoonApartementManagementConsole.Models.Enums;

/// <summary>
/// Tình trạng cư trú hiện tại của nhân khẩu (PBI-007, LAW-004). Chỉ đổi qua ghi nhận biến động
/// (ResidentChangeService), để mỗi lần đổi đều có một dòng lịch sử trong resident_changes.
/// Lưu trong DB dạng chuỗi; thêm giá trị mới thì sửa cả check constraint ck_residents_residence_status
/// và ResidentChangeLabels.
/// </summary>
public enum ResidenceStatus
{
    ThuongTru,
    TamTru,
    TamVang,
    DaChuyenDi
}

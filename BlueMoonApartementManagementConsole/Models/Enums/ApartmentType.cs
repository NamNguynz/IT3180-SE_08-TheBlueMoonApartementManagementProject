
namespace BlueMoonApartementManagementConsole.Models.Enums;

/// <summary>
/// Loại hình căn hộ (PBI-002, LOG-008: căn hộ cơ bản / penthouse / kiot, dùng cho tra cứu và đơn giá riêng).
/// Lưu trong DB dạng chuỗi; thêm giá trị mới thì sửa cả check constraint ck_apartments_type và ApartmentTypeLabels.
/// </summary>
public enum ApartmentType
{
    CanHo,
    Kiot,
    Penthouse
}

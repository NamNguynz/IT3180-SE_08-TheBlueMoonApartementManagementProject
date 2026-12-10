
namespace BlueMoonApartementManagementConsole.Models.Enums;

/// <summary>
/// Quan hệ của nhân khẩu với chủ hộ. Mỗi hộ có đúng một nhân khẩu là chủ hộ (ChuHo);
/// lưu trong DB dạng chuỗi, thêm giá trị mới thì sửa cả check constraint và ResidentRelationshipLabels.
/// </summary>
public enum ResidentRelationship
{
    Khac,
    ChuHo,
    VoChong,
    Con,
    ChaMe,
    AnhChiEm,
    OngBa,
    Chau
}

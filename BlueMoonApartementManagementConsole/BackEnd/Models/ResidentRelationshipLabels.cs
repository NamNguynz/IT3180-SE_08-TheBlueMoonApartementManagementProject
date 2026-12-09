using BlueMoonApartementManagementConsole.BackEnd.Models.Enities;

namespace BlueMoonApartementManagementConsole.BackEnd.Models;

/// <summary>
/// Nhãn tiếng Việt của quan hệ với chủ hộ, dùng chung cho ô chọn ở form nhân khẩu
/// (apartment-profiles.js và resident-changes.js đọc nhãn từ các option mà trang sinh ra từ danh sách này).
/// Thêm giá trị mới vào ResidentRelationship thì thêm nhãn ở đây.
/// </summary>
public static class ResidentRelationshipLabels
{
    public static IReadOnlyList<(ResidentRelationship Relationship, string Label)> All { get; } =
    [
        (ResidentRelationship.ChuHo, "Là chủ hộ"),
        (ResidentRelationship.VoChong, "Vợ/Chồng"),
        (ResidentRelationship.Con, "Con"),
        (ResidentRelationship.ChaMe, "Cha/Mẹ"),
        (ResidentRelationship.AnhChiEm, "Anh/Chị/Em"),
        (ResidentRelationship.OngBa, "Ông/Bà"),
        (ResidentRelationship.Chau, "Cháu"),
        (ResidentRelationship.Khac, "Khác"),
    ];
}

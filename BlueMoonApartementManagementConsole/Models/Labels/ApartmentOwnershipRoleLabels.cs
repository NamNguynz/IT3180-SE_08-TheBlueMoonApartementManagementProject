using BlueMoonApartementManagementConsole.Models.Enums;

namespace BlueMoonApartementManagementConsole.Models;

/// <summary>
/// Nhãn tiếng Việt của vai trò sở hữu căn hộ, dùng chung cho form và badge ở tab Sở hữu
/// (apartment-profiles.js đọc nhãn từ chính các option do trang sinh ra).
/// Thêm giá trị mới vào ApartmentOwnershipRole thì thêm nhãn ở đây.
/// </summary>
public static class ApartmentOwnershipRoleLabels
{
    public static IReadOnlyList<(ApartmentOwnershipRole Role, string Label)> All { get; } =
    [
        (ApartmentOwnershipRole.ChuSoHuu, "Chủ sở hữu"),
        (ApartmentOwnershipRole.NguoiThue, "Người thuê")
    ];

    /// <summary>Trả nhãn tiếng Việt, fallback sang tên enum nếu có giá trị mới chưa kịp thêm nhãn.</summary>
    public static string LabelOf(ApartmentOwnershipRole role) =>
        All.FirstOrDefault(x => x.Role == role).Label ?? role.ToString();

    public static string BadgeClassOf(ApartmentOwnershipRole role) => role switch
    {
        ApartmentOwnershipRole.ChuSoHuu => "badge badge-ok",
        _ => "badge badge-muted"
    };
}

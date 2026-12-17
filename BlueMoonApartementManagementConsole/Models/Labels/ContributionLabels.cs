using BlueMoonApartementManagementConsole.Models.DTOs;

namespace BlueMoonApartementManagementConsole.Models;

/// <summary>
/// Nhãn tiếng Việt của tình trạng đợt đóng góp (PBI-012). Trang Đợt đóng góp sinh các option từ danh sách này,
/// contributions.js đọc nhãn từ đó. Thêm giá trị enum mới thì thêm nhãn ở đây;
/// test trong ContributionServiceTests báo lỗi nếu quên.
/// </summary>
public static class ContributionLabels
{
    public static IReadOnlyList<(ContributionCampaignStatus Status, string Label)> Statuses { get; } =
    [
        (ContributionCampaignStatus.SapDienRa, "Sắp diễn ra"),
        (ContributionCampaignStatus.DangDienRa, "Đang diễn ra"),
        (ContributionCampaignStatus.DaKetThuc, "Đã kết thúc"),
    ];
}

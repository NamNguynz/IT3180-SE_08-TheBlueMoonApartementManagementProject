using BlueMoonApartementManagementConsole.BackEnd.Models.Enities;

namespace BlueMoonApartementManagementConsole.BackEnd.Models;

/// <summary>Nhãn tiếng Việt của vai trò người dùng, dùng chung cho layout, trang chủ và báo cáo.</summary>
public static class UserRoleLabels
{
    public static string Label(UserRole role) => role switch
    {
        UserRole.BQT => "Ban Quản Trị",
        UserRole.KE_TOAN => "Kế Toán",
        UserRole.CU_DAN => "Cư Dân",
        _ => role.ToString()
    };

    public static string Label(string role) =>
        Enum.TryParse<UserRole>(role, out var parsed) ? Label(parsed) : role;
}

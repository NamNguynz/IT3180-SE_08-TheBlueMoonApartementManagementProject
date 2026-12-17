namespace BlueMoonApartementManagementConsole.Models.Enums;

/// <summary>Tình trạng chỉ số của một hộ trong một tháng tiêu thụ (PBI-040).</summary>
public enum UtilityReadingStatus
{
    /// <summary>Chưa nhập chỉ số tháng này.</summary>
    ChuaNhap,

    /// <summary>Đã nhập, chưa vào kỳ thu hộ, còn sửa được nếu là chỉ số mới nhất của hộ.</summary>
    DaNhap,

    /// <summary>Đã có dòng phải thu của tháng này trong kỳ thu hộ, không sửa nữa.</summary>
    DaVaoKy
}

namespace BlueMoonApartementManagementConsole.Models.Enums;

/// <summary>
/// Khoảng thời gian của báo cáo cư trú (PBI-025, gộp PBI-045). Theo câu trả lời G5 của nhóm: 1 ngày, tuần, tháng.
/// Tuần tính từ thứ Hai đến Chủ nhật, giống báo cáo thu chi.
/// </summary>
public enum ResidenceReportRange
{
    Ngay,
    Tuan,
    Thang
}

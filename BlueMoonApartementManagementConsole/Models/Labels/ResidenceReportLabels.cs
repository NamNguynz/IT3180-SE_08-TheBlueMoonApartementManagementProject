using BlueMoonApartementManagementConsole.Models.DTOs;

namespace BlueMoonApartementManagementConsole.Models;

/// <summary>Nhãn của báo cáo cư trú (PBI-025), dùng chung cho trang, file Excel và PDF.</summary>
public static class ResidenceReportLabels
{
    public static IReadOnlyList<(ResidenceReportRange Range, string Label)> Ranges { get; } =
    [
        (ResidenceReportRange.Ngay, "Ngày"),
        (ResidenceReportRange.Tuan, "Tuần"),
        (ResidenceReportRange.Thang, "Tháng"),
    ];

    /// <summary>
    /// Các dòng của bảng hiện trạng cư trú. Field trùng tên thuộc tính JSON của ResidenceSnapshot:
    /// trang sinh sẵn các dòng này, residence-report.js chỉ điền số theo data-field.
    /// </summary>
    public static IReadOnlyList<(string Field, string Label)> SnapshotFields { get; } =
    [
        ("households", "Số hộ đang cư trú"),
        ("thuongTru", "Nhân khẩu thường trú"),
        ("tamTru", "Nhân khẩu tạm trú"),
        ("tamVang", "Nhân khẩu tạm vắng"),
        ("total", "Tổng nhân khẩu (chưa chuyển đi)"),
    ];

    /// <summary>Bảng hiện trạng cho file Excel và PDF, cùng thứ tự và nhãn với trang.</summary>
    public static IReadOnlyList<(string Label, int Count)> SnapshotRows(ResidenceSnapshot snapshot) =>
        SnapshotFields.Select(f => (f.Label, f.Field switch
        {
            "households" => snapshot.Households,
            "thuongTru" => snapshot.ThuongTru,
            "tamTru" => snapshot.TamTru,
            "tamVang" => snapshot.TamVang,
            _ => snapshot.Total
        })).ToList();

    /// <summary>
    /// Ghi chú cuối báo cáo. Nhóm chưa có biểu mẫu của cơ quan chức năng (G5-16), nên báo cáo ghi rõ là bảng thống kê
    /// nội bộ, không tự nhận là biểu mẫu chính thức.
    /// </summary>
    public const string Note =
        "Bảng thống kê nội bộ của Ban quản trị, lập từ các lần ghi nhận biến động nhân khẩu trên hệ thống; " +
        "nhân khẩu nhập khi lập hồ sơ hộ không tính là biến động. Số CCCD chỉ ghi 4 số cuối. " +
        "Đây chưa phải biểu mẫu chính thức của cơ quan chức năng.";
}

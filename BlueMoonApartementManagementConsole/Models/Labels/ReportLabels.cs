using BlueMoonApartementManagementConsole.Models.DTOs;
using BlueMoonApartementManagementConsole.Models.Entities;

namespace BlueMoonApartementManagementConsole.Models;

/// <summary>Nhãn dùng chung cho ô lọc của 2 trang báo cáo và cho file Excel.</summary>
public static class ReportLabels
{
    public static IReadOnlyList<FeeType> FeeTypes { get; } =
        [FeeType.BatBuoc, FeeType.TuNguyen, FeeType.BaoTriRieng];

    public static IReadOnlyDictionary<string, string> FeeTypeLabels { get; } =
        new Dictionary<string, string>
        {
            [FeeType.BatBuoc.ToString()] = "Khoản bắt buộc",
            [FeeType.TuNguyen.ToString()] = "Khoản tự nguyện",
            [FeeType.BaoTriRieng.ToString()] = "Bảo trì riêng"
        };

    /// <summary>
    /// Loại khoản của ô lọc báo cáo công nợ: thêm Thu hộ (điện, nước, internet) vì mỗi kỳ thu hộ có công nợ riêng.
    /// Báo cáo thu chi vẫn dùng <see cref="FeeTypes"/>: tiền thu hộ không phải doanh thu (G6-8).
    /// </summary>
    public static IReadOnlyList<FeeType> DebtFeeTypes { get; } =
        [FeeType.BatBuoc, FeeType.TuNguyen, FeeType.BaoTriRieng, FeeType.ThuHo];

    public static IReadOnlyDictionary<string, string> DebtFeeTypeLabels { get; } =
        new Dictionary<string, string>(FeeTypeLabels)
        {
            [FeeType.ThuHo.ToString()] = "Thu hộ (điện, nước, internet)"
        };

    public static IReadOnlyList<(ReportPeriodKind Ky, string Label)> PeriodKinds { get; } =
        [
            (ReportPeriodKind.Tuan, "Tuần"),
            (ReportPeriodKind.Thang, "Tháng"),
            (ReportPeriodKind.Quy, "Quý"),
            (ReportPeriodKind.Nam, "Năm")
        ];
}

using BlueMoonApartementManagementConsole.Models.Entities;

namespace BlueMoonApartementManagementConsole.Models;

/// <summary>
/// Cách gọi kỳ thu theo loại (G6-14), dùng chung cho thông báo, nhật ký và nhãn. Kỳ phí chung cư giữ nguyên cách gọi cũ
/// ("kỳ thu tháng 12/2026"); kỳ thu hộ gọi là "kỳ thu hộ tháng 12/2026".
/// </summary>
public static class BillingPeriodLabels
{
    /// <summary>"kỳ thu tháng 12/2026" hoặc "kỳ thu hộ tháng 12/2026", dùng giữa câu.</summary>
    public static string Phrase(BillingPeriodKind kind, int year, int month) =>
        kind == BillingPeriodKind.ThuHo ? $"kỳ thu hộ tháng {month:00}/{year}" : $"kỳ thu tháng {month:00}/{year}";

    /// <summary>"tháng 12/2026" hoặc "thu hộ tháng 12/2026", dùng làm nhãn kỳ ở báo cáo.</summary>
    public static string MonthPhrase(BillingPeriodKind kind, int year, int month) =>
        kind == BillingPeriodKind.ThuHo ? $"thu hộ tháng {month:00}/{year}" : $"tháng {month:00}/{year}";

    /// <summary>Tên ngắn của kỳ: "Phí chung cư 12/2026" hoặc "Thu hộ 12/2026".</summary>
    public static string Name(BillingPeriodKind kind, int year, int month) =>
        kind == BillingPeriodKind.ThuHo ? $"Thu hộ {month:00}/{year}" : $"Phí chung cư {month:00}/{year}";

    /// <summary>Tháng tiêu thụ mà kỳ thu hộ tháng <paramref name="month"/> lấy chỉ số: tháng liền trước (G6-15).</summary>
    public static (int Year, int Month) ConsumptionMonthOf(int year, int month) =>
        month == 1 ? (year - 1, 12) : (year, month - 1);
}

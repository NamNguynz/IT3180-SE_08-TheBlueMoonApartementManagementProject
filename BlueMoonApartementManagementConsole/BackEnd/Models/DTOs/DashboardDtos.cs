namespace BlueMoonApartementManagementConsole.BackEnd.Models.DTOs;

/// <summary>Toàn bộ số liệu trang chủ cho BQT/Kế toán, trả trong một lần gọi API.</summary>
public sealed record DashboardResponse(
    int TotalApartments,
    int OccupiedApartments,
    int OccupancyRate,
    int ResidentCount,
    int HouseholdCount,
    decimal PlanAmount,
    decimal CollectedAmount,
    decimal RemainingAmount,
    int PlanRate,
    int PaidHouseholds,
    int TotalHouseholds,
    string ActivePeriodLabel,
    DashboardChartResponse Chart,
    IReadOnlyList<DashboardActivityResponse> RecentActivities);

/// <summary>Dữ liệu biểu đồ thu phí 6 tháng gần nhất (đơn vị triệu đồng).</summary>
public sealed record DashboardChartResponse(
    IReadOnlyList<string> Labels,
    IReadOnlyList<decimal> Paid,
    IReadOnlyList<decimal> Unpaid);

/// <summary>Một dòng "Hoạt động gần đây".</summary>
public sealed record DashboardActivityResponse(string Title, string Meta, string Icon);

/// <summary>Kỳ thu rút gọn để gộp theo tháng.</summary>
public sealed record BillingPeriodSummary(int Id, int Year, int Month);

/// <summary>Số tiền của một hộ trong một kỳ (phải thu hoặc đã nộp).</summary>
public sealed record HouseholdAmount(int HouseholdId, decimal Amount);

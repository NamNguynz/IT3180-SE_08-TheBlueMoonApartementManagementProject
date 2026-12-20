namespace BlueMoonApartementManagementConsole.Models.Entities;

/// <summary>
/// Nhà cung cấp điện, nước, internet mà Ban quản trị thu hộ (PBI-040, AC-012). Hệ thống không kết nối API của nhà cung cấp.
/// Đơn giá nằm ở khoản thu của module Billing (mỗi nhà cung cấp một khoản), không nằm ở đây.
/// </summary>
public class ServiceProviderEntity
{
    public int Id { get; set; }
    public string Name { get; set; } = string.Empty;
    public UtilityServiceType ServiceType { get; set; }
    public string? Phone { get; set; }

    /// <summary>Lưu bản mã (G6-7), không có cột băm vì không tìm kiếm hay kiểm trùng theo số tài khoản.</summary>
    public string? BankAccount { get; set; }

    /// <summary>Đơn vị tính của đơn giá và chỉ số: kWh, m³, gói... Khoản thu của nhà cung cấp dùng cùng đơn vị.</summary>
    public string Unit { get; set; } = string.Empty;

    public bool IsActive { get; set; } = true;
    public DateTimeOffset CreatedAt { get; set; }
}

/// <summary>
/// Chỉ số công tơ điện hoặc nước của một hộ trong một tháng tiêu thụ (PBI-040, AC-012). Kế toán nhập theo hóa đơn nhà cung cấp.
/// Khóa theo tháng tiêu thụ chứ không theo kỳ thu, vì kỳ thu chưa có lúc nhập; chỉ số tháng N vào kỳ thu hộ tháng N+1 (G6-15).
/// Không lưu số tiền: tiền do BillingPeriodService tính khi lập kỳ, để chỉ có một nguồn tính tiền.
/// </summary>
public class UtilityUsageEntity
{
    public int Id { get; set; }
    public int HouseholdId { get; set; }
    public HouseholdEntity Household { get; set; } = null!;
    public int ServiceProviderId { get; set; }
    public ServiceProviderEntity ServiceProvider { get; set; } = null!;

    /// <summary>Tháng tiêu thụ, không phải tháng thu.</summary>
    public int Year { get; set; }
    public int Month { get; set; }

    public decimal PreviousReading { get; set; }
    public decimal CurrentReading { get; set; }

    /// <summary>Lượng dùng trong tháng, là cơ sở tính của khoản thu theo chỉ số.</summary>
    public decimal Consumption => CurrentReading - PreviousReading;

    public DateTimeOffset RecordedAt { get; set; }
    public int RecordedById { get; set; }
    public AppUserEntity RecordedBy { get; set; } = null!;
}

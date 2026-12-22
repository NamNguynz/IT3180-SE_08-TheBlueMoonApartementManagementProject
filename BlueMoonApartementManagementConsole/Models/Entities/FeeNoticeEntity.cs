namespace BlueMoonApartementManagementConsole.Models.Entities;

/// <summary>
/// Giấy báo phí đã gửi lên cổng cư dân (PBI-021): mỗi hộ, mỗi kỳ thu chỉ một lần (index unique),
/// gắn với thông báo riêng cho hộ mà cư dân thấy ở mục "Thông báo mới".
/// Bản PDF không lưu: mỗi lần tải dựng lại từ số liệu kỳ thu nên luôn khớp với số đã nộp mới nhất.
/// </summary>
public class FeeNoticeEntity
{
    public int Id { get; set; }
    public int BillingPeriodId { get; set; }
    public BillingPeriodEntity BillingPeriod { get; set; } = null!;
    public int HouseholdId { get; set; }
    public HouseholdEntity Household { get; set; } = null!;
    public int NotificationId { get; set; }
    public NotificationEntity Notification { get; set; } = null!;
    public int SentById { get; set; }
    public AppUserEntity SentBy { get; set; } = null!;
    public DateTimeOffset SentAt { get; set; }
}

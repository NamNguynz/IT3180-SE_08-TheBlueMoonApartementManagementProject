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

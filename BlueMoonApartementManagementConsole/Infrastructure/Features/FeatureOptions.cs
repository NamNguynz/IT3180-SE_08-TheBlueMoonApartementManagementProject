namespace BlueMoonApartementManagementConsole.Infrastructure.Features;

/// <summary>
/// Cờ bật/tắt chức năng theo phiên bản phát hành (AC-013).
/// Mặc định bật; tắt bằng cấu hình mục "Features", ví dụ biến môi trường Features__ServicesV2=false (cần khởi động lại).
/// Đặt ngoài namespace Services để layout đọc được cờ khi ẩn menu (giao diện không được phụ thuộc Services).
/// </summary>
public sealed class FeatureOptions
{
    public const string Section = "Features";

    /// <summary>Quản lý dịch vụ v2.0: gửi xe, điện nước internet (PBI-039, PBI-040).</summary>
    public bool ServicesV2 { get; set; } = true;
}

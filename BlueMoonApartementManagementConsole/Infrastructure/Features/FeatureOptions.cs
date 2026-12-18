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

    /// <summary>
    /// Thanh toán QR qua ngân hàng demo (PBI-020). Nhóm chốt (G5): chỉ giả lập, chạy cả trên bản deploy,
    /// chỉ bật/tắt bằng cấu hình (Features__DemoBank=false), không chặn theo môi trường.
    /// Tắt thì cư dân không tạo được mã QR và trang ngân hàng demo trả 404; trang đối soát vẫn dùng được.
    /// </summary>
    public bool DemoBank { get; set; } = true;
}

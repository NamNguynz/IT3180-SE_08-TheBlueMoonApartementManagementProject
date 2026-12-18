using QRCoder;

namespace BlueMoonApartementManagementConsole.Services;

/// <summary>
/// Thông tin cố định của ngân hàng demo (PBI-020). Nhóm chốt chỉ giả lập: không giữ tiền thật, không cần tài khoản thật.
/// Quét QR mở trang ngân hàng demo trên cùng tên miền với cổng cư dân.
/// </summary>
public static class DemoBank
{
    public const string Gateway = "Demo";
    public const string BankName = "Ngân hàng demo BlueMoon";
    public const string AccountNumber = "000123456789";
    public const string AccountName = "BAN QUAN TRI CHUNG CU BLUEMOON";

    /// <summary>Thời hạn của một mã thanh toán.</summary>
    public static readonly TimeSpan IntentLifetime = TimeSpan.FromMinutes(15);

    /// <summary>Giới hạn số giao dịch demo cho một mã, để trang ẩn danh không bị dùng để tạo dữ liệu vô hạn.</summary>
    public const int MaxTransfersPerIntent = 10;

    /// <summary>Đường dẫn trang ngân hàng demo của một mã thanh toán.</summary>
    public static string PagePath(string reference) => $"/ngan-hang-demo/{reference}";

    /// <summary>Tiền tố mã giao dịch ngân hàng của các giao dịch demo thuộc một mã, để đếm và gửi lại được.</summary>
    public static string ExternalIdPrefix(int intentId) => $"DEMO-{intentId}-";

    /// <summary>Ảnh QR (SVG) chứa <paramref name="text"/>, mức sửa lỗi M, có viền trắng để máy quét dễ đọc.</summary>
    public static string QrSvg(string text)
    {
        using var generator = new QRCodeGenerator();
        using var data = generator.CreateQrCode(text, QRCodeGenerator.ECCLevel.M);
        return new SvgQRCode(data).GetGraphic(8, "#000000", "#ffffff", true, SvgQRCode.SizingMode.ViewBoxAttribute);
    }
}

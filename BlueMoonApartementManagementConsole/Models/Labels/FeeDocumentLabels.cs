namespace BlueMoonApartementManagementConsole.Models;

/// <summary>
/// Chữ dùng trên giấy báo phí và biên nhận (PBI-021). Nhãn cơ sở tính và ghi chú đơn giá giống cổng cư dân
/// (resident-portal.js) để số liệu trên PDF đọc giống trên trang.
/// </summary>
public static class FeeDocumentLabels
{
    public static IReadOnlyList<(CalculationBasis Basis, string Label)> Bases { get; } =
    [
        (CalculationBasis.DienTich, "Diện tích"),
        (CalculationBasis.NhanKhau, "Nhân khẩu"),
        (CalculationBasis.Ho, "Theo hộ"),
        (CalculationBasis.CoDinh, "Cố định"),
        (CalculationBasis.PhuongTien, "Phương tiện"),
        (CalculationBasis.ChiSo, "Chỉ số"),
    ];

    public static string Basis(CalculationBasis? basis) =>
        basis is { } value ? Bases.First(x => x.Basis == value).Label : "—";

    /// <summary>Đơn giá bình quân của bậc thang và giá riêng của căn khác giá chung nên ghi rõ.</summary>
    public static string RateNote(RateSource source) => source switch
    {
        RateSource.BacThang => " (bình quân các bậc)",
        RateSource.GiaRieng => " (giá riêng của căn)",
        _ => string.Empty
    };

    /// <summary>
    /// AC-026: chưa có mẫu hóa đơn điện tử nên mọi chứng từ ghi rõ là chứng từ nội bộ,
    /// không để người đọc hiểu nhầm là hóa đơn đúng chuẩn.
    /// </summary>
    public const string Disclaimer =
        "Chứng từ nội bộ do hệ thống BlueMoon lập từ số liệu kỳ thu. Không phải hóa đơn giá trị gia tăng hay hóa đơn điện tử.";

    /// <summary>AC-026: Kế toán chọn xuất hóa đơn điện tử khi chưa có mẫu thì hệ thống không tạo chứng từ nào.</summary>
    public const string EInvoiceUnavailable =
        "Chưa có mẫu hóa đơn điện tử và đơn vị cung cấp chữ ký số được xác nhận, nên hệ thống không xuất hóa đơn điện tử. " +
        "Có thể xuất giấy báo phí hoặc biên nhận (chứng từ nội bộ).";

    /// <summary>
    /// "Người ghi nhận" trên biên nhận của lần nộp hệ thống tự ghi khi khớp chuyển khoản theo mã QR (PBI-020).
    /// Lần nộp đó lưu người tạo mã (chính cư dân), không phải người thu tiền, nên không in tên tài khoản.
    /// </summary>
    public const string AutoMatchedRecorder = "Hệ thống (tự khớp chuyển khoản)";
}

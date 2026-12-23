using System.Text;
using BlueMoonApartementManagementConsole.Models;
using BlueMoonApartementManagementConsole.Services;

namespace BlueMoonApartementManagementConsole.Tests.Services;

/// <summary>
/// Giấy báo phí và biên nhận PDF (PBI-021): cách viết số tiền, ngày, tên file, nhãn, và PDF dựng được với chữ tiếng Việt.
/// Số liệu trên chứng từ kiểm ở FeeDocumentApiTests (dựng từ kỳ thu thật).
/// </summary>
[Trait("PBI", "PBI-021")]
public class FeeDocumentPdfTests
{
    private static readonly DocumentPeriod Period = new(BillingPeriodKind.PhiChungCu, 2026, 12,
        new DateOnly(2026, 12, 1), new DateOnly(2026, 12, 31));

    private static readonly DocumentHousehold Household = new(7, "HK-0501", "Đỗ Thị Ưng Ánh", "A-501", "Tòa Bluemoon A");

    [Fact]
    public void Format_UsesVietnameseSeparators_AndVietnamTime()
    {
        Assert.Equal("507.500 đ", FeeDocumentFormat.Money(507_500m));
        Assert.Equal("0 đ", FeeDocumentFormat.Money(0m));
        Assert.Equal("72,5", FeeDocumentFormat.Number(72.5m));
        Assert.Equal("1.250", FeeDocumentFormat.Number(1_250m));
        Assert.Equal("31/12/2026", FeeDocumentFormat.Date(new DateOnly(2026, 12, 31)));
        // 18:30 giờ UTC ngày 31/12 là 01:30 sáng 01/01 giờ Việt Nam
        var utc = new DateTimeOffset(2026, 12, 31, 18, 30, 0, TimeSpan.Zero);
        Assert.Equal("01/01/2027", FeeDocumentFormat.Date(utc));
        Assert.Equal("01:30 01/01/2027", FeeDocumentFormat.DateAndTime(utc));
    }

    [Fact]
    public void FileNames_AreAsciiOnly_AndNameThePeriodKind()
    {
        Assert.Equal("giay-bao-phi-phi-chung-cu-2026-12-A-501.pdf", FeeDocumentFileNames.Notice(Period, "A-501"));
        Assert.Equal("giay-bao-phi-thu-ho-2026-03-B12-07.pdf",
            FeeDocumentFileNames.Notice(Period with { Kind = BillingPeriodKind.ThuHo, Month = 3 }, "B12 / 07"));
        Assert.Equal("giay-bao-phi-phi-chung-cu-2026-12-tat-ca-cac-ho.pdf", FeeDocumentFileNames.AllNotices(Period));
        Assert.Equal("bien-nhan-BN-000042.pdf", FeeDocumentFileNames.Receipt("BN-000042"));
        Assert.Matches("^[A-Za-z0-9.-]+$", FeeDocumentFileNames.Notice(Period, "Tòa Ánh/Đông"));
    }

    [Fact]
    public void Labels_CoverEveryCalculationBasis_AndExplainNonStandardRates()
    {
        foreach (var basis in Enum.GetValues<CalculationBasis>())
            Assert.False(string.IsNullOrWhiteSpace(FeeDocumentLabels.Basis(basis)), $"Thiếu nhãn cơ sở tính {basis}");
        Assert.Equal("—", FeeDocumentLabels.Basis(null));

        Assert.Equal(" (bình quân các bậc)", FeeDocumentLabels.RateNote(RateSource.BacThang));
        Assert.Equal(" (giá riêng của căn)", FeeDocumentLabels.RateNote(RateSource.GiaRieng));
        Assert.Equal(string.Empty, FeeDocumentLabels.RateNote(RateSource.Chung));
        Assert.Equal(string.Empty, FeeDocumentLabels.RateNote(RateSource.TheoLoai));
    }

    [Fact]
    public void Documents_SayTheyAreNotElectronicInvoices()
    {
        // AC-026: chưa có mẫu hóa đơn điện tử nên chứng từ phải ghi rõ không phải hóa đơn
        Assert.Contains("Không phải hóa đơn giá trị gia tăng hay hóa đơn điện tử", FeeDocumentLabels.Disclaimer);
        Assert.Contains("không xuất hóa đơn điện tử", FeeDocumentLabels.EInvoiceUnavailable);
    }

    [Fact]
    public void Pdfs_AreBuilt_WithEveryVietnameseCharacterAvailableInTheFont()
    {
        // Thiếu ký tự trong font thì QuestPDF báo lỗi thay vì in ô trống
        QuestPDF.Settings.ThrowOnMissingTextGlyphs = true;
        var issuedAt = new DateTimeOffset(2026, 12, 5, 2, 0, 0, TimeSpan.Zero);
        FeeNoticeLine[] lines =
        [
            new("PHI_QL", "Phí quản lý chung cư", CalculationBasis.DienTich, 72.5m, 7_000m, RateSource.Chung, 507_500m),
            new("DIEN", "Tiền điện", CalculationBasis.ChiSo, 120m, 2_375m, RateSource.BacThang, 285_000m),
            new("DONG_GOP", "Ủng hộ quỹ khuyến học", null, 1m, 50_000m, RateSource.GiaRieng, 50_000m)
        ];
        var notice = new FeeNoticeDocument(Period, Household, lines, 842_500m, 300_000m, 542_500m, issuedAt);
        var paidNotice = notice with { AmountPaid = 842_500m, Remaining = 0m };

        AssertIsPdf(FeeDocumentPdf.Notices([notice]));
        AssertIsPdf(FeeDocumentPdf.Notices([notice, paidNotice]));

        var receipt = new PaymentReceiptDocument("BN-000042", Period, Household, 300_000m, issuedAt,
            PaymentMethod.ChuyenKhoan, "Thanh toan can ho A-501 ky 12/2026 BM7K3QZ9PA", "Đỗ Thị Ưng Ánh", null,
            "ketoan01", issuedAt, 842_500m, 300_000m, 542_500m, issuedAt);
        AssertIsPdf(FeeDocumentPdf.Receipt(receipt));
    }

    private static void AssertIsPdf(byte[] bytes)
    {
        Assert.True(bytes.Length > 1_000, "File PDF quá nhỏ, có thể trang trắng");
        Assert.Equal("%PDF-", Encoding.ASCII.GetString(bytes, 0, 5));
    }
}

using BlueMoonApartementManagementConsole.Models;
using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;

namespace BlueMoonApartementManagementConsole.Services;

/// <summary>
/// Vẽ giấy báo phí và biên nhận ra PDF khổ A4 bằng QuestPDF (mẫu tự thiết kế, G5). Chỉ trình bày,
/// số liệu đã tính sẵn ở FeeDocumentService. Mọi trang ghi rõ đây là chứng từ nội bộ, không phải hóa đơn (AC-026).
/// </summary>
public static class FeeDocumentPdf
{
    private const string Issuer = "BAN QUẢN TRỊ CHUNG CƯ BLUEMOON";

    static FeeDocumentPdf()
    {
        // Giấy phép Community: miễn phí cho đồ án và tổ chức doanh thu dưới 1 triệu USD
        QuestPDF.Settings.License = LicenseType.Community;
        // Chỉ dùng font Lato có sẵn trong QuestPDF (đủ dấu tiếng Việt): máy Mac và Docker trên Render ra cùng một bản
        QuestPDF.Settings.UseSystemFonts = false;
    }

    /// <summary>Một hoặc nhiều giấy báo (mỗi hộ bắt đầu ở trang mới) trong cùng một file.</summary>
    public static byte[] Notices(IReadOnlyList<FeeNoticeDocument> notices) =>
        Document.Create(document =>
        {
            foreach (var notice in notices)
                document.Page(page => NoticePage(page, notice));
        }).GeneratePdf();

    public static byte[] Receipt(PaymentReceiptDocument receipt) =>
        Document.Create(document => document.Page(page => ReceiptPage(page, receipt))).GeneratePdf();

    // ---- Giấy báo phí ----

    private static void NoticePage(PageDescriptor page, FeeNoticeDocument notice)
    {
        SetUpPage(page, notice.IssuedAt);
        page.Content().Column(column =>
        {
            column.Spacing(10);
            column.Item().Element(c => Title(c, "GIẤY BÁO PHÍ",
                $"Kỳ thu: {BillingPeriodLabels.Name(notice.Period.Kind, notice.Period.Year, notice.Period.Month)}"));

            column.Item().Element(c => InfoRows(c,
            [
                ("Kính gửi", $"Hộ {notice.Household.HouseholdNumber} – Chủ hộ {notice.Household.HeadName}"),
                ("Căn hộ", ApartmentText(notice.Household)),
                ("Ngày tính phí", FeeDocumentFormat.Date(notice.Period.ChargeDate)),
                ("Hạn nộp", FeeDocumentFormat.Date(notice.Period.DueDate))
            ]));

            column.Item().Element(c => LinesTable(c, notice.Lines));

            column.Item().AlignRight().Width(260).Element(c => InfoRows(c,
            [
                ("Tổng phải nộp", FeeDocumentFormat.Money(notice.AmountDue)),
                ("Đã nộp", FeeDocumentFormat.Money(notice.AmountPaid)),
                ("Còn phải nộp", FeeDocumentFormat.Money(notice.Remaining))
            ], boldLast: true));

            column.Item().Text(notice.Remaining > 0
                ? "Đề nghị hộ gia đình nộp trước hạn tại văn phòng Ban quản trị, hoặc thanh toán bằng mã QR ở trang " +
                  "Hộ của tôi (thẻ Khoản cần đóng). Số đã nộp tính tới thời điểm lập giấy báo."
                : "Hộ gia đình đã nộp đủ kỳ thu này. Xin cảm ơn.");
        });
    }

    private static void LinesTable(IContainer container, IReadOnlyList<FeeNoticeLine> lines) =>
        container.Table(table =>
        {
            table.ColumnsDefinition(columns =>
            {
                columns.ConstantColumn(28);
                columns.RelativeColumn(2.2f);
                columns.RelativeColumn(1.3f);
                columns.RelativeColumn(1f);
                columns.RelativeColumn(1.8f);
                columns.RelativeColumn(1.4f);
            });

            table.Header(header =>
            {
                foreach (var title in new[] { "STT", "Khoản thu", "Cơ sở tính", "Số lượng", "Đơn giá", "Thành tiền" })
                    header.Cell().Element(HeaderCell).Text(title).Bold();
            });

            var index = 1;
            foreach (var line in lines)
            {
                table.Cell().Element(BodyCell).Text(index++.ToString());
                table.Cell().Element(BodyCell).Text($"{line.Code} – {line.Name}");
                table.Cell().Element(BodyCell).Text(FeeDocumentLabels.Basis(line.Basis));
                table.Cell().Element(BodyCell).AlignRight().Text(FeeDocumentFormat.Number(line.Quantity));
                table.Cell().Element(BodyCell).AlignRight()
                    .Text(FeeDocumentFormat.Money(line.Rate) + FeeDocumentLabels.RateNote(line.RateSource));
                table.Cell().Element(BodyCell).AlignRight().Text(FeeDocumentFormat.Money(line.Amount));
            }
        });

    // ---- Biên nhận ----

    private static void ReceiptPage(PageDescriptor page, PaymentReceiptDocument receipt)
    {
        SetUpPage(page, receipt.IssuedAt);
        page.Content().Column(column =>
        {
            column.Spacing(10);
            column.Item().Element(c => Title(c, "BIÊN NHẬN THU TIỀN", $"Số: {receipt.ReceiptNumber}"));

            column.Item().Element(c => InfoRows(c,
            [
                ("Hộ", $"Hộ {receipt.Household.HouseholdNumber} – Chủ hộ {receipt.Household.HeadName}"),
                ("Căn hộ", ApartmentText(receipt.Household)),
                ("Kỳ thu", BillingPeriodLabels.Name(receipt.Period.Kind, receipt.Period.Year, receipt.Period.Month)),
                ("Số tiền", FeeDocumentFormat.Money(receipt.Amount)),
                ("Phương thức", PaymentLabels.Label(receipt.Method)),
                ("Ngày nộp", FeeDocumentFormat.Date(receipt.PaidAt)),
                ("Mã giao dịch / nội dung", Dash(receipt.Reference)),
                ("Người nộp", Dash(receipt.PayerName)),
                ("Ghi chú", Dash(receipt.Note)),
                ("Người ghi nhận", receipt.RecordedBy),
                ("Ghi nhận lúc", FeeDocumentFormat.DateAndTime(receipt.RecordedAt))
            ]));

            column.Item().PaddingTop(6).Text("Tình hình kỳ thu tính tới hết lần nộp này").Bold();
            column.Item().AlignRight().Width(260).Element(c => InfoRows(c,
            [
                ("Phải nộp", FeeDocumentFormat.Money(receipt.AmountDue)),
                ("Đã nộp (lũy kế)", FeeDocumentFormat.Money(receipt.PaidToDate)),
                ("Còn phải nộp", FeeDocumentFormat.Money(receipt.RemainingAfter))
            ], boldLast: true));
        });
    }

    // ---- Phần dùng chung ----

    private static void SetUpPage(PageDescriptor page, DateTimeOffset issuedAt)
    {
        page.Size(PageSizes.A4);
        page.Margin(1.6f, Unit.Centimetre);
        page.DefaultTextStyle(style => style.FontSize(10.5f));

        page.Header().PaddingBottom(8).BorderBottom(1).BorderColor(Colors.Grey.Lighten1).Row(row =>
        {
            row.RelativeItem().Text(Issuer).Bold();
            row.AutoItem().AlignRight().Text($"Lập lúc {FeeDocumentFormat.DateAndTime(issuedAt)}").FontColor(Colors.Grey.Darken2);
        });

        page.Footer().PaddingTop(6).BorderTop(1).BorderColor(Colors.Grey.Lighten1)
            .Text(FeeDocumentLabels.Disclaimer).FontSize(8.5f).Italic().FontColor(Colors.Grey.Darken2);
    }

    private static void Title(IContainer container, string title, string subtitle) =>
        container.PaddingVertical(6).Column(column =>
        {
            column.Item().AlignCenter().Text(title).FontSize(18).Bold();
            column.Item().AlignCenter().Text(subtitle).FontSize(11);
        });

    private static void InfoRows(IContainer container, IReadOnlyList<(string Label, string Value)> rows, bool boldLast = false) =>
        container.Table(table =>
        {
            table.ColumnsDefinition(columns =>
            {
                columns.RelativeColumn(1f);
                columns.RelativeColumn(2.2f);
            });
            for (var i = 0; i < rows.Count; i++)
            {
                var bold = boldLast && i == rows.Count - 1;
                var label = table.Cell().PaddingVertical(2).Text(rows[i].Label + ":").FontColor(Colors.Grey.Darken2);
                var value = table.Cell().PaddingVertical(2).Text(rows[i].Value);
                if (bold)
                {
                    label.Bold();
                    value.Bold();
                }
            }
        });

    private static IContainer HeaderCell(IContainer container) =>
        container.Background(Colors.Grey.Lighten3).BorderBottom(1).BorderColor(Colors.Grey.Darken1)
            .PaddingVertical(4).PaddingHorizontal(4);

    private static IContainer BodyCell(IContainer container) =>
        container.BorderBottom(0.5f).BorderColor(Colors.Grey.Lighten2).PaddingVertical(4).PaddingHorizontal(4);

    private static string ApartmentText(DocumentHousehold household) =>
        string.IsNullOrEmpty(household.Building)
            ? household.ApartmentCode
            : $"{household.ApartmentCode} – {household.Building}";

    private static string Dash(string? value) => string.IsNullOrWhiteSpace(value) ? "—" : value;
}

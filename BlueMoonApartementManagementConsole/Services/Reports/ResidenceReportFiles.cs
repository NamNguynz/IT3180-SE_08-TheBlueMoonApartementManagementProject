using BlueMoonApartementManagementConsole.Models;
using BlueMoonApartementManagementConsole.Models.DTOs;
using ClosedXML.Excel;
using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;

namespace BlueMoonApartementManagementConsole.Services;

/// <summary>Cột của danh sách biến động, dùng chung cho Excel và PDF.</summary>
internal static class ResidenceReportColumns
{
    public static readonly string[] Headers =
    [
        "STT", "Ngày hiệu lực", "Loại biến động", "Họ và tên", "Ngày sinh", "Giới tính", "Số CCCD",
        "Căn hộ", "Số hộ khẩu", "Nơi đi/đến", "Đến ngày"
    ];

    public const string Title = "BÁO CÁO TÌNH HÌNH CƯ TRÚ";
    public const string Issuer = "BAN QUẢN TRỊ CHUNG CƯ BLUEMOON";
    public const string ChangesHeading = "I. Biến động trong kỳ";
    public const string SnapshotHeading = "II. Hiện trạng cư trú tại lúc lập báo cáo";
    public const string ListHeading = "III. Danh sách biến động";
    public const string EmptyList = "Không có biến động nào trong kỳ.";

    public static string Period(ResidenceReportResponse report) =>
        $"{report.RangeLabel} (từ {ResidenceReportRanges.Date(report.From)} đến {ResidenceReportRanges.Date(report.To)})";
}

/// <summary>
/// File Excel của báo cáo cư trú: sheet "Thong ke" (hai bảng số liệu) và sheet "Danh sach bien dong".
/// Chỉ trình bày, số liệu đã có sẵn trong ResidenceReportResponse.
/// </summary>
public static class ResidenceReportExcel
{
    public static byte[] Build(ResidenceReportResponse report)
    {
        using var workbook = new XLWorkbook();
        WriteSummary(workbook.Worksheets.Add("Thong ke"), report);
        WriteChanges(workbook.Worksheets.Add("Danh sach bien dong"), report);

        using var stream = new MemoryStream();
        workbook.SaveAs(stream);
        return stream.ToArray();
    }

    private static void WriteSummary(IXLWorksheet sheet, ResidenceReportResponse report)
    {
        sheet.Cell(1, 1).Value = ResidenceReportColumns.Title;
        sheet.Cell(1, 1).Style.Font.Bold = true;
        sheet.Cell(1, 1).Style.Font.FontSize = 14;
        sheet.Cell(2, 1).Value = "Kỳ báo cáo: " + ResidenceReportColumns.Period(report);
        sheet.Cell(3, 1).Value = "Lập lúc: " + ResidenceReportRanges.DateAndTime(report.GeneratedAt);

        var changes = report.ChangeCounts.Select(c => (c.Label, c.Count)).ToList();
        var line = WriteTable(sheet, 5, ResidenceReportColumns.ChangesHeading, "Loại biến động", "Số lượt",
            changes, ("Tổng cộng", report.TotalChanges));
        line = WriteTable(sheet, line + 1, ResidenceReportColumns.SnapshotHeading, "Chỉ tiêu", "Số lượng",
            ResidenceReportLabels.SnapshotRows(report.Snapshot), total: null);

        var note = sheet.Range(line + 1, 1, line + 1, 2).Merge();
        note.Value = ResidenceReportLabels.Note;
        note.Style.Alignment.WrapText = true;
        note.Style.Font.Italic = true;
        sheet.Row(line + 1).Height = 60;

        sheet.Column(1).Width = 46;
        sheet.Column(2).Width = 14;
    }

    /// <summary>Ghi tiêu đề, dòng đầu bảng, các dòng số liệu và dòng tổng (nếu có); trả về dòng kế tiếp còn trống.</summary>
    private static int WriteTable(
        IXLWorksheet sheet, int line, string heading, string labelHeader, string countHeader,
        IReadOnlyList<(string Label, int Count)> rows, (string Label, int Count)? total)
    {
        sheet.Cell(line, 1).Value = heading;
        sheet.Cell(line, 1).Style.Font.Bold = true;
        line++;

        sheet.Cell(line, 1).Value = labelHeader;
        sheet.Cell(line, 2).Value = countHeader;
        var header = sheet.Range(line, 1, line, 2);
        header.Style.Font.Bold = true;
        header.Style.Fill.BackgroundColor = XLColor.FromHtml("#EAF1FC");
        line++;

        foreach (var (label, count) in rows)
        {
            sheet.Cell(line, 1).Value = label;
            sheet.Cell(line, 2).Value = count;
            line++;
        }
        if (total is { } sum)
        {
            sheet.Cell(line, 1).Value = sum.Label;
            sheet.Cell(line, 2).Value = sum.Count;
            sheet.Range(line, 1, line, 2).Style.Font.Bold = true;
            line++;
        }
        return line;
    }

    private static void WriteChanges(IXLWorksheet sheet, ResidenceReportResponse report)
    {
        var headers = ResidenceReportColumns.Headers;
        for (var column = 0; column < headers.Length; column++)
            sheet.Cell(1, column + 1).Value = headers[column];

        var header = sheet.Range(1, 1, 1, headers.Length);
        header.Style.Font.Bold = true;
        header.Style.Fill.BackgroundColor = XLColor.FromHtml("#EAF1FC");

        if (report.Changes.Count == 0)
            sheet.Cell(2, 1).Value = ResidenceReportColumns.EmptyList;

        for (var index = 0; index < report.Changes.Count; index++)
        {
            var row = report.Changes[index];
            var line = index + 2;
            sheet.Cell(line, 1).Value = index + 1;
            SetDate(sheet.Cell(line, 2), row.FromDate);
            sheet.Cell(line, 3).Value = row.TypeLabel;
            sheet.Cell(line, 4).Value = row.FullName;
            SetDate(sheet.Cell(line, 5), row.DateOfBirth);
            sheet.Cell(line, 6).Value = row.Gender;
            sheet.Cell(line, 7).Value = row.IdentityNumber;
            sheet.Cell(line, 8).Value = row.ApartmentCode;
            sheet.Cell(line, 9).Value = row.HouseholdNumber;
            sheet.Cell(line, 10).Value = row.Place ?? string.Empty;
            if (row.ToDate is { } toDate)
                SetDate(sheet.Cell(line, 11), toDate);
        }

        sheet.Columns().AdjustToContents();
        sheet.SheetView.FreezeRows(1);
    }

    private static void SetDate(IXLCell cell, DateOnly value)
    {
        cell.Value = value.ToDateTime(TimeOnly.MinValue);
        cell.Style.DateFormat.Format = "dd/MM/yyyy";
    }
}

/// <summary>
/// File PDF khổ A4 ngang của báo cáo cư trú (QuestPDF, cùng cài đặt với FeeDocumentPdf của PBI-021).
/// Chỉ trình bày, số liệu đã có sẵn trong ResidenceReportResponse.
/// </summary>
public static class ResidenceReportPdf
{
    static ResidenceReportPdf()
    {
        // Giống FeeDocumentPdf: giấy phép Community, chỉ dùng font Lato có sẵn trong QuestPDF (đủ dấu tiếng Việt)
        QuestPDF.Settings.License = LicenseType.Community;
        QuestPDF.Settings.UseSystemFonts = false;
    }

    public static byte[] Build(ResidenceReportResponse report) =>
        Document.Create(document => document.Page(page =>
        {
            page.Size(PageSizes.A4.Landscape());
            page.Margin(1.4f, Unit.Centimetre);
            page.DefaultTextStyle(style => style.FontSize(10));

            page.Header().PaddingBottom(6).BorderBottom(1).BorderColor(Colors.Grey.Lighten1).Row(row =>
            {
                row.RelativeItem().Text(ResidenceReportColumns.Issuer).Bold();
                row.AutoItem().AlignRight()
                    .Text("Lập lúc " + ResidenceReportRanges.DateAndTime(report.GeneratedAt)).FontColor(Colors.Grey.Darken2);
            });

            page.Content().Column(column =>
            {
                column.Spacing(10);
                column.Item().PaddingVertical(4).Column(title =>
                {
                    title.Item().AlignCenter().Text(ResidenceReportColumns.Title).FontSize(16).Bold();
                    title.Item().AlignCenter().Text("Kỳ báo cáo: " + ResidenceReportColumns.Period(report)).FontSize(11);
                });

                column.Item().Row(row =>
                {
                    row.Spacing(24);
                    row.RelativeItem().Element(c => CountTable(c, ResidenceReportColumns.ChangesHeading, "Loại biến động", "Số lượt",
                        report.ChangeCounts.Select(x => (x.Label, x.Count)).ToList(), ("Tổng cộng", report.TotalChanges)));
                    row.RelativeItem().Element(c => CountTable(c, ResidenceReportColumns.SnapshotHeading, "Chỉ tiêu", "Số lượng",
                        ResidenceReportLabels.SnapshotRows(report.Snapshot), total: null));
                });

                column.Item().PaddingTop(4).Text(ResidenceReportColumns.ListHeading).Bold();
                if (report.Changes.Count == 0)
                    column.Item().Text(ResidenceReportColumns.EmptyList).Italic();
                else
                    column.Item().Element(c => ChangesTable(c, report.Changes));
            });

            page.Footer().PaddingTop(6).BorderTop(1).BorderColor(Colors.Grey.Lighten1).Row(row =>
            {
                row.RelativeItem().Text(ResidenceReportLabels.Note).FontSize(8).Italic().FontColor(Colors.Grey.Darken2);
                row.ConstantItem(70).AlignRight().Text(text =>
                {
                    text.DefaultTextStyle(style => style.FontSize(8).FontColor(Colors.Grey.Darken2));
                    text.Span("Trang ");
                    text.CurrentPageNumber();
                    text.Span("/");
                    text.TotalPages();
                });
            });
        })).GeneratePdf();

    private static void CountTable(
        IContainer container, string heading, string labelHeader, string countHeader,
        IReadOnlyList<(string Label, int Count)> rows, (string Label, int Count)? total) =>
        container.Column(column =>
        {
            column.Item().PaddingBottom(4).Text(heading).Bold();
            column.Item().Table(table =>
            {
                table.ColumnsDefinition(columns =>
                {
                    columns.RelativeColumn(3);
                    columns.RelativeColumn(1);
                });
                table.Header(header =>
                {
                    header.Cell().Element(HeaderCell).Text(labelHeader).Bold();
                    header.Cell().Element(HeaderCell).AlignRight().Text(countHeader).Bold();
                });
                foreach (var (label, count) in rows)
                {
                    table.Cell().Element(BodyCell).Text(label);
                    table.Cell().Element(BodyCell).AlignRight().Text(count.ToString());
                }
                if (total is { } sum)
                {
                    table.Cell().Element(BodyCell).Text(sum.Label).Bold();
                    table.Cell().Element(BodyCell).AlignRight().Text(sum.Count.ToString()).Bold();
                }
            });
        });

    private static void ChangesTable(IContainer container, IReadOnlyList<ResidenceChangeRow> changes) =>
        container.Table(table =>
        {
            table.ColumnsDefinition(columns =>
            {
                columns.ConstantColumn(26);     // STT
                columns.RelativeColumn(1.1f);   // Ngày hiệu lực
                columns.RelativeColumn(1.6f);   // Loại biến động
                columns.RelativeColumn(2f);     // Họ và tên
                columns.RelativeColumn(1.1f);   // Ngày sinh
                columns.RelativeColumn(0.8f);   // Giới tính
                columns.RelativeColumn(1.3f);   // Số CCCD
                columns.RelativeColumn(1f);     // Căn hộ
                columns.RelativeColumn(1.1f);   // Số hộ khẩu
                columns.RelativeColumn(2.2f);   // Nơi đi/đến
                columns.RelativeColumn(1.1f);   // Đến ngày
            });

            table.Header(header =>
            {
                foreach (var title in ResidenceReportColumns.Headers)
                    header.Cell().Element(HeaderCell).Text(title).Bold().FontSize(9);
            });

            var index = 1;
            foreach (var row in changes)
            {
                Body(table, index++.ToString());
                Body(table, ResidenceReportRanges.Date(row.FromDate));
                Body(table, row.TypeLabel);
                Body(table, row.FullName);
                Body(table, ResidenceReportRanges.Date(row.DateOfBirth));
                Body(table, row.Gender);
                Body(table, string.IsNullOrEmpty(row.IdentityNumber) ? "—" : row.IdentityNumber);
                Body(table, row.ApartmentCode);
                Body(table, row.HouseholdNumber);
                Body(table, string.IsNullOrWhiteSpace(row.Place) ? "—" : row.Place);
                Body(table, row.ToDate is { } toDate ? ResidenceReportRanges.Date(toDate) : "—");
            }
        });

    private static void Body(TableDescriptor table, string text) =>
        table.Cell().Element(BodyCell).Text(text).FontSize(9);

    private static IContainer HeaderCell(IContainer container) =>
        container.Background(Colors.Grey.Lighten3).BorderBottom(1).BorderColor(Colors.Grey.Darken1)
            .PaddingVertical(4).PaddingHorizontal(3);

    private static IContainer BodyCell(IContainer container) =>
        container.BorderBottom(0.5f).BorderColor(Colors.Grey.Lighten2).PaddingVertical(3).PaddingHorizontal(3);
}

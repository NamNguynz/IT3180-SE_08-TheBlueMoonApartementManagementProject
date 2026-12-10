using BlueMoonApartementManagementConsole.Models.DTOs;
using BlueMoonApartementManagementConsole.Repositories;
using ClosedXML.Excel;

namespace BlueMoonApartementManagementConsole.Services;

public sealed class ResidentListService(IResidentListRepository repo, IAuditService audit) : IResidentListService
{
    private static readonly TimeSpan VietnamOffset = TimeSpan.FromHours(7);

    public Task<PagedResult<ResidentListRow>> QueryAsync(
        ResidentListQuery query, CancellationToken ct = default) =>
        repo.QueryAsync(query with
        {
            Page = Math.Max(1, query.Page),
            PageSize = ListPageSize.Normalize(query.PageSize)
        }, ct);

    /// <summary>PBI-008: xuất toàn bộ nhân khẩu khớp bộ lọc (không phân trang) ra Excel.</summary>
    public async Task<byte[]> ExportAsync(
        int actorId, string actorName, ResidentListQuery query, CancellationToken ct = default)
    {
        var rows = await repo.QueryAllAsync(query, ct);

        using var workbook = new XLWorkbook();
        var sheet = workbook.Worksheets.Add("Nhan khau");

        string[] headers =
        [
            "STT", "Họ tên", "Ngày sinh", "Giới tính", "Nơi sinh", "Nguyên quán",
            "Dân tộc", "Tôn giáo", "Nơi làm việc", "Số CCCD"
        ];
        for (var column = 0; column < headers.Length; column++)
            sheet.Cell(1, column + 1).Value = headers[column];

        var header = sheet.Range(1, 1, 1, headers.Length);
        header.Style.Font.Bold = true;
        header.Style.Fill.BackgroundColor = XLColor.FromHtml("#EAF1FC");

        for (var index = 0; index < rows.Count; index++)
        {
            var row = rows[index];
            var line = index + 2;
            sheet.Cell(line, 1).Value = index + 1;
            sheet.Cell(line, 2).Value = row.FullName;
            var birth = sheet.Cell(line, 3);
            birth.Value = row.DateOfBirth.ToOffset(VietnamOffset).DateTime.Date;
            birth.Style.DateFormat.Format = "dd/MM/yyyy";
            sheet.Cell(line, 4).Value = row.Gender;
            sheet.Cell(line, 5).Value = row.PlaceOfBirth ?? string.Empty;
            sheet.Cell(line, 6).Value = row.Hometown ?? string.Empty;
            sheet.Cell(line, 7).Value = row.Ethnicity ?? string.Empty;
            sheet.Cell(line, 8).Value = row.Religion ?? string.Empty;
            sheet.Cell(line, 9).Value = row.Workplace ?? string.Empty;
            sheet.Cell(line, 10).Value = row.IdentityNumber ?? string.Empty;
        }

        sheet.Columns().AdjustToContents();
        sheet.SheetView.FreezeRows(1);

        using var stream = new MemoryStream();
        workbook.SaveAs(stream);

        // Dữ liệu cá nhân: mọi lần xuất đều ghi nhật ký.
        await audit.LogAsync(AuditAction.ExportReport, actorName, actorId, "ResidentList",
            $"Xuất danh sách nhân khẩu ({rows.Count} bản ghi)", ct);

        return stream.ToArray();
    }
}

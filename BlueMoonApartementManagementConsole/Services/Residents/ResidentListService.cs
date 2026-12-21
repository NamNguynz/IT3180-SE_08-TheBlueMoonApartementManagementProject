using BlueMoonApartementManagementConsole.Models;
using BlueMoonApartementManagementConsole.Models.DTOs;
using BlueMoonApartementManagementConsole.Repositories;
using ClosedXML.Excel;

namespace BlueMoonApartementManagementConsole.Services;

public sealed class ResidentListService(IResidentListRepository repo, IAuditService audit) : IResidentListService
{
    private static readonly TimeSpan VietnamOffset = TimeSpan.FromHours(7);

    /// <summary>Số chữ số cuối của CCCD còn hiện trong file xuất, phần trước thay bằng dấu *.</summary>
    private const int VisibleIdentityDigits = 4;

    private static readonly Dictionary<ResidentRelationship, string> RelationshipLabels =
        ResidentRelationshipLabels.All.ToDictionary(x => x.Relationship, x => x.Label);

    private static readonly Dictionary<ResidenceStatus, string> StatusLabels =
        ResidentChangeLabels.Statuses.ToDictionary(x => x.Status, x => x.Label);

    public Task<PagedResult<ResidentListRow>> QueryAsync(
        ResidentListQuery query, CancellationToken ct = default) =>
        repo.QueryAsync(query with
        {
            Page = Math.Max(1, query.Page),
            PageSize = ListPageSize.Normalize(query.PageSize)
        }, ct);

    /// <summary>
    /// PBI-008: xuất toàn bộ nhân khẩu khớp bộ lọc (không phân trang) ra Excel.
    /// Không gồm người đã chuyển đi; số CCCD chỉ giữ 4 số cuối.
    /// </summary>
    public async Task<byte[]> ExportAsync(
        int actorId, string actorName, ResidentListQuery query, CancellationToken ct = default)
    {
        var rows = await repo.QueryForExportAsync(query, ct);

        using var workbook = new XLWorkbook();
        var sheet = workbook.Worksheets.Add("Nhan khau");

        string[] headers =
        [
            "STT", "Mã căn hộ", "Số hộ khẩu", "Họ tên", "Quan hệ với chủ hộ", "Tình trạng cư trú",
            "Ngày sinh", "Giới tính", "Nơi sinh", "Nguyên quán", "Dân tộc", "Tôn giáo", "Nơi làm việc", "Số CCCD"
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
            sheet.Cell(line, 2).Value = row.ApartmentCode;
            sheet.Cell(line, 3).Value = row.HouseholdNumber;
            sheet.Cell(line, 4).Value = row.FullName;
            sheet.Cell(line, 5).Value = RelationshipLabels.GetValueOrDefault(row.Relationship, row.Relationship.ToString());
            sheet.Cell(line, 6).Value = StatusLabels.GetValueOrDefault(row.ResidenceStatus, row.ResidenceStatus.ToString());
            var birth = sheet.Cell(line, 7);
            birth.Value = row.DateOfBirth.ToOffset(VietnamOffset).DateTime.Date;
            birth.Style.DateFormat.Format = "dd/MM/yyyy";
            sheet.Cell(line, 8).Value = row.Gender;
            sheet.Cell(line, 9).Value = row.PlaceOfBirth ?? string.Empty;
            sheet.Cell(line, 10).Value = row.Hometown ?? string.Empty;
            sheet.Cell(line, 11).Value = row.Ethnicity ?? string.Empty;
            sheet.Cell(line, 12).Value = row.Religion ?? string.Empty;
            sheet.Cell(line, 13).Value = row.Workplace ?? string.Empty;
            sheet.Cell(line, 14).Value = MaskIdentityNumber(row.IdentityNumber);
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

    /// <summary>
    /// Che số CCCD, chỉ giữ 4 số cuối: "001080000001" thành "********0001".
    /// Chuỗi từ 4 ký tự trở xuống bị che hết, để không lộ nguyên số khi dữ liệu nhập thiếu.
    /// Báo cáo cư trú (PBI-025) dùng lại hàm này để hai file xuất che CCCD giống nhau.
    /// </summary>
    public static string MaskIdentityNumber(string? identityNumber)
    {
        if (string.IsNullOrWhiteSpace(identityNumber))
            return string.Empty;

        var value = identityNumber.Trim();
        if (value.Length <= VisibleIdentityDigits)
            return new string('*', value.Length);

        var hiddenLength = value.Length - VisibleIdentityDigits;
        return new string('*', hiddenLength) + value[hiddenLength..];
    }
}

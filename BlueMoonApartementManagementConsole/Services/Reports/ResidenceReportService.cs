using System.Globalization;
using BlueMoonApartementManagementConsole.Models;
using BlueMoonApartementManagementConsole.Models.DTOs;
using BlueMoonApartementManagementConsole.Repositories;

namespace BlueMoonApartementManagementConsole.Services;

public interface IResidenceReportService
{
    /// <summary>Báo cáo để xem trên trang. Mốc không hợp lệ thì ném ArgumentException (controller trả 400).</summary>
    Task<ResidenceReportResponse> GetAsync(ResidenceReportQuery query, CancellationToken ct = default);

    /// <summary>Xuất Excel hoặc PDF; mỗi lần xuất ghi nhật ký vì báo cáo chứa dữ liệu cá nhân.</summary>
    Task<ResidenceReportFile> ExportAsync(
        int actorId, string actorName, ResidenceReportQuery query, ResidenceReportFormat format, CancellationToken ct = default);
}

public enum ResidenceReportFormat
{
    Excel,
    Pdf
}

public sealed record ResidenceReportFile(byte[] Content, string ContentType, string FileName);

/// <summary>
/// Báo cáo cư trú cho cơ quan chức năng qua BQT (PBI-025, gộp PBI-045; G5: bảng thống kê Excel hoặc PDF theo 1 ngày, tuần, tháng).
/// Gồm số lượt từng loại biến động trong kỳ, hiện trạng cư trú lúc lập và danh sách biến động.
/// Kiểm soát dữ liệu (AC-025): chỉ BQT gọi được (policy QuanTriHeThong ở controller), file không có dân tộc, tôn giáo,
/// nơi làm việc, số CCCD chỉ còn 4 số cuối; mọi lần xuất đều ghi nhật ký.
/// </summary>
public sealed class ResidenceReportService(
    IResidenceReportRepository repo,
    IAuditService audit,
    TimeProvider clock) : IResidenceReportService
{
    private static readonly TimeSpan VietnamOffset = TimeSpan.FromHours(7);

    private static readonly Dictionary<ResidentChangeType, string> TypeLabels =
        ResidentChangeLabels.Types.ToDictionary(x => x.Type, x => x.Label);

    public async Task<ResidenceReportResponse> GetAsync(ResidenceReportQuery query, CancellationToken ct = default)
    {
        var now = clock.GetUtcNow();
        var today = DateOnly.FromDateTime(now.ToOffset(VietnamOffset).DateTime);
        var moc = query.Moc ?? today;
        if (moc > today)
            throw new ArgumentException("Mốc thời gian không được sau ngày hôm nay.");

        var (from, to) = ResidenceReportRanges.Bounds(query.Ky, moc);
        var records = await repo.GetChangesAsync(from, to, ct);
        var current = await repo.CountCurrentResidentsAsync(ct);

        var rows = records.Select(ToRow).ToList();
        var counts = ResidentChangeLabels.Types
            .Select(t => new ResidenceChangeCount(t.Type, t.Label, rows.Count(r => r.Type == t.Type)))
            .ToList();

        return new ResidenceReportResponse(
            query.Ky,
            ResidenceReportRanges.Label(query.Ky, from, to),
            from,
            to,
            now,
            counts,
            rows.Count,
            ToSnapshot(current),
            rows);
    }

    public async Task<ResidenceReportFile> ExportAsync(
        int actorId, string actorName, ResidenceReportQuery query, ResidenceReportFormat format, CancellationToken ct = default)
    {
        var report = await GetAsync(query, ct);
        var file = format == ResidenceReportFormat.Pdf
            ? new ResidenceReportFile(ResidenceReportPdf.Build(report), "application/pdf",
                ResidenceReportRanges.FileName(report, "pdf"))
            : new ResidenceReportFile(ResidenceReportExcel.Build(report),
                "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet",
                ResidenceReportRanges.FileName(report, "xlsx"));

        // Không ghi họ tên hay số CCCD vào nhật ký, chỉ ghi kỳ và số dòng
        await audit.LogAsync(AuditAction.ExportReport, actorName, actorId, "ResidenceReport",
            $"Xuất báo cáo cư trú ({(format == ResidenceReportFormat.Pdf ? "PDF" : "Excel")}) {report.RangeLabel}: " +
            $"{report.TotalChanges} lượt biến động",
            ct);

        return file;
    }

    private static ResidenceChangeRow ToRow(ResidenceChangeRecord record) => new(
        record.FromDate,
        record.Type,
        TypeLabels.GetValueOrDefault(record.Type, record.Type.ToString()),
        record.FullName,
        DateOnly.FromDateTime(record.DateOfBirth.ToOffset(VietnamOffset).DateTime),
        record.Gender,
        ResidentListService.MaskIdentityNumber(record.IdentityNumber),
        record.ApartmentCode,
        record.HouseholdNumber,
        record.Place,
        record.ToDate);

    private static ResidenceSnapshot ToSnapshot(ResidenceStatusCounts counts)
    {
        var thuongTru = counts.Residents.GetValueOrDefault(ResidenceStatus.ThuongTru);
        var tamTru = counts.Residents.GetValueOrDefault(ResidenceStatus.TamTru);
        var tamVang = counts.Residents.GetValueOrDefault(ResidenceStatus.TamVang);
        return new ResidenceSnapshot(counts.Households, thuongTru, tamTru, tamVang, thuongTru + tamTru + tamVang);
    }
}

/// <summary>Khoảng ngày, nhãn và tên file của báo cáo cư trú. Tách riêng để test không cần database.</summary>
public static class ResidenceReportRanges
{
    /// <summary>Ngày: chính ngày mốc. Tuần: thứ Hai đến Chủ nhật chứa mốc. Tháng: ngày 1 đến ngày cuối tháng chứa mốc.</summary>
    public static (DateOnly From, DateOnly To) Bounds(ResidenceReportRange range, DateOnly moc)
    {
        switch (range)
        {
            case ResidenceReportRange.Ngay:
                return (moc, moc);
            case ResidenceReportRange.Tuan:
                // DayOfWeek: Chủ nhật = 0, thứ Hai = 1... nên +6 rồi lấy dư 7 ra số ngày tính từ thứ Hai
                var monday = moc.AddDays(-(((int)moc.DayOfWeek + 6) % 7));
                return (monday, monday.AddDays(6));
            case ResidenceReportRange.Thang:
                var first = new DateOnly(moc.Year, moc.Month, 1);
                return (first, first.AddMonths(1).AddDays(-1));
            default:
                // Qua API thì model binding đã chặn giá trị ngoài enum; nhánh này giữ cho trường hợp gọi service trực tiếp
                throw new ArgumentException("Loại kỳ báo cáo không hợp lệ.");
        }
    }

    public static string Label(ResidenceReportRange range, DateOnly from, DateOnly to) => range switch
    {
        ResidenceReportRange.Ngay => $"Ngày {Date(from)}",
        ResidenceReportRange.Tuan => $"Tuần {Date(from)} – {Date(to)}",
        _ => $"Tháng {from.Month:00}/{from.Year}"
    };

    /// <summary>Tên file không dấu: bao-cao-cu-tru-ngay-20261221.pdf, bao-cao-cu-tru-tuan-20261221-20261227.xlsx...</summary>
    public static string FileName(ResidenceReportResponse report, string extension)
    {
        var kind = report.Ky switch
        {
            ResidenceReportRange.Ngay => "ngay",
            ResidenceReportRange.Tuan => "tuan",
            _ => "thang"
        };
        var dates = report.From == report.To
            ? report.From.ToString("yyyyMMdd", CultureInfo.InvariantCulture)
            : $"{report.From.ToString("yyyyMMdd", CultureInfo.InvariantCulture)}-{report.To.ToString("yyyyMMdd", CultureInfo.InvariantCulture)}";
        return $"bao-cao-cu-tru-{kind}-{dates}.{extension}";
    }

    public static string Date(DateOnly value) => value.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture);

    public static string DateAndTime(DateTimeOffset value) =>
        value.ToOffset(TimeSpan.FromHours(7)).ToString("HH:mm dd/MM/yyyy", CultureInfo.InvariantCulture);
}

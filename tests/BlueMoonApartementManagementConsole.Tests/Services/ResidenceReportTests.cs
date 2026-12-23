using System.Text;
using BlueMoonApartementManagementConsole.Models;
using BlueMoonApartementManagementConsole.Models.DTOs;
using BlueMoonApartementManagementConsole.Repositories;
using BlueMoonApartementManagementConsole.Services;
using BlueMoonApartementManagementConsole.Tests.Fakes;
using ClosedXML.Excel;
using Microsoft.Extensions.Time.Testing;

namespace BlueMoonApartementManagementConsole.Tests.Services;

/// <summary>
/// Unit test báo cáo cư trú (PBI-025, gộp PBI-045): khoảng ngày của 1 ngày/tuần/tháng, che số CCCD, số liệu thống kê,
/// nhật ký khi xuất, file Excel và PDF. Không cần database (repository giả).
/// </summary>
[Trait("PBI", "PBI-025")]
public class ResidenceReportTests
{
    private const string FullCccd = "001090001234";

    // 01:30 ngày 21/12/2026 giờ Việt Nam, vẫn là ngày 20/12 theo giờ UTC
    private readonly FakeTimeProvider _clock = new(new DateTimeOffset(2026, 12, 20, 18, 30, 0, TimeSpan.Zero));
    private readonly FakeAuditService _audit = new();
    private readonly FakeRepository _repo = new();

    private ResidenceReportService Service() => new(_repo, _audit, _clock);

    // ===== Khoảng ngày =====

    [Theory]
    [InlineData(ResidenceReportRange.Ngay, "2026-12-21", "2026-12-21", "2026-12-21")]
    [InlineData(ResidenceReportRange.Tuan, "2026-12-21", "2026-12-21", "2026-12-27")] // thứ Hai
    [InlineData(ResidenceReportRange.Tuan, "2026-12-27", "2026-12-21", "2026-12-27")] // Chủ nhật vẫn thuộc tuần bắt đầu thứ Hai trước đó
    [InlineData(ResidenceReportRange.Tuan, "2026-12-31", "2026-12-28", "2027-01-03")] // tuần vắt sang năm mới
    [InlineData(ResidenceReportRange.Thang, "2026-12-21", "2026-12-01", "2026-12-31")]
    [InlineData(ResidenceReportRange.Thang, "2028-02-10", "2028-02-01", "2028-02-29")] // năm nhuận
    public void Bounds_CoverTheWholeDayWeekOrMonthOfTheAnchor(ResidenceReportRange range, string moc, string from, string to)
    {
        var bounds = ResidenceReportRanges.Bounds(range, DateOnly.Parse(moc));

        Assert.Equal((DateOnly.Parse(from), DateOnly.Parse(to)), bounds);
    }

    [Fact]
    public void Bounds_RejectAValueOutsideTheEnum()
    {
        // Qua API thì model binding chặn trước; service vẫn tự chặn khi được gọi trực tiếp
        Assert.Throws<ArgumentException>(() => ResidenceReportRanges.Bounds((ResidenceReportRange)7, new DateOnly(2026, 12, 21)));
    }

    [Fact]
    public void Labels_AndFileNames_NameTheRange()
    {
        var day = new DateOnly(2026, 12, 21);
        Assert.Equal("Ngày 21/12/2026", ResidenceReportRanges.Label(ResidenceReportRange.Ngay, day, day));
        Assert.Equal("Tuần 21/12/2026 – 27/12/2026",
            ResidenceReportRanges.Label(ResidenceReportRange.Tuan, day, new DateOnly(2026, 12, 27)));
        Assert.Equal("Tháng 12/2026",
            ResidenceReportRanges.Label(ResidenceReportRange.Thang, new DateOnly(2026, 12, 1), new DateOnly(2026, 12, 31)));

        Assert.Equal("bao-cao-cu-tru-ngay-20261221.pdf", ResidenceReportRanges.FileName(Report(ResidenceReportRange.Ngay, day, day), "pdf"));
        Assert.Equal("bao-cao-cu-tru-tuan-20261221-20261227.xlsx",
            ResidenceReportRanges.FileName(Report(ResidenceReportRange.Tuan, day, new DateOnly(2026, 12, 27)), "xlsx"));
    }

    // ===== Số liệu =====

    [Fact]
    public async Task Get_WithoutAnchor_UsesTodayInVietnam_CountsEveryType_AndMasksCccd()
    {
        _repo.Changes =
        [
            Change(ResidentChangeType.ChuyenDen, "Nguyễn Văn An", FullCccd),
            Change(ResidentChangeType.TamVang, "Trần Thị Bình", null) with { Place = "Nam Định", ToDate = new DateOnly(2027, 1, 20) },
            Change(ResidentChangeType.ChuyenDen, "Lê Văn Cường", "12")
        ];
        _repo.Current = new ResidenceStatusCounts(3, new Dictionary<ResidenceStatus, int>
        {
            [ResidenceStatus.ThuongTru] = 5,
            [ResidenceStatus.TamVang] = 1
        });

        var report = await Service().GetAsync(new ResidenceReportQuery(ResidenceReportRange.Ngay));

        // Giờ UTC còn là 20/12 nhưng ở Việt Nam đã sang 21/12
        Assert.Equal(new DateOnly(2026, 12, 21), report.From);
        Assert.Equal((new DateOnly(2026, 12, 21), new DateOnly(2026, 12, 21)), _repo.LastRange);
        Assert.Equal("Ngày 21/12/2026", report.RangeLabel);

        // Đủ 5 loại theo thứ tự ResidentChangeLabels, loại không có biến động vẫn hiện số 0
        Assert.Equal(ResidentChangeLabels.Types.Select(t => t.Type), report.ChangeCounts.Select(c => c.Type));
        Assert.Equal(2, report.ChangeCounts.Single(c => c.Type == ResidentChangeType.ChuyenDen).Count);
        Assert.Equal(1, report.ChangeCounts.Single(c => c.Type == ResidentChangeType.TamVang).Count);
        Assert.Equal(0, report.ChangeCounts.Single(c => c.Type == ResidentChangeType.ChuyenDi).Count);
        Assert.Equal(3, report.TotalChanges);

        Assert.Equal(new ResidenceSnapshot(3, 5, 0, 1, 6), report.Snapshot);

        Assert.Equal("********1234", report.Changes[0].IdentityNumber);
        Assert.Equal(string.Empty, report.Changes[1].IdentityNumber);
        Assert.Equal("**", report.Changes[2].IdentityNumber); // số quá ngắn thì che hết
        Assert.Equal("Khai báo tạm vắng", report.Changes[1].TypeLabel);
        Assert.Equal(new DateOnly(1990, 5, 17), report.Changes[0].DateOfBirth);
    }

    [Fact]
    public async Task Get_RejectsAnAnchorAfterToday()
    {
        var error = await Assert.ThrowsAsync<ArgumentException>(() =>
            Service().GetAsync(new ResidenceReportQuery(ResidenceReportRange.Ngay, new DateOnly(2026, 12, 22))));

        Assert.Equal("Mốc thời gian không được sau ngày hôm nay.", error.Message);
        Assert.Null(_repo.LastRange);
    }

    // ===== Xuất file =====

    [Fact]
    public async Task Export_BuildsExcelWithMaskedCccd_AndLogsWithoutPersonalData()
    {
        _repo.Changes = [Change(ResidentChangeType.ChuyenDi, "Nguyễn Văn An", FullCccd) with { Place = "Hải Phòng" }];

        var file = await Service().ExportAsync(7, "bqt01",
            new ResidenceReportQuery(ResidenceReportRange.Thang, new DateOnly(2026, 12, 5)), ResidenceReportFormat.Excel);

        Assert.Equal("bao-cao-cu-tru-thang-20261201-20261231.xlsx", file.FileName);
        Assert.Equal("application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", file.ContentType);

        using var workbook = new XLWorkbook(new MemoryStream(file.Content));
        var summary = workbook.Worksheet("Thong ke");
        Assert.Equal("BÁO CÁO TÌNH HÌNH CƯ TRÚ", summary.Cell(1, 1).GetString());
        Assert.Contains("Tháng 12/2026", summary.Cell(2, 1).GetString());

        var list = workbook.Worksheet("Danh sach bien dong");
        Assert.Equal("Chuyển đi", list.Cell(2, 3).GetString());
        Assert.Equal("Nguyễn Văn An", list.Cell(2, 4).GetString());
        Assert.Equal("********1234", list.Cell(2, 7).GetString());
        Assert.Equal("Hải Phòng", list.Cell(2, 10).GetString());
        Assert.DoesNotContain(list.CellsUsed(), c => c.GetString().Contains(FullCccd));

        var log = Assert.Single(_audit.Entries);
        Assert.Equal(AuditAction.ExportReport, log.Action);
        Assert.Equal(7, log.UserId);
        Assert.Equal("ResidenceReport", log.Target);
        Assert.Equal("Xuất báo cáo cư trú (Excel) Tháng 12/2026: 1 lượt biến động", log.Detail);
        Assert.False(_audit.AnyEntryContains("Nguyễn Văn An"));
        Assert.False(_audit.AnyEntryContains("1234"));
    }

    [Fact]
    public async Task Export_BuildsPdf_WithEveryVietnameseCharacterAvailableInTheFont()
    {
        // Thiếu ký tự trong font thì QuestPDF báo lỗi thay vì in ô trống
        QuestPDF.Settings.ThrowOnMissingTextGlyphs = true;
        _repo.Changes = Enumerable.Range(1, 60) // đủ dài để sang trang thứ hai
            .Select(i => Change(ResidentChangeType.TamTru, $"Đỗ Thị Ưng Ánh {i}", FullCccd) with
            {
                Place = "Xã Đông Hưng, huyện Quỳnh Phụ, tỉnh Thái Bình", ToDate = new DateOnly(2027, 6, 30)
            })
            .ToList();

        var file = await Service().ExportAsync(7, "bqt01",
            new ResidenceReportQuery(ResidenceReportRange.Tuan, new DateOnly(2026, 12, 21)), ResidenceReportFormat.Pdf);
        var empty = ResidenceReportPdf.Build(Report(ResidenceReportRange.Ngay, new DateOnly(2026, 12, 21), new DateOnly(2026, 12, 21)));

        Assert.Equal("application/pdf", file.ContentType);
        Assert.Equal("bao-cao-cu-tru-tuan-20261221-20261227.pdf", file.FileName);
        foreach (var bytes in new[] { file.Content, empty })
        {
            Assert.True(bytes.Length > 1_000, "File PDF quá nhỏ, có thể trang trắng");
            Assert.Equal("%PDF-", Encoding.ASCII.GetString(bytes, 0, 5));
        }
        Assert.Equal("Xuất báo cáo cư trú (PDF) Tuần 21/12/2026 – 27/12/2026: 60 lượt biến động", Assert.Single(_audit.Entries).Detail);
    }

    [Fact]
    public void SnapshotRows_FollowTheFieldsShownOnThePage()
    {
        var rows = ResidenceReportLabels.SnapshotRows(new ResidenceSnapshot(1, 2, 3, 4, 9));

        Assert.Equal(ResidenceReportLabels.SnapshotFields.Select(f => f.Label), rows.Select(r => r.Label));
        Assert.Equal([1, 2, 3, 4, 9], rows.Select(r => r.Count));
        // Field phải trùng tên thuộc tính JSON (camelCase) của ResidenceSnapshot, vì trang đọc số theo tên này
        var jsonNames = typeof(ResidenceSnapshot).GetProperties().Select(p => char.ToLowerInvariant(p.Name[0]) + p.Name[1..]);
        Assert.Equal(jsonNames.Order(), ResidenceReportLabels.SnapshotFields.Select(f => f.Field).Order());
    }

    // ===== Hỗ trợ =====

    private static ResidenceChangeRecord Change(ResidentChangeType type, string name, string? cccd) => new(
        new DateOnly(2026, 12, 21), type, name, new DateTimeOffset(1990, 5, 16, 17, 0, 0, TimeSpan.Zero), "Nam", cccd,
        "A-501", "HK-0501", null, null);

    private static ResidenceReportResponse Report(ResidenceReportRange range, DateOnly from, DateOnly to) => new(
        range, ResidenceReportRanges.Label(range, from, to), from, to, DateTimeOffset.UtcNow,
        ResidentChangeLabels.Types.Select(t => new ResidenceChangeCount(t.Type, t.Label, 0)).ToList(), 0,
        new ResidenceSnapshot(0, 0, 0, 0, 0), []);

    private sealed class FakeRepository : IResidenceReportRepository
    {
        public List<ResidenceChangeRecord> Changes { get; set; } = [];
        public ResidenceStatusCounts Current { get; set; } = new(0, new Dictionary<ResidenceStatus, int>());
        public (DateOnly, DateOnly)? LastRange { get; private set; }

        public Task<List<ResidenceChangeRecord>> GetChangesAsync(DateOnly firstDay, DateOnly lastDay, CancellationToken ct = default)
        {
            LastRange = (firstDay, lastDay);
            return Task.FromResult(Changes);
        }

        public Task<ResidenceStatusCounts> CountCurrentResidentsAsync(CancellationToken ct = default) => Task.FromResult(Current);
    }
}

using BlueMoonApartementManagementConsole.Models.DTOs;
using BlueMoonApartementManagementConsole.Repositories;
using BlueMoonApartementManagementConsole.Services;
using BlueMoonApartementManagementConsole.Tests.Fakes;
using ClosedXML.Excel;

namespace BlueMoonApartementManagementConsole.Tests.Services;

/// <summary>PBI-008: xuất danh sách nhân khẩu theo bộ lọc, không phân trang, có ghi nhật ký.</summary>
public class ResidentListServiceTests
{
    private static readonly TimeSpan Vn = TimeSpan.FromHours(7);

    private readonly FakeResidentListRepository _repo = new();
    private readonly FakeAuditService _audit = new();
    private readonly ResidentListService _service;

    public ResidentListServiceTests()
    {
        _service = new ResidentListService(_repo, _audit);
    }

    [Fact]
    public async Task Query_NormalizesPageAndPageSize()
    {
        await _service.QueryAsync(new ResidentListQuery(null, null, null, null, null, null, null, null, null, null,
            Page: 0, PageSize: 0));

        Assert.Equal(1, _repo.LastQuery!.Page);
        Assert.Equal(5, _repo.LastQuery.PageSize);
    }

    [Fact]
    public async Task Export_WritesAllRowsAndAudits()
    {
        _repo.Rows =
        [
            new ResidentListRow(1, "Nguyễn Văn An", new DateTimeOffset(1980, 4, 20, 0, 0, 0, TimeSpan.Zero),
                "Nam", "Hà Nội", "Nam Định", "Kinh", "Không", "Kỹ sư", "001080000001"),
            new ResidentListRow(2, "Trần Thị Bích", new DateTimeOffset(1990, 12, 1, 0, 0, 0, TimeSpan.Zero),
                "Nữ", null, null, null, null, null, null)
        ];

        var bytes = await _service.ExportAsync(7, "admin",
            new ResidentListQuery(null, null, null, null, null, null, null, null, null, null));

        using var stream = new MemoryStream(bytes);
        using var workbook = new XLWorkbook(stream);
        var sheet = workbook.Worksheet("Nhan khau");

        Assert.Equal("STT", sheet.Cell(1, 1).GetString());
        Assert.Equal("Họ tên", sheet.Cell(1, 2).GetString());
        Assert.Equal("Số CCCD", sheet.Cell(1, 10).GetString());

        Assert.Equal(1, sheet.Cell(2, 1).GetValue<int>());
        Assert.Equal("Nguyễn Văn An", sheet.Cell(2, 2).GetString());
        Assert.Equal(new DateTime(1980, 4, 20), sheet.Cell(2, 3).GetDateTime());
        Assert.Equal("001080000001", sheet.Cell(2, 10).GetString());

        Assert.Equal(2, sheet.Cell(3, 1).GetValue<int>());
        Assert.Equal("Trần Thị Bích", sheet.Cell(3, 2).GetString());
        Assert.Equal(new DateTime(1990, 12, 1), sheet.Cell(3, 3).GetDateTime());

        var log = Assert.Single(_audit.Entries);
        Assert.Equal(AuditAction.ExportReport, log.Action);
        Assert.Equal("ResidentList", log.Target);
        Assert.Contains("2 bản ghi", log.Detail);
        Assert.Equal(7, log.UserId);
    }

    private sealed class FakeResidentListRepository : IResidentListRepository
    {
        public ResidentListQuery? LastQuery { get; private set; }
        public List<ResidentListRow> Rows { get; set; } = [];

        public Task<PagedResult<ResidentListRow>> QueryAsync(
            ResidentListQuery query, CancellationToken ct = default)
        {
            LastQuery = query;
            return Task.FromResult(new PagedResult<ResidentListRow>(Rows, Rows.Count, query.Page, query.PageSize));
        }

        public Task<List<ResidentListRow>> QueryAllAsync(
            ResidentListQuery query, CancellationToken ct = default)
        {
            LastQuery = query;
            return Task.FromResult(Rows);
        }
    }
}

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
    public async Task Export_WritesHouseholdColumnsMasksCccdAndAudits()
    {
        _repo.ExportRows =
        [
            ExportRow("A-1201", "HK-0001", "Nguyễn Văn An", ResidentRelationship.ChuHo, ResidenceStatus.ThuongTru,
                new DateTimeOffset(1980, 4, 20, 0, 0, 0, TimeSpan.Zero), "Nam", "001080000001"),
            ExportRow("A-1201", "HK-0001", "Trần Thị Bích", ResidentRelationship.VoChong, ResidenceStatus.TamVang,
                new DateTimeOffset(1990, 12, 1, 0, 0, 0, TimeSpan.Zero), "Nữ", null)
        ];

        using var workbook = await ExportWorkbookAsync();
        var sheet = workbook.Worksheet("Nhan khau");

        string[] expectedHeaders =
        [
            "STT", "Mã căn hộ", "Số hộ khẩu", "Họ tên", "Quan hệ với chủ hộ", "Tình trạng cư trú",
            "Ngày sinh", "Giới tính", "Nơi sinh", "Nguyên quán", "Dân tộc", "Tôn giáo", "Nơi làm việc", "Số CCCD"
        ];
        for (var column = 0; column < expectedHeaders.Length; column++)
            Assert.Equal(expectedHeaders[column], sheet.Cell(1, column + 1).GetString());

        Assert.Equal(1, sheet.Cell(2, 1).GetValue<int>());
        Assert.Equal("A-1201", sheet.Cell(2, 2).GetString());
        Assert.Equal("HK-0001", sheet.Cell(2, 3).GetString());
        Assert.Equal("Nguyễn Văn An", sheet.Cell(2, 4).GetString());
        Assert.Equal("Là chủ hộ", sheet.Cell(2, 5).GetString());
        Assert.Equal("Thường trú", sheet.Cell(2, 6).GetString());
        Assert.Equal(new DateTime(1980, 4, 20), sheet.Cell(2, 7).GetDateTime());
        Assert.Equal("Nam", sheet.Cell(2, 8).GetString());
        Assert.Equal("Kinh", sheet.Cell(2, 11).GetString());
        // CCCD chỉ giữ 4 số cuối
        Assert.Equal("********0001", sheet.Cell(2, 14).GetString());

        Assert.Equal(2, sheet.Cell(3, 1).GetValue<int>());
        Assert.Equal("Trần Thị Bích", sheet.Cell(3, 4).GetString());
        Assert.Equal("Vợ/Chồng", sheet.Cell(3, 5).GetString());
        Assert.Equal("Tạm vắng", sheet.Cell(3, 6).GetString());
        Assert.Equal(new DateTime(1990, 12, 1), sheet.Cell(3, 7).GetDateTime());
        Assert.Equal(string.Empty, sheet.Cell(3, 14).GetString());

        var log = Assert.Single(_audit.Entries);
        Assert.Equal(AuditAction.ExportReport, log.Action);
        Assert.Equal("ResidentList", log.Target);
        Assert.Contains("2 bản ghi", log.Detail);
        Assert.Equal(7, log.UserId);
    }

    [Theory]
    [InlineData("001080000001", "********0001")]
    [InlineData(" 123456789 ", "*****6789")]
    [InlineData("12345", "*2345")]
    [InlineData("1234", "****")]
    [InlineData("12", "**")]
    [InlineData("   ", "")]
    public async Task Export_MasksCccdKeepingOnlyLastFourDigits(string cccd, string expected)
    {
        _repo.ExportRows =
        [
            ExportRow("B-0501", "HK-0002", "Lê Văn Cường", ResidentRelationship.ChuHo, ResidenceStatus.TamTru,
                new DateTimeOffset(1985, 1, 1, 0, 0, 0, TimeSpan.Zero), "Nam", cccd)
        ];

        using var workbook = await ExportWorkbookAsync();

        Assert.Equal(expected, workbook.Worksheet("Nhan khau").Cell(2, 14).GetString());
    }

    private async Task<XLWorkbook> ExportWorkbookAsync()
    {
        var bytes = await _service.ExportAsync(7, "admin",
            new ResidentListQuery(null, null, null, null, null, null, null, null, null, null));
        return new XLWorkbook(new MemoryStream(bytes));
    }

    private static ResidentExportRow ExportRow(
        string apartmentCode, string householdNumber, string fullName, ResidentRelationship relationship,
        ResidenceStatus status, DateTimeOffset dateOfBirth, string gender, string? cccd) =>
        new(apartmentCode, householdNumber, fullName, relationship, status, dateOfBirth, gender,
            "Hà Nội", "Nam Định", "Kinh", "Không", "Kỹ sư", cccd);

    private sealed class FakeResidentListRepository : IResidentListRepository
    {
        public ResidentListQuery? LastQuery { get; private set; }
        public List<ResidentListRow> Rows { get; set; } = [];
        public List<ResidentExportRow> ExportRows { get; set; } = [];

        public Task<PagedResult<ResidentListRow>> QueryAsync(
            ResidentListQuery query, CancellationToken ct = default)
        {
            LastQuery = query;
            return Task.FromResult(new PagedResult<ResidentListRow>(Rows, Rows.Count, query.Page, query.PageSize));
        }

        public Task<List<ResidentExportRow>> QueryForExportAsync(
            ResidentListQuery query, CancellationToken ct = default)
        {
            LastQuery = query;
            return Task.FromResult(ExportRows);
        }
    }
}

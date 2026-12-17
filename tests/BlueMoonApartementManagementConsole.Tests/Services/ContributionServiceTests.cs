using BlueMoonApartementManagementConsole.Infrastructure.FileStorage;
using BlueMoonApartementManagementConsole.Models;
using BlueMoonApartementManagementConsole.Models.DTOs;
using BlueMoonApartementManagementConsole.Models.Entities;
using BlueMoonApartementManagementConsole.Repositories;
using BlueMoonApartementManagementConsole.Services;
using BlueMoonApartementManagementConsole.Tests.Fakes;
using Microsoft.Extensions.Time.Testing;

namespace BlueMoonApartementManagementConsole.Tests.Services;

/// <summary>
/// Unit test đợt đóng góp tự nguyện (PBI-012): tạo đợt hợp lệ thì lưu (AC-008), dữ liệu sai thì từ chối
/// và không lưu gì (AC-009), ghi nhận đóng góp cộng vào kết quả của đợt, ảnh minh chứng bắt buộc khi ghi tay.
/// </summary>
[Trait("PBI", "PBI-012")]
public sealed class ContributionServiceTests
{
    // 09:00 UTC = 16:00 ngày 17/12/2026 giờ Việt Nam
    private static readonly DateTimeOffset Now = new(2026, 12, 17, 9, 0, 0, TimeSpan.Zero);
    private static readonly DateOnly Today = new(2026, 12, 17);
    private static readonly byte[] ProofBytes = Convert.FromBase64String(
        "iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mP8z8DwHwAFAAH/q842iQAAAABJRU5ErkJggg==");

    private readonly FakeContributionRepository _repo = new();
    private readonly FakeAuditService _audit = new();
    private readonly FakeProofStore _proofs = new();
    private readonly ContributionService _service;

    public ContributionServiceTests()
    {
        _service = new ContributionService(_repo, _audit, _proofs, new FakeTimeProvider(Now));
        _repo.Households.Add(new ContributionHouseholdRow(1, "HK-0501", "A-501"));
        _repo.Households.Add(new ContributionHouseholdRow(2, "HK-1203", "B-1203"));
    }

    // ===== Tạo đợt (AC-008, AC-009) =====

    [Fact]
    public async Task CreateCampaign_Valid_IsSaved_WithoutReceivables_AndLogged()
    {
        var result = await CreateAsync("  Ủng hộ bão lụt 2026  ", Today, Today.AddDays(14), target: 50_000_000m,
            description: "Gửi Mặt trận Tổ quốc phường");

        Assert.Equal(FeeItemStatus.Success, result.Status);
        var campaign = result.Data!;
        Assert.Equal("Ủng hộ bão lụt 2026", campaign.Name);
        Assert.Equal(ContributionCampaignStatus.DangDienRa, campaign.Status);
        Assert.Equal((0m, 0, 0), (campaign.TotalAmount, campaign.ContributionCount, campaign.HouseholdCount));

        var log = Assert.Single(_audit.Entries);
        Assert.Equal(AuditAction.CreateContributionCampaign, log.Action);
        Assert.Equal("Tạo đợt đóng góp \"Ủng hộ bão lụt 2026\" (17/12/2026 – 31/12/2026, mục tiêu 50.000.000 đ)", log.Detail);
    }

    [Fact]
    public async Task CreateCampaign_WithoutTarget_IsAllowed()
    {
        var result = await CreateAsync("Quỹ khuyến học", Today.AddDays(1), Today.AddDays(1));

        Assert.Equal(FeeItemStatus.Success, result.Status);
        Assert.Null(result.Data!.TargetAmount);
        Assert.Equal(ContributionCampaignStatus.SapDienRa, result.Data.Status);
    }

    public static TheoryData<string?, int?, int?, decimal?, string> InvalidCampaigns => new()
    {
        { "   ", 0, 7, null, "Hãy nhập tên đợt đóng góp." },
        { "Đợt A", null, 7, null, "Hãy nhập ngày bắt đầu và ngày kết thúc của đợt." },
        { "Đợt A", 5, 4, null, "Ngày kết thúc không được trước ngày bắt đầu." },
        { "Đợt A", -10, -1, null, "Ngày kết thúc đã qua. Không tạo đợt đóng góp đã kết thúc." },
        { "Đợt A", 0, 7, 0m, "Mục tiêu quyên góp phải là số đồng nguyên lớn hơn 0 (để trống nếu không đặt mục tiêu)." },
        { "Đợt A", 0, 7, 1000.5m, "Mục tiêu quyên góp phải là số đồng nguyên lớn hơn 0 (để trống nếu không đặt mục tiêu)." },
    };

    [Theory]
    [MemberData(nameof(InvalidCampaigns))]
    public async Task CreateCampaign_Invalid_IsRejected_AndNothingSaved(
        string? name, int? startOffset, int? endOffset, decimal? target, string message)
    {
        var result = await CreateAsync(name,
            startOffset is null ? null : Today.AddDays(startOffset.Value),
            endOffset is null ? null : Today.AddDays(endOffset.Value),
            target);

        Assert.Equal(FeeItemStatus.Invalid, result.Status);
        Assert.Equal(message, result.Message);
        Assert.Empty(_repo.Campaigns);
        Assert.Empty(_audit.Entries);
    }

    [Fact]
    public async Task CreateCampaign_DuplicateName_IgnoringCase_IsConflict()
    {
        await CreateAsync("Quỹ khuyến học", Today, Today.AddDays(7));

        var result = await CreateAsync("QUỸ KHUYẾN HỌC", Today, Today.AddDays(7));

        Assert.Equal(FeeItemStatus.Conflict, result.Status);
        Assert.Equal("Đã có đợt đóng góp tên \"QUỸ KHUYẾN HỌC\". Hãy đặt tên khác.", result.Message);
        Assert.Single(_repo.Campaigns);
    }

    [Theory]
    [InlineData(1, 5, ContributionCampaignStatus.SapDienRa)]
    [InlineData(0, 0, ContributionCampaignStatus.DangDienRa)]
    [InlineData(-5, 0, ContributionCampaignStatus.DangDienRa)]
    [InlineData(-5, -1, ContributionCampaignStatus.DaKetThuc)]
    public void StatusOf_ComparesTodayWithBothEndsIncluded(int startOffset, int endOffset, ContributionCampaignStatus expected) =>
        Assert.Equal(expected, ContributionService.StatusOf(Today.AddDays(startOffset), Today.AddDays(endOffset), Today));

    [Fact]
    public void EveryCampaignStatus_HasLabel() =>
        Assert.Equal(Enum.GetValues<ContributionCampaignStatus>(), ContributionLabels.Statuses.Select(s => s.Status));

    // ===== Ghi nhận đóng góp =====

    [Fact]
    public async Task Record_AddsUpToCampaignResult_WithReceiptAndAudit()
    {
        var campaignId = await CampaignAsync();

        var first = await RecordAsync(campaignId, 1, 500_000m, PaymentMethod.TienMat, contributor: "Nguyễn Văn An");
        await RecordAsync(campaignId, 1, 200_000m, PaymentMethod.ChuyenKhoan, reference: "FT26351000001");
        var third = await RecordAsync(campaignId, 2, 1_000_000m, PaymentMethod.TienMat);

        Assert.Equal(FeeItemStatus.Success, first.Status);
        Assert.Equal("DG-000001", first.Data!.Contribution.ReceiptNumber);
        Assert.Equal("/api/dong-gop/ghi-nhan/1/anh-minh-chung", first.Data.Contribution.ProofImageUrl);

        var campaign = third.Data!.Campaign.Campaign;
        Assert.Equal((1_700_000m, 3, 2), (campaign.TotalAmount, campaign.ContributionCount, campaign.HouseholdCount));
        Assert.Equal(new[] { "DG-000003", "DG-000002", "DG-000001" },
            third.Data.Campaign.Contributions.Select(c => c.ReceiptNumber));

        var log = _audit.Entries.Last();
        Assert.Equal(AuditAction.RecordContribution, log.Action);
        Assert.Equal("3", log.Target);
        Assert.Equal("Biên nhận DG-000003: hộ HK-1203 đóng góp đợt \"Đợt thử\", 1.000.000 đ (Tiền mặt)", log.Detail);
    }

    [Fact]
    public async Task Record_HasNoUpperLimit_BecauseNothingIsOwed()
    {
        var campaignId = await CampaignAsync();

        var result = await RecordAsync(campaignId, 1, 999_999_999m, PaymentMethod.TienMat);

        Assert.Equal(FeeItemStatus.Success, result.Status);
    }

    public static TheoryData<decimal, PaymentMethod?, string?, int, string> InvalidContributions => new()
    {
        { 0m, PaymentMethod.TienMat, null, -30, "Số tiền đóng góp phải lớn hơn 0." },
        { 1000.5m, PaymentMethod.TienMat, null, -30, "Số tiền đóng góp phải là số đồng nguyên." },
        { 100_000m, null, null, -30, "Hãy chọn phương thức thanh toán." },
        { 100_000m, PaymentMethod.ChuyenKhoan, "  ", -30, "Chuyển khoản phải có mã giao dịch hoặc nội dung chuyển khoản để đối chiếu." },
        { 100_000m, PaymentMethod.TienMat, null, 60, "Thời điểm nhận tiền không được sau thời điểm hiện tại." },
    };

    [Theory]
    [MemberData(nameof(InvalidContributions))]
    public async Task Record_InvalidInput_IsRejected_AndNothingSaved(
        decimal amount, PaymentMethod? method, string? reference, int minutesFromNow, string message)
    {
        var campaignId = await CampaignAsync();

        var result = await _service.RecordAsync(1, "ketoan", campaignId,
            Request(1, amount, method, reference, Now.AddMinutes(minutesFromNow)), Proof());

        AssertNothingRecorded(result, message);
    }

    [Fact]
    public async Task Record_WithoutProof_IsRejected()
    {
        var campaignId = await CampaignAsync();

        var result = await _service.RecordAsync(1, "ketoan", campaignId,
            Request(1, 100_000m, PaymentMethod.TienMat), proof: null);

        AssertNothingRecorded(result, "Vui lòng đính kèm ảnh minh chứng khi ghi nhận đóng góp.");
    }

    [Fact]
    public async Task Record_BeforeCampaignStarts_IsRejected()
    {
        var campaignId = await CampaignAsync(start: Today.AddDays(1), end: Today.AddDays(5));

        var result = await RecordAsync(campaignId, 1, 100_000m, PaymentMethod.TienMat);

        AssertNothingRecorded(result, "Ngày nhận tiền phải nằm trong thời gian của đợt (18/12/2026 – 22/12/2026).");
    }

    [Fact]
    public async Task Record_AfterCampaignEnded_IsRejected()
    {
        // Đợt đã kết thúc hôm qua (không tạo được qua service nên đưa thẳng vào kho)
        _repo.Campaigns.Add(new ContributionCampaignEntity
        {
            Id = 1, Name = "Đợt cũ", StartDate = Today.AddDays(-3), EndDate = Today.AddDays(-1)
        });

        // 16:00 hôm nay giờ Việt Nam đã sau ngày kết thúc
        var result = await RecordAsync(1, 1, 100_000m, PaymentMethod.TienMat);

        AssertNothingRecorded(result, "Ngày nhận tiền phải nằm trong thời gian của đợt (14/12/2026 – 16/12/2026).");
    }

    [Fact]
    public async Task Record_UsesVietnamDate_ForCampaignBounds()
    {
        var campaignId = await CampaignAsync(start: Today, end: Today.AddDays(5));

        // 17:30 UTC ngày 16/12 = 00:30 ngày 17/12 giờ Việt Nam: đã vào ngày bắt đầu
        var result = await _service.RecordAsync(1, "ketoan", campaignId,
            Request(1, 100_000m, PaymentMethod.TienMat, paidAt: new DateTimeOffset(2026, 12, 16, 17, 30, 0, TimeSpan.Zero)),
            Proof());

        Assert.Equal(FeeItemStatus.Success, result.Status);
    }

    [Fact]
    public async Task Record_UnknownCampaignOrHousehold_IsRejected()
    {
        var campaignId = await CampaignAsync();

        var noCampaign = await RecordAsync(99, 1, 100_000m, PaymentMethod.TienMat);
        Assert.Equal(FeeItemStatus.NotFound, noCampaign.Status);

        AssertNothingRecorded(await RecordAsync(campaignId, 99, 100_000m, PaymentMethod.TienMat), "Không tìm thấy hộ đã chọn.");
    }

    // ===== Hỗ trợ =====

    private Task<FeeItemOperationResult<ContributionCampaignResponse>> CreateAsync(
        string? name, DateOnly? start, DateOnly? end, decimal? target = null, string? description = null) =>
        _service.CreateCampaignAsync(7, "bqt", new CreateContributionCampaignRequest
        {
            Name = name, StartDate = start, EndDate = end, TargetAmount = target, Description = description
        });

    private async Task<int> CampaignAsync(DateOnly? start = null, DateOnly? end = null)
    {
        var result = await CreateAsync("Đợt thử", start ?? Today.AddDays(-7), end ?? Today.AddDays(7));
        _audit.Entries.Clear();
        return result.Data!.Id;
    }

    private Task<FeeItemOperationResult<RecordContributionResponse>> RecordAsync(int campaignId, int householdId,
        decimal amount, PaymentMethod method, string? reference = null, string? contributor = null) =>
        _service.RecordAsync(1, "ketoan", campaignId,
            Request(householdId, amount, method, reference, contributor: contributor), Proof());

    private static RecordContributionRequest Request(int householdId, decimal amount, PaymentMethod? method,
        string? reference = null, DateTimeOffset? paidAt = null, string? contributor = null) => new()
    {
        HouseholdId = householdId,
        Amount = amount,
        ContributedAt = paidAt ?? Now.AddMinutes(-30),
        Method = method,
        Reference = reference,
        ContributorName = contributor
    };

    private static PaymentProofUpload Proof() =>
        new("minh-chung.png", "image/png", ProofBytes.Length, new MemoryStream(ProofBytes, writable: false));

    private void AssertNothingRecorded(FeeItemOperationResult<RecordContributionResponse> result, string message)
    {
        Assert.Equal(FeeItemStatus.Invalid, result.Status);
        Assert.Equal(message, result.Message);
        Assert.Empty(_repo.Contributions);
        Assert.Empty(_proofs.Files);
        Assert.Empty(_audit.Entries);
    }

    private sealed class FakeProofStore : IPaymentProofStore
    {
        public Dictionary<string, byte[]> Files { get; } = new(StringComparer.Ordinal);

        public Task<string> SaveAsync(PaymentProofUpload upload, CancellationToken ct = default)
        {
            using var buffer = new MemoryStream();
            upload.Content.CopyTo(buffer);
            var storedName = $"{Guid.NewGuid():N}.png";
            Files[storedName] = buffer.ToArray();
            return Task.FromResult(storedName);
        }

        public Task<(Stream Stream, string ContentType)?> OpenAsync(string storedName, CancellationToken ct = default) =>
            Files.TryGetValue(storedName, out var bytes)
                ? Task.FromResult<(Stream, string)?>((new MemoryStream(bytes, writable: false), "image/png"))
                : Task.FromResult<(Stream, string)?>(null);

        public Task DeleteAsync(string storedName, CancellationToken ct = default)
        {
            Files.Remove(storedName);
            return Task.CompletedTask;
        }
    }

    /// <summary>Kho trong bộ nhớ; cấp Id và tính tổng như truy vấn SQL của repository thật.</summary>
    private sealed class FakeContributionRepository : IContributionRepository
    {
        public List<ContributionCampaignEntity> Campaigns { get; } = [];
        public List<ContributionEntity> Contributions { get; } = [];
        public List<ContributionHouseholdRow> Households { get; } = [];

        public Task<bool> NameExistsAsync(string name, CancellationToken ct = default) =>
            Task.FromResult(Campaigns.Any(c => string.Equals(c.Name, name, StringComparison.OrdinalIgnoreCase)));

        public Task<bool> AddCampaignAsync(ContributionCampaignEntity campaign, CancellationToken ct = default)
        {
            campaign.Id = Campaigns.Count + 1;
            Campaigns.Add(campaign);
            return Task.FromResult(true);
        }

        public Task<List<ContributionCampaignRow>> GetCampaignsAsync(CancellationToken ct = default) =>
            Task.FromResult(Campaigns.Select(Row).ToList());

        public Task<ContributionCampaignRow?> GetCampaignAsync(int campaignId, CancellationToken ct = default) =>
            Task.FromResult(Campaigns.Where(c => c.Id == campaignId).Select(Row).SingleOrDefault());

        public Task<List<ContributionEntity>> GetContributionsAsync(int campaignId, CancellationToken ct = default) =>
            Task.FromResult(Contributions.Where(c => c.CampaignId == campaignId)
                .OrderByDescending(c => c.ContributedAt).ThenByDescending(c => c.Id).ToList());

        public Task<ContributionHouseholdRow?> GetHouseholdAsync(int householdId, CancellationToken ct = default) =>
            Task.FromResult(Households.SingleOrDefault(h => h.Id == householdId));

        public Task AddContributionAsync(ContributionEntity contribution, CancellationToken ct = default)
        {
            var household = Households.Single(h => h.Id == contribution.HouseholdId);
            contribution.Id = Contributions.Count + 1;
            contribution.Household = new HouseholdEntity
            {
                Id = household.Id,
                HouseholdNumber = household.HouseholdNumber,
                Apartment = new ApartmentEntity { Code = household.ApartmentCode }
            };
            contribution.RecordedBy = new AppUserEntity { Id = contribution.RecordedById, Username = "ketoan" };
            Contributions.Add(contribution);
            return Task.CompletedTask;
        }

        public Task<string?> GetProofPathAsync(int contributionId, CancellationToken ct = default) =>
            Task.FromResult(Contributions.SingleOrDefault(c => c.Id == contributionId)?.ProofImagePath);

        private ContributionCampaignRow Row(ContributionCampaignEntity c)
        {
            var items = Contributions.Where(x => x.CampaignId == c.Id).ToList();
            return new ContributionCampaignRow(c.Id, c.Name, c.Description, c.StartDate, c.EndDate, c.TargetAmount,
                "bqt", c.CreatedAt, items.Sum(x => x.Amount), items.Count,
                items.Select(x => x.HouseholdId).Distinct().Count());
        }
    }
}

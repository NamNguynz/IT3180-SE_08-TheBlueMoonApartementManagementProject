using BlueMoonApartementManagementConsole.Infrastructure.FileStorage;
using BlueMoonApartementManagementConsole.Models;
using BlueMoonApartementManagementConsole.Models.DTOs;
using BlueMoonApartementManagementConsole.Models.Entities;
using BlueMoonApartementManagementConsole.Repositories;

namespace BlueMoonApartementManagementConsole.Services;

/// <summary>
/// Đợt đóng góp tự nguyện (PBI-012, AC-008, AC-009).
///
/// Khác kỳ thu ở chỗ: đợt không tạo khoản phải thu cho hộ nào, nên không có "còn thiếu", không có công nợ.
/// Hộ nào đóng thì Kế toán hoặc BQT ghi một lần đóng góp; kết quả của đợt là tổng tiền, số lần và số hộ đã đóng.
///
/// Tạo đợt (chỉ BQT): tên bắt buộc và không trùng (không phân biệt hoa thường), có ngày bắt đầu và kết thúc,
/// ngày kết thúc không trước ngày bắt đầu và không trước hôm nay (không tạo đợt đã kết thúc),
/// mục tiêu nếu có phải là số đồng nguyên lớn hơn 0. Sai thì từ chối, không lưu gì (AC-009).
///
/// Ghi nhận một lần đóng góp (Kế toán hoặc BQT):
///   1. Kiểm dữ liệu nhập giống lần nộp tiền: phương thức, số tiền &gt; 0 và là đồng nguyên, thời điểm nhận
///      không sau hiện tại, chuyển khoản phải có mã giao dịch / nội dung, và phải có ảnh minh chứng.
///   2. Đợt phải tồn tại; ngày nhận tiền (giờ Việt Nam) phải nằm trong thời gian của đợt; hộ phải tồn tại.
///   3. Lưu ảnh, rồi lưu lần đóng góp, rồi ghi nhật ký. Không có trần số tiền vì không có số phải thu.
/// </summary>
public sealed class ContributionService(
    IContributionRepository repo,
    IAuditService audit,
    IPaymentProofStore proofs,
    TimeProvider clock) : IContributionService
{
    private static readonly TimeSpan VietnamOffset = TimeSpan.FromHours(7);

    // Cho phép đồng hồ máy người nhập nhanh hơn máy chủ một chút khi nhập "vừa nhận tiền" (như PaymentService)
    private static readonly TimeSpan ClockSkew = TimeSpan.FromMinutes(5);

    public async Task<IReadOnlyList<ContributionCampaignResponse>> GetCampaignsAsync(CancellationToken ct = default)
    {
        var today = Today();
        return (await repo.GetCampaignsAsync(ct)).Select(row => Map(row, today)).ToList();
    }

    public async Task<ContributionCampaignDetailResponse?> GetCampaignAsync(int campaignId, CancellationToken ct = default)
    {
        var row = await repo.GetCampaignAsync(campaignId, ct);
        if (row is null)
            return null;

        var contributions = (await repo.GetContributionsAsync(campaignId, ct)).Select(Map).ToList();
        return new ContributionCampaignDetailResponse(Map(row, Today()), contributions);
    }

    public async Task<FeeItemOperationResult<ContributionCampaignResponse>> CreateCampaignAsync(
        int actorId, string actorName, CreateContributionCampaignRequest request, CancellationToken ct = default)
    {
        var name = NormalizeOptional(request.Name);
        var error = ValidateCampaign(name, request);
        if (error is not null)
            return new(FeeItemStatus.Invalid, Message: error);

        var duplicate = $"Đã có đợt đóng góp tên \"{name}\". Hãy đặt tên khác.";
        if (await repo.NameExistsAsync(name!, ct))
            return new(FeeItemStatus.Conflict, Message: duplicate);

        var campaign = new ContributionCampaignEntity
        {
            Name = name!,
            Description = NormalizeOptional(request.Description),
            StartDate = request.StartDate!.Value,
            EndDate = request.EndDate!.Value,
            TargetAmount = request.TargetAmount,
            CreatedById = actorId,
            CreatedAt = clock.GetUtcNow()
        };
        // Hai người tạo cùng tên cùng lúc: unique index chặn người sau
        if (!await repo.AddCampaignAsync(campaign, ct))
            return new(FeeItemStatus.Conflict, Message: duplicate);

        var target = campaign.TargetAmount is { } amount ? $", mục tiêu {PaymentService.Money(amount)} đ" : string.Empty;
        await audit.LogAsync(AuditAction.CreateContributionCampaign, actorName, actorId, campaign.Id.ToString(),
            $"Tạo đợt đóng góp \"{campaign.Name}\" ({Date(campaign.StartDate)} – {Date(campaign.EndDate)}{target})", ct);

        var row = (await repo.GetCampaignAsync(campaign.Id, ct))!;
        return new(FeeItemStatus.Success, Map(row, Today()));
    }

    public async Task<FeeItemOperationResult<RecordContributionResponse>> RecordAsync(
        int actorId, string actorName, int campaignId, RecordContributionRequest request,
        PaymentProofUpload? proof, CancellationToken ct = default)
    {
        // Bước 1: dữ liệu nhập, kể cả ảnh minh chứng (bắt buộc khi ghi tay)
        var error = ValidateContribution(request)
            ?? (proof is null || proof.Length <= 0
                ? "Vui lòng đính kèm ảnh minh chứng khi ghi nhận đóng góp."
                : PaymentProofRules.Validate(proof));
        if (error is not null)
            return Invalid(error);

        // Bước 2: đợt, thời gian của đợt và hộ
        var campaign = await repo.GetCampaignAsync(campaignId, ct);
        if (campaign is null)
            return new(FeeItemStatus.NotFound, Message: "Không tìm thấy đợt đóng góp.");

        var day = DateOnly.FromDateTime(request.ContributedAt.ToOffset(VietnamOffset).DateTime);
        if (day < campaign.StartDate || day > campaign.EndDate)
            return Invalid($"Ngày nhận tiền phải nằm trong thời gian của đợt " +
                           $"({Date(campaign.StartDate)} – {Date(campaign.EndDate)}).");

        var household = await repo.GetHouseholdAsync(request.HouseholdId, ct);
        if (household is null)
            return Invalid("Không tìm thấy hộ đã chọn.");

        // Bước 3: lưu ảnh trước, rồi lưu lần đóng góp; DB lỗi thì xóa ảnh để không để lại rác
        string storedName;
        try
        {
            storedName = await proofs.SaveAsync(proof!, ct);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidOperationException)
        {
            return Invalid("Không lưu được ảnh minh chứng. Vui lòng thử lại.");
        }

        var contribution = new ContributionEntity
        {
            CampaignId = campaign.Id,
            HouseholdId = household.Id,
            Amount = request.Amount,
            // Cột timestamptz chỉ nhận offset 0 (Npgsql); đổi về UTC, giữ nguyên thời điểm
            ContributedAt = request.ContributedAt.ToUniversalTime(),
            Method = request.Method!.Value,
            Reference = NormalizeOptional(request.Reference),
            ContributorName = NormalizeOptional(request.ContributorName),
            Note = NormalizeOptional(request.Note),
            ProofImagePath = storedName,
            RecordedById = actorId,
            RecordedAt = clock.GetUtcNow()
        };
        try
        {
            await repo.AddContributionAsync(contribution, ct);
        }
        catch
        {
            await proofs.DeleteAsync(storedName, ct);
            throw;
        }

        await audit.LogAsync(AuditAction.RecordContribution, actorName, actorId, contribution.Id.ToString(),
            $"Biên nhận {ReceiptNumber(contribution.Id)}: hộ {household.HouseholdNumber} đóng góp đợt \"{campaign.Name}\", " +
            $"{PaymentService.Money(contribution.Amount)} đ ({PaymentLabels.Label(contribution.Method)})", ct);

        var detail = (await GetCampaignAsync(campaign.Id, ct))!;
        return new(FeeItemStatus.Success, new RecordContributionResponse(
            detail.Contributions.Single(c => c.Id == contribution.Id), detail));
    }

    public async Task<(Stream Stream, string ContentType)?> GetProofAsync(int contributionId, CancellationToken ct = default)
    {
        var storedName = await repo.GetProofPathAsync(contributionId, ct);
        return storedName is null ? null : await proofs.OpenAsync(storedName, ct);
    }

    // ---- Quy tắc ----

    private string? ValidateCampaign(string? name, CreateContributionCampaignRequest request)
    {
        if (name is null)
            return "Hãy nhập tên đợt đóng góp.";
        if (name.Length > 200)
            return "Tên đợt đóng góp không được dài quá 200 ký tự.";
        if (request.Description?.Trim().Length > 1000)
            return "Nội dung đợt đóng góp không được dài quá 1000 ký tự.";
        if (request.StartDate is null || request.EndDate is null)
            return "Hãy nhập ngày bắt đầu và ngày kết thúc của đợt.";
        if (request.EndDate < request.StartDate)
            return "Ngày kết thúc không được trước ngày bắt đầu.";
        if (request.EndDate < Today())
            return "Ngày kết thúc đã qua. Không tạo đợt đóng góp đã kết thúc.";
        if (request.TargetAmount is { } target && (target <= 0 || target != decimal.Truncate(target)))
            return "Mục tiêu quyên góp phải là số đồng nguyên lớn hơn 0 (để trống nếu không đặt mục tiêu).";
        return null;
    }

    private string? ValidateContribution(RecordContributionRequest request)
    {
        if (request.Method is null)
            return "Hãy chọn phương thức thanh toán.";
        if (request.Amount <= 0)
            return "Số tiền đóng góp phải lớn hơn 0.";
        if (request.Amount != decimal.Truncate(request.Amount))
            return "Số tiền đóng góp phải là số đồng nguyên.";
        if (request.ContributedAt == default)
            return "Hãy nhập thời điểm nhận tiền.";
        if (request.ContributedAt > clock.GetUtcNow() + ClockSkew)
            return "Thời điểm nhận tiền không được sau thời điểm hiện tại.";
        if (request.Method == PaymentMethod.ChuyenKhoan && NormalizeOptional(request.Reference) is null)
            return "Chuyển khoản phải có mã giao dịch hoặc nội dung chuyển khoản để đối chiếu.";
        return null;
    }

    /// <summary>Đợt sắp diễn ra / đang diễn ra / đã kết thúc so với ngày hôm nay, gồm cả hai đầu.</summary>
    public static ContributionCampaignStatus StatusOf(DateOnly startDate, DateOnly endDate, DateOnly today) =>
        today < startDate ? ContributionCampaignStatus.SapDienRa
        : today > endDate ? ContributionCampaignStatus.DaKetThuc
        : ContributionCampaignStatus.DangDienRa;

    public static string ReceiptNumber(int contributionId) => $"DG-{contributionId:D6}";

    /// <summary>URL tải ảnh minh chứng qua API được bảo vệ (không trả đường dẫn file vật lý).</summary>
    public static string ProofUrl(int contributionId) => $"/api/dong-gop/ghi-nhan/{contributionId}/anh-minh-chung";

    private DateOnly Today() => DateOnly.FromDateTime(clock.GetUtcNow().ToOffset(VietnamOffset).DateTime);

    private static string Date(DateOnly date) => date.ToString("dd/MM/yyyy");

    private static string? NormalizeOptional(string? value) =>
        string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    private static FeeItemOperationResult<RecordContributionResponse> Invalid(string message) =>
        new(FeeItemStatus.Invalid, Message: message);

    // ---- Map ----

    private static ContributionCampaignResponse Map(ContributionCampaignRow row, DateOnly today) =>
        new(row.Id, row.Name, row.Description, row.StartDate, row.EndDate, row.TargetAmount,
            StatusOf(row.StartDate, row.EndDate, today), row.TotalAmount, row.ContributionCount, row.HouseholdCount,
            row.CreatedBy, row.CreatedAt);

    private static ContributionResponse Map(ContributionEntity c) =>
        new(c.Id, ReceiptNumber(c.Id), c.HouseholdId, c.Household.HouseholdNumber, c.Household.Apartment.Code,
            c.Amount, c.ContributedAt, c.Method, c.Reference, c.ContributorName, c.Note,
            c.ProofImagePath is null ? null : ProofUrl(c.Id),
            c.RecordedBy.Username, c.RecordedAt);
}

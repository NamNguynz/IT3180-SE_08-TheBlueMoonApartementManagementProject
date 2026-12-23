using BlueMoonApartementManagementConsole.Models;
using BlueMoonApartementManagementConsole.Models.DTOs;
using BlueMoonApartementManagementConsole.Models.Entities;
using BlueMoonApartementManagementConsole.Models.Enums;
using BlueMoonApartementManagementConsole.Repositories;

namespace BlueMoonApartementManagementConsole.Services;

public sealed class ResidentPortalService(
    IResidentPortalRepository repo,
    IResidentPeriodAccessService periodAccess,
    IAuditService audit,
    INotificationPublisher notifications,
    TimeProvider clock) : IResidentPortalService
{
    public async Task<ResidentHouseholdResponse?> GetMyHouseholdAsync(int userId, CancellationToken ct = default)
    {
        var resident = await repo.GetResidentByUserIdAsync(userId, ct);
        if (resident?.Household is not { } household)
            return null;

        var members = household.Residents
            .OrderByDescending(r => r.Relationship == ResidentRelationship.ChuHo)
            .ThenBy(r => r.Id)
            .Select(r => new ResidentMemberResponse(
                r.Id,
                r.FullName,
                r.Relationship,
                r.Gender,
                VietnamDate(r.DateOfBirth),
                MaskIdentityNumber(r.IdentityNumber),
                r.ResidenceStatus,
                r.Relationship == ResidentRelationship.ChuHo))
            .ToList();

        return new ResidentHouseholdResponse(
            household.Id,
            household.HouseholdNumber,
            household.Apartment?.Code ?? string.Empty,
            household.Apartment?.Building?.Name ?? string.Empty,
            members);
    }

    /// <summary>
    /// Trang chủ cư dân: căn hộ đang ở (theo hộ khẩu) gộp với các căn có quyền sở hữu/thuê còn hiệu lực.
    /// Quyền sở hữu không sinh khoản thu; chỉ để hiển thị và đối chiếu.
    /// </summary>
    public async Task<ResidentHomeResponse?> GetMyHomeAsync(int userId, CancellationToken ct = default)
    {
        var resident = await repo.GetResidentByUserIdAsync(userId, ct);
        if (resident is null)
            return null;

        var apartments = new Dictionary<int, ResidentHomeApartmentResponse>();
        if (resident.Household?.Apartment is { } living)
        {
            apartments[living.Id] = new(living.Id, living.Code, living.Building?.Name ?? string.Empty,
                living.Floor, living.Area, living.Status, IsResiding: true, OwnershipRole: null);
        }

        foreach (var ownership in await repo.GetActiveOwnershipsByResidentAsync(resident.Id, ct))
        {
            var apartment = ownership.Apartment;
            apartments[apartment.Id] = apartments.TryGetValue(apartment.Id, out var existing)
                ? existing with { OwnershipRole = ownership.Role }
                : new(apartment.Id, apartment.Code, apartment.Building?.Name ?? string.Empty,
                    apartment.Floor, apartment.Area, apartment.Status, IsResiding: false, ownership.Role);
        }

        return new ResidentHomeResponse(resident.FullName,
            apartments.Values
                .OrderByDescending(a => a.IsResiding)
                .ThenBy(a => a.Code)
                .ToList());
    }

    public async Task<ProfileOperationResult<ResidentClaimResponse>> SubmitLinkClaimAsync(
        int userId, string actorName, SubmitResidentClaimRequest request, CancellationToken ct = default)
    {
        var householdNumber = request.HouseholdNumber?.Trim() ?? string.Empty;
        var fullName = request.FullName?.Trim() ?? string.Empty;

        if (householdNumber.Length == 0)
            return Invalid("Số hộ khẩu là bắt buộc.");
        if (fullName.Length == 0)
            return Invalid("Họ tên là bắt buộc.");
        if (request.DateOfBirth == default)
            return Invalid("Ngày sinh là bắt buộc.");

        if (await repo.UserHasResidentAsync(userId, ct))
            return Conflict("Tài khoản đã được liên kết với một nhân khẩu.");
        if (await repo.HasPendingClaimAsync(userId, ct))
            return Conflict("Bạn đã có yêu cầu đang chờ duyệt.");

        var household = await repo.GetHouseholdByNumberAsync(householdNumber, ct);

        var dateOfBirth = VietnamDate(request.DateOfBirth);
        var matches = household?.Residents
            .Where(r => r.ResidenceStatus != ResidenceStatus.DaChuyenDi)
            .Where(r => string.Equals(r.FullName.Trim(), fullName, StringComparison.OrdinalIgnoreCase))
            .Where(r => VietnamDate(r.DateOfBirth) == dateOfBirth)
            .ToList() ?? [];

        if (matches.Count == 1 && matches[0].UserId is not null)
            return Conflict("Nhân khẩu này đã được liên kết với tài khoản khác.");
        var resident = matches.Count == 1 ? matches[0] : null;

        var claim = new ResidentClaimEntity
        {
            UserId = userId,
            // Không khớp duy nhất thì vẫn gửi để BQT kiểm tra và ghi chú điều chỉnh.
            ResidentId = resident?.Id,
            HouseholdId = household?.Id,
            Kind = ResidentClaimKind.LienKet,
            Status = ResidentClaimStatus.ChoDuyet,
            ProposedFullName = fullName,
            ProposedHouseholdNumber = householdNumber,
            // Ngày lịch lưu nửa đêm UTC (như ApartmentProfileService.NormalizeDate): Npgsql chỉ nhận offset 0.
            ProposedDateOfBirth = new DateTimeOffset(dateOfBirth.ToDateTime(TimeOnly.MinValue), TimeSpan.Zero),
            Note = Normalize(request.Note),
            CreatedAt = clock.GetUtcNow()
        };
        await repo.AddClaimAsync(claim, ct);
        await repo.SaveChangesAsync(ct);

        await audit.LogAsync(AuditAction.SubmitResidentClaim, actorName, userId, claim.Id.ToString(),
            $"Gửi yêu cầu liên kết tài khoản với hộ {householdNumber}", ct);
        await notifications.NotifyManagementBoardAsync(
            "Yêu cầu xác thực hồ sơ cư dân",
            $"Tài khoản {actorName} gửi yêu cầu liên kết với hộ {householdNumber}. Vào mục Duyệt liên kết cư dân để xử lý.",
            userId, ct);

        var saved = await repo.GetClaimByIdAsync(claim.Id, ct);
        return new(ProfileStatus.Success, Map(saved ?? claim));
    }

    public async Task<ProfileOperationResult<ResidentClaimResponse>> SubmitNewResidentClaimAsync(
        int userId, string actorName, SubmitNewResidentClaimRequest request, CancellationToken ct = default)
    {
        var householdNumber = request.HouseholdNumber?.Trim() ?? string.Empty;
        var fullName = request.FullName?.Trim() ?? string.Empty;
        var gender = request.Gender?.Trim() ?? string.Empty;

        if (householdNumber.Length == 0)
            return Invalid("Số hộ khẩu là bắt buộc.");
        if (fullName.Length == 0)
            return Invalid("Họ tên là bắt buộc.");
        if (request.DateOfBirth == default)
            return Invalid("Ngày sinh là bắt buộc.");
        if (gender.Length == 0)
            return Invalid("Giới tính là bắt buộc.");

        if (await repo.UserHasResidentAsync(userId, ct))
            return Conflict("Tài khoản đã được liên kết với một nhân khẩu.");
        if (await repo.HasPendingClaimAsync(userId, ct))
            return Conflict("Bạn đã có yêu cầu đang chờ duyệt.");

        var household = await repo.GetHouseholdByNumberAsync(householdNumber, ct);
        if (household is null)
            return Invalid("Số hộ khẩu không tồn tại.");

        var dateOfBirth = VietnamDate(request.DateOfBirth);
        if (household.Residents.Any(r =>
                r.ResidenceStatus != ResidenceStatus.DaChuyenDi
                && string.Equals(r.FullName.Trim(), fullName, StringComparison.OrdinalIgnoreCase)
                && VietnamDate(r.DateOfBirth) == dateOfBirth))
            return Conflict("Hộ đã có nhân khẩu trùng họ tên và ngày sinh.");

        var relationship = request.Relationship ?? ResidentRelationship.Khac;
        if (relationship == ResidentRelationship.ChuHo
            && household.Residents.Any(r => r.Relationship == ResidentRelationship.ChuHo
                                            && r.ResidenceStatus != ResidenceStatus.DaChuyenDi))
            return Conflict("Hộ đã có chủ hộ; hãy chọn quan hệ khác.");

        var claim = new ResidentClaimEntity
        {
            UserId = userId,
            HouseholdId = household.Id,
            Kind = ResidentClaimKind.TaoMoi,
            Status = ResidentClaimStatus.ChoDuyet,
            ProposedFullName = fullName,
            ProposedDateOfBirth = new DateTimeOffset(dateOfBirth.ToDateTime(TimeOnly.MinValue), TimeSpan.Zero),
            ProposedGender = gender,
            ProposedRelationship = relationship,
            Note = Normalize(request.Note),
            CreatedAt = clock.GetUtcNow()
        };
        await repo.AddClaimAsync(claim, ct);
        await repo.SaveChangesAsync(ct);

        await audit.LogAsync(AuditAction.SubmitResidentClaim, actorName, userId, claim.Id.ToString(),
            $"Gửi yêu cầu khai báo nhân khẩu mới tại hộ {householdNumber}", ct);
        await notifications.NotifyManagementBoardAsync(
            "Yêu cầu xác thực hồ sơ cư dân",
            $"Tài khoản {actorName} gửi yêu cầu khai báo nhân khẩu mới tại hộ {householdNumber}. Vào mục Duyệt liên kết cư dân để xử lý.",
            userId, ct);

        var saved = await repo.GetClaimByIdAsync(claim.Id, ct);
        return new(ProfileStatus.Success, Map(saved ?? claim));
    }

    public async Task<IReadOnlyList<ResidentClaimResponse>> GetMyClaimsAsync(
        int userId, CancellationToken ct = default) =>
        (await repo.GetClaimsByUserAsync(userId, ct)).Select(Map).ToList();

    /// <summary>
    /// PBI-017: các kỳ thu của hộ mình, gồm từng khoản, đơn giá, cơ sở tính và số còn thiếu.
    /// Người đã chuyển đi chỉ thấy các kỳ trước khi chuyển (G5-14, cùng quy tắc với chứng từ và mã QR).
    /// </summary>
    public async Task<IReadOnlyList<ResidentDueResponse>> GetMyDuesAsync(
        int userId, CancellationToken ct = default)
    {
        var access = await periodAccess.GetAsync(userId, ct);
        if (access is null)
            return [];

        var receivables = (await repo.GetReceivablesByHouseholdAsync(access.HouseholdId, ct))
            .Where(r => access.CanSee(r.BillingPeriodItem.BillingPeriod.ChargeDate))
            .ToList();
        var payments = await repo.GetPaymentsByHouseholdAsync(access.HouseholdId, ct);
        var paidByPeriod = payments
            .GroupBy(p => p.BillingPeriodId)
            .ToDictionary(g => g.Key, g => g.Sum(p => p.Amount));

        // Gom theo id, không theo đối tượng: dữ liệu đọc không theo dõi nên mỗi khoản mang một bản sao riêng của kỳ,
        // gom theo đối tượng sẽ tách một kỳ có nhiều khoản thành nhiều thẻ
        return receivables
            .GroupBy(r => r.BillingPeriodItem.BillingPeriodId)
            .Select(group =>
            {
                var period = group.First().BillingPeriodItem.BillingPeriod;
                var lines = group
                    .GroupBy(r => r.BillingPeriodItemId)
                    .Select(itemGroup =>
                    {
                        var item = itemGroup.First().BillingPeriodItem;
                        return new ResidentDueLineResponse(
                            item.FeeItemId,
                            item.FeeItem.Code,
                            item.FeeItem.Name,
                            item.FeeItem.CalculationBasis,
                            itemGroup.Sum(r => r.Quantity),
                            itemGroup.Max(r => r.Rate),
                            itemGroup.Sum(r => r.Amount),
                            itemGroup.First().RateSource);
                    })
                    .OrderBy(line => line.Name, StringComparer.Create(System.Globalization.CultureInfo.GetCultureInfo("vi-VN"), true))
                    .ToList();

                var totalDue = lines.Sum(l => l.Amount);
                var totalPaid = paidByPeriod.GetValueOrDefault(period.Id);
                var status = totalPaid <= 0
                    ? PaymentStatus.ChuaNop
                    : totalPaid >= totalDue ? PaymentStatus.DaNopDu : PaymentStatus.NopMotPhan;

                return new ResidentDueResponse(
                    period.Id, period.Year, period.Month, period.Kind, period.DueDate, period.CreatedAt,
                    totalDue, totalPaid, Math.Max(totalDue - totalPaid, 0), status, lines);
            })
            .OrderByDescending(d => d.Year)
            .ThenByDescending(d => d.Month)
            .ThenByDescending(d => d.BillingPeriodId)
            .ToList();
    }

    /// <summary>
    /// PBI-018: lịch sử các lần nộp đã được Kế toán xác nhận của hộ mình.
    /// Người đã chuyển đi chỉ thấy lần nộp của các kỳ trước khi chuyển (G5-14).
    /// </summary>
    public async Task<IReadOnlyList<ResidentPaymentResponse>> GetMyPaymentHistoryAsync(
        int userId, CancellationToken ct = default)
    {
        var access = await periodAccess.GetAsync(userId, ct);
        if (access is null)
            return [];

        var payments = await repo.GetPaymentsByHouseholdAsync(access.HouseholdId, ct);
        return payments
            .Where(p => access.CanSee(p.BillingPeriod.ChargeDate))
            .Select(p => new ResidentPaymentResponse(
                p.Id, p.BillingPeriod.Year, p.BillingPeriod.Month, p.BillingPeriod.Kind, p.Amount,
                p.PaidAt, p.RecordedAt, p.Method, p.Reference, p.Note))
            .ToList();
    }

    public async Task<IReadOnlyList<ResidentClaimResponse>> GetPendingClaimsAsync(
        CancellationToken ct = default) =>
        (await repo.GetPendingClaimsAsync(ct)).Select(Map).ToList();

    public async Task<ProfileOperationResult<ResidentClaimResponse>> ApproveAsync(
        int actorId, string actorName, int claimId, ReviewResidentClaimRequest request, CancellationToken ct = default)
    {
        var claim = await repo.GetClaimByIdAsync(claimId, ct);
        var invalid = ValidatePending(claim);
        if (invalid is not null)
            return invalid;

        if (await repo.UserHasResidentAsync(claim!.UserId, ct))
            return Conflict("Tài khoản đã được liên kết với nhân khẩu khác.");

        if (claim.Kind == ResidentClaimKind.TaoMoi)
        {
            var household = claim.Household;
            if (household is null)
                return Invalid("Hộ gia đình của yêu cầu không còn tồn tại.");

            var relationship = claim.ProposedRelationship ?? ResidentRelationship.Khac;
            if (relationship == ResidentRelationship.ChuHo
                && household.Residents.Any(r => r.Relationship == ResidentRelationship.ChuHo
                                                && r.ResidenceStatus != ResidenceStatus.DaChuyenDi))
                return Conflict("Hộ đã có chủ hộ; không thể thêm chủ hộ thứ hai.");

            var resident = new ResidentEntity
            {
                HouseholdId = household.Id,
                FullName = claim.ProposedFullName,
                DateOfBirth = claim.ProposedDateOfBirth,
                Gender = claim.ProposedGender ?? "Khác",
                Relationship = relationship,
                ResidenceStatus = ResidenceStatus.ThuongTru,
                UserId = claim.UserId
            };
            household.Residents.Add(resident);
            claim.Resident = resident;
        }
        else
        {
            if (claim.Resident is null)
                return Invalid("Yêu cầu chưa khớp với nhân khẩu nào; hãy từ chối kèm ghi chú để cư dân gửi lại.");
            claim.Resident.UserId = claim.UserId;
        }

        claim.Status = ResidentClaimStatus.ChapNhan;
        claim.ReviewedById = actorId;
        claim.ReviewedAt = clock.GetUtcNow();
        claim.ReviewNote = Normalize(request.Note);
        await repo.SaveChangesAsync(ct);

        var detail = claim.Kind == ResidentClaimKind.TaoMoi
            ? $"Duyệt tạo hồ sơ nhân khẩu cho tài khoản {claim.User.Username} tại hộ {claim.Household?.HouseholdNumber}"
            : $"Duyệt liên kết tài khoản {claim.User.Username} với nhân khẩu #{claim.ResidentId}";
        await audit.LogAsync(AuditAction.ApproveResidentClaim, actorName, actorId, claim.Id.ToString(), detail, ct);

        // Hộ biết khi có tài khoản được xác nhận gắn với hộ mình
        var householdId = claim.HouseholdId ?? claim.Resident?.HouseholdId;
        if (householdId is { } targetHouseholdId)
        {
            await notifications.NotifyHouseholdAsync(
                targetHouseholdId,
                "Yêu cầu hồ sơ cư dân đã được duyệt",
                $"Tài khoản {claim.User.Username} đã được Ban quản trị xác nhận gắn với hộ của bạn.",
                actorId, ct);
        }

        return new(ProfileStatus.Success, Map(claim));
    }

    public async Task<ProfileOperationResult<ResidentClaimResponse>> RejectAsync(
        int actorId, string actorName, int claimId, ReviewResidentClaimRequest request, CancellationToken ct = default)
    {
        var claim = await repo.GetClaimByIdAsync(claimId, ct);
        var invalid = ValidatePending(claim);
        if (invalid is not null)
            return invalid;

        claim!.Status = ResidentClaimStatus.TuChoi;
        claim.ReviewedById = actorId;
        claim.ReviewedAt = clock.GetUtcNow();
        claim.ReviewNote = Normalize(request.Note);
        await repo.SaveChangesAsync(ct);

        await audit.LogAsync(AuditAction.RejectResidentClaim, actorName, actorId, claim.Id.ToString(),
            claim.Kind == ResidentClaimKind.TaoMoi
                ? $"Từ chối khai báo nhân khẩu mới của tài khoản {claim.User.Username} tại hộ {claim.Household?.HouseholdNumber}"
                : $"Từ chối liên kết tài khoản {claim.User.Username} với nhân khẩu #{claim.ResidentId}", ct);

        return new(ProfileStatus.Success, Map(claim));
    }

    private static ProfileOperationResult<ResidentClaimResponse>? ValidatePending(ResidentClaimEntity? claim)
    {
        if (claim is null)
            return new(ProfileStatus.NotFound, Message: "Không tìm thấy yêu cầu.");
        if (claim.Status != ResidentClaimStatus.ChoDuyet)
            return new(ProfileStatus.Conflict, Message: "Yêu cầu đã được xử lý.");
        if (claim.Kind == ResidentClaimKind.LienKet && claim.Resident?.UserId is not null)
            return new(ProfileStatus.Conflict, Message: "Nhân khẩu đã được liên kết với tài khoản khác.");
        return null;
    }

    private static ResidentClaimResponse Map(ResidentClaimEntity claim) =>
        new(claim.Id,
            claim.User?.Username ?? string.Empty,
            claim.Kind,
            claim.Status,
            claim.Resident?.Household?.HouseholdNumber ?? claim.Household?.HouseholdNumber ?? claim.ProposedHouseholdNumber,
            claim.ProposedFullName,
            claim.ProposedDateOfBirth,
            claim.CreatedAt,
            claim.Note,
            claim.ReviewNote);

    /// <summary>
    /// Ngày sinh là ngày lịch, không phải thời điểm. Dữ liệu mới lưu nửa đêm UTC, dữ liệu seed lưu nửa đêm +07,
    /// nên quy về ngày Việt Nam trước khi so sánh/hiển thị để cả hai cách lưu cho cùng một ngày.
    /// </summary>
    private static DateOnly VietnamDate(DateTimeOffset value) =>
        DateOnly.FromDateTime(value.ToOffset(TimeSpan.FromHours(7)).DateTime);

    /// <summary>Che số giấy tờ: giữ 3 ký tự cuối, không trả bản rõ cho cư dân xem thành viên khác.</summary>
    private static string MaskIdentityNumber(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
            return "—";
        var trimmed = value.Trim();
        return trimmed.Length <= 3
            ? new string('•', trimmed.Length)
            : "•••" + trimmed[^3..];
    }

    private static string? Normalize(string? value) =>
        string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    private static ProfileOperationResult<ResidentClaimResponse> Invalid(string message) =>
        new(ProfileStatus.Invalid, Message: message);

    private static ProfileOperationResult<ResidentClaimResponse> Conflict(string message) =>
        new(ProfileStatus.Conflict, Message: message);
}

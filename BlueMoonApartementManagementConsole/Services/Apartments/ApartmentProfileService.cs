using BlueMoonApartementManagementConsole.Models;
using BlueMoonApartementManagementConsole.Models.DTOs;
using BlueMoonApartementManagementConsole.Models.Entities;
using BlueMoonApartementManagementConsole.Repositories;
using Npgsql;
using Microsoft.EntityFrameworkCore;

namespace BlueMoonApartementManagementConsole.Services;


public sealed class ApartmentProfileService(
    IApartmentProfileRepository profiles,
    IAuditService audit,
    TimeProvider clock) : IApartmentProfileService
{
    private const string BuildingNotFoundMessage = "Tòa nhà không tồn tại.";
    public async Task<IReadOnlyList<ApartmentProfileResponse>> GetApartmentsAsync(CancellationToken ct = default) =>
        (await profiles.GetApartmentsAsync(ct)).Select(Map).ToList();

    /// <summary>Trang Danh sách căn hộ: chuẩn hóa trang/kích thước trang rồi ủy quyền cho repository.</summary>
    public Task<PagedResult<ApartmentListRow>> QueryApartmentsAsync(
        ApartmentListQuery query, CancellationToken ct = default) =>
        profiles.QueryApartmentsAsync(query with
        {
            Page = Math.Max(1, query.Page),
            PageSize = ListPageSize.Normalize(query.PageSize)
        }, ct);

    public async Task<ApartmentProfileResponse?> GetApartmentByIdAsync(int id, CancellationToken ct = default)
    {
        var apartment = await profiles.GetApartmentByIdAsync(id, tracking: false, ct);
        return apartment is null ? null : Map(apartment);
    }

    public async Task<ProfileOperationResult<ApartmentProfileResponse>> CreateApartmentAsync(
    int actorId, string actorName, CreateApartmentRequest request, CancellationToken ct = default)
    {
        var code = NormalizeCode(request.Code);
        if (await profiles.ApartmentCodeExistsAsync(code, ct: ct))
            return Conflict<ApartmentProfileResponse>("Mã căn hộ đã tồn tại.");

        var building = await profiles.GetBuildingAsync(request.BuildingId, ct);
        if (building is null)
            return new(ProfileStatus.Invalid, Message: BuildingNotFoundMessage);

        var apartment = new ApartmentEntity
        {
            Code = code,
            Building = building,
            Type = request.Type,
            Floor = request.Floor,
            Area = request.Area,
            BedroomCount = request.BedroomCount,
            Status = request.Status,
            Notes = NormalizeOptional(request.Notes)
        };

        await profiles.AddApartmentAsync(apartment, ct);
        if (!await SaveWithUniqueConflictHandlingAsync(ct))
            return Conflict<ApartmentProfileResponse>("Mã căn hộ đã tồn tại.");

        await audit.LogAsync(AuditAction.CreateApartmentProfile, actorName, actorId,
            apartment.Id.ToString(), $"Tạo hồ sơ căn hộ {apartment.Code} tại {building.Name}", ct);

        return new(ProfileStatus.Success, Map(apartment));
    }

    public async Task<ProfileOperationResult<ApartmentProfileResponse>> UpdateApartmentAsync(
    int actorId, string actorName, int id, UpdateApartmentRequest request, CancellationToken ct = default)
    {
        var apartment = await profiles.GetApartmentByIdAsync(id, tracking: true, ct);
        if (apartment is null)
            return new(ProfileStatus.NotFound);

        var code = NormalizeCode(request.Code);
        if (await profiles.ApartmentCodeExistsAsync(code, id, ct))
            return Conflict<ApartmentProfileResponse>("Mã căn hộ đã tồn tại.");

        var building = await profiles.GetBuildingAsync(request.BuildingId, ct);
        if (building is null)
            return new(ProfileStatus.Invalid, Message: BuildingNotFoundMessage);

        // Ô select trong form cũng đổi được trạng thái: chặn ở đây để không vòng qua luật của PATCH.
        var statusError = await ValidateStatusChangeAsync(id, request.Status, apartment.Status, ct);
        if (statusError is not null)
            return new(ProfileStatus.Conflict, Message: statusError);

        apartment.Code = code;
        apartment.Building = building;
        apartment.Type = request.Type;
        apartment.Floor = request.Floor;
        apartment.Area = request.Area;
        apartment.BedroomCount = request.BedroomCount;
        apartment.Status = request.Status;
        apartment.Notes = NormalizeOptional(request.Notes);

        if (!await SaveWithUniqueConflictHandlingAsync(ct))
            return Conflict<ApartmentProfileResponse>("Mã căn hộ đã tồn tại.");

        await audit.LogAsync(AuditAction.UpdateApartmentProfile, actorName, actorId,
            apartment.Id.ToString(), $"Cập nhật hồ sơ căn hộ {apartment.Code}", ct);

        return new(ProfileStatus.Success, Map(apartment));
    }

    /// <summary>Đổi riêng trạng thái căn hộ, dùng cho thao tác kéo thả trên trang Hồ sơ căn hộ.</summary>
    public async Task<ProfileOperationResult<ApartmentProfileResponse>> UpdateApartmentStatusAsync(
        int actorId, string actorName, int id, UpdateApartmentStatusRequest request, CancellationToken ct = default)
    {
        var apartment = await profiles.GetApartmentByIdAsync(id, tracking: true, ct);
        if (apartment is null)
            return new(ProfileStatus.NotFound);

        var previous = apartment.Status;
        if (previous == request.Status)
            return new(ProfileStatus.Success, Map(apartment));

        var statusError = await ValidateStatusChangeAsync(id, request.Status, previous, ct);
        if (statusError is not null)
            return new(ProfileStatus.Conflict, Message: statusError);

        apartment.Status = request.Status;
        await profiles.SaveChangesAsync(ct);

        await audit.LogAsync(AuditAction.UpdateApartmentStatus, actorName, actorId,
            apartment.Id.ToString(),
            $"Đổi trạng thái căn hộ {apartment.Code}: {ApartmentStatusLabels.LabelOf(previous)} → {ApartmentStatusLabels.LabelOf(request.Status)}",
            ct);

        return new(ProfileStatus.Success, Map(apartment));
    }

    public async Task<HouseholdProfileResponse?> GetHouseholdByIdAsync(int id, CancellationToken ct = default)
    {
        var household = await profiles.GetHouseholdByIdAsync(id, ct);
        return household is null ? null : Map(household);
    }

    public async Task<ProfileOperationResult<HouseholdProfileResponse>> CreateHouseholdAsync(
        int actorId, string actorName, int apartmentId, CreateHouseholdRequest request, CancellationToken ct = default)
    {
        if (await profiles.GetApartmentByIdAsync(apartmentId, tracking: false, ct) is null)
            return new(ProfileStatus.NotFound);

        if (request.RegisteredAt == default)
            return new(ProfileStatus.Invalid, Message: "Ngày lập hộ khẩu là bắt buộc.");

        if (await profiles.GetHouseholdByApartmentIdAsync(apartmentId, ct) is not null)
            return Conflict<HouseholdProfileResponse>("Căn hộ đã có hồ sơ hộ gia đình.");

        var number = NormalizeRequired(request.HouseholdNumber);
        if (await profiles.HouseholdNumberExistsAsync(number, ct: ct))
            return Conflict<HouseholdProfileResponse>("Số hộ khẩu đã tồn tại.");

        var validation = await ValidateResidentsAsync(request.Residents, null, ct);
        if (validation is not null)
            return new(ProfileStatus.Invalid, Message: validation);

        var residents = request.Residents.Select(CreateResident).ToList();
        var headError = ValidateSingleHead(residents);
        if (headError is not null)
            return new(ProfileStatus.Invalid, Message: headError);
        var head = residents.Single(r => r.Relationship == ResidentRelationship.ChuHo);

        var household = new HouseholdEntity
        {
            ApartmentId = apartmentId,
            HouseholdNumber = number,
            HeadName = head.FullName,
            HouseNumber = NormalizeRequired(request.HouseNumber),
            RegisteredAt = NormalizeDate(request.RegisteredAt),
            Residents = residents
        };

        await profiles.AddHouseholdAsync(household, ct);
        if (!await SaveWithUniqueConflictHandlingAsync(ct))
            return Conflict<HouseholdProfileResponse>("Số hộ khẩu hoặc số giấy tờ đã tồn tại.");

        await audit.LogAsync(AuditAction.CreateHouseholdProfile, actorName, actorId,
            household.Id.ToString(), $"Tạo hộ khẩu {household.HouseholdNumber} cho căn hộ {apartmentId}", ct);

        return new(ProfileStatus.Success, Map(household));
    }

    public async Task<ProfileOperationResult<HouseholdProfileResponse>> UpdateHouseholdAsync(
        int actorId, string actorName, int id, UpdateHouseholdRequest request, CancellationToken ct = default)
    {
        var household = await profiles.GetHouseholdByIdAsync(id, ct);
        if (household is null)
            return new(ProfileStatus.NotFound);

        if (request.RegisteredAt == default)
            return new(ProfileStatus.Invalid, Message: "Ngày lập hộ khẩu là bắt buộc.");

        var number = NormalizeRequired(request.HouseholdNumber);
        if (await profiles.HouseholdNumberExistsAsync(number, id, ct))
            return Conflict<HouseholdProfileResponse>("Số hộ khẩu đã tồn tại.");

        var validation = await ValidateResidentsAsync(request.Residents, household, ct);
        if (validation is not null)
            return new(ProfileStatus.Invalid, Message: validation);

        household.HouseholdNumber = number;
        household.HouseNumber = NormalizeRequired(request.HouseNumber);
        household.RegisteredAt = NormalizeDate(request.RegisteredAt);

        foreach (var requestResident in request.Residents)
        {
            if (requestResident.Id is int residentId)
            {
                var existing = household.Residents.Single(r => r.Id == residentId);
                UpdateResident(existing, requestResident);
            }
            else
            {
                household.Residents.Add(CreateResident(requestResident));
            }
        }

        // Chủ hộ là một nhân khẩu; tên chủ hộ chỉ là bản chụp để báo cáo cũ tiếp tục chạy.
        var headError = ValidateSingleHead(household.Residents);
        if (headError is not null)
            return new(ProfileStatus.Invalid, Message: headError);
        household.HeadName = household.Residents.Single(r => r.Relationship == ResidentRelationship.ChuHo).FullName;

        if (!await SaveWithUniqueConflictHandlingAsync(ct))
            return Conflict<HouseholdProfileResponse>("Số hộ khẩu hoặc số giấy tờ đã tồn tại.");

        await audit.LogAsync(AuditAction.UpdateHouseholdProfile, actorName, actorId,
            household.Id.ToString(), $"Cập nhật hộ khẩu {household.HouseholdNumber}", ct);

        return new(ProfileStatus.Success, Map(household));
    }

    public async Task<IReadOnlyList<ApartmentOwnershipResponse>> GetOwnershipsAsync(
        int apartmentId, CancellationToken ct = default) =>
        (await profiles.GetOwnershipsAsync(apartmentId, ct)).Select(Map).ToList();

    /// <summary>
    /// Ghi nhận một nhân khẩu là chủ sở hữu/người thuê của căn hộ. Quyền này độc lập với hộ khẩu nơi ở:
    /// không tạo khoản thu và không đổi hộ của nhân khẩu. Mỗi người chỉ có một quyền đang hiệu lực trên một căn.
    /// </summary>
    public async Task<ProfileOperationResult<ApartmentOwnershipResponse>> AddOwnershipAsync(
        int actorId, string actorName, int apartmentId, CreateApartmentOwnershipRequest request,
        CancellationToken ct = default)
    {
        var apartment = await profiles.GetApartmentByIdAsync(apartmentId, tracking: false, ct);
        if (apartment is null)
            return new(ProfileStatus.NotFound);

        var resident = await profiles.GetResidentByIdAsync(request.ResidentId, ct);
        if (resident is null)
            return new(ProfileStatus.Invalid, Message: "Nhân khẩu không tồn tại.");

        if (request.FromDate == default)
            return new(ProfileStatus.Invalid, Message: "Ngày bắt đầu là bắt buộc.");

        if (await profiles.ActiveOwnershipExistsAsync(apartmentId, resident.Id, ct))
            return Conflict<ApartmentOwnershipResponse>("Nhân khẩu này đã có quyền sở hữu đang hiệu lực trên căn hộ.");

        var ownership = new ApartmentOwnershipEntity
        {
            ApartmentId = apartmentId,
            ResidentId = resident.Id,
            Resident = resident,
            Role = request.Role,
            FromDate = request.FromDate,
            CreatedById = actorId,
            CreatedAt = clock.GetUtcNow()
        };

        await profiles.AddOwnershipAsync(ownership, ct);
        if (!await SaveWithUniqueConflictHandlingAsync(ct))
            return Conflict<ApartmentOwnershipResponse>("Nhân khẩu này đã có quyền sở hữu đang hiệu lực trên căn hộ.");

        await audit.LogAsync(AuditAction.CreateApartmentOwnership, actorName, actorId,
            ownership.Id.ToString(),
            $"Ghi nhận {ApartmentOwnershipRoleLabels.LabelOf(ownership.Role).ToLowerInvariant()} " +
            $"{resident.FullName} cho căn hộ {apartment.Code}",
            ct);

        return new(ProfileStatus.Success, Map(ownership));
    }

    /// <summary>
    /// Kết thúc quyền sở hữu: đặt ngày kết thúc (hôm nay, không trước ngày bắt đầu) thay vì xóa,
    /// để còn lịch sử ai sở hữu căn hộ khi nào.
    /// </summary>
    public async Task<ProfileOperationResult<ApartmentOwnershipResponse>> EndOwnershipAsync(
        int actorId, string actorName, int apartmentId, int ownershipId, CancellationToken ct = default)
    {
        var ownership = await profiles.GetOwnershipByIdAsync(apartmentId, ownershipId, ct);
        if (ownership is null)
            return new(ProfileStatus.NotFound);

        if (ownership.ToDate is not null)
            return Conflict<ApartmentOwnershipResponse>("Quyền sở hữu này đã kết thúc.");

        var today = DateOnly.FromDateTime(clock.GetLocalNow().DateTime);
        ownership.ToDate = today > ownership.FromDate ? today : ownership.FromDate;
        await profiles.SaveChangesAsync(ct);

        await audit.LogAsync(AuditAction.EndApartmentOwnership, actorName, actorId,
            ownership.Id.ToString(),
            $"Kết thúc quyền sở hữu của {ownership.Resident.FullName} trên căn hộ {apartmentId} " +
            $"từ ngày {ownership.ToDate:dd/MM/yyyy}",
            ct);

        return new(ProfileStatus.Success, Map(ownership));
    }

    private async Task<string?> ValidateResidentsAsync(
        IReadOnlyCollection<ResidentProfileRequest> residents, HouseholdEntity? household, CancellationToken ct)
    {
        var ids = residents.Where(r => r.Id.HasValue).Select(r => r.Id!.Value).ToList();
        if (ids.Distinct().Count() != ids.Count)
            return "Không được gửi trùng mã nhân khẩu.";

        if (household is null && ids.Count != 0)
            return "Không thể gắn mã nhân khẩu có sẵn khi tạo hộ khẩu.";

        if (household is not null && ids.Any(id => household.Residents.All(r => r.Id != id)))
            return "Nhân khẩu không thuộc hộ gia đình này.";

        var identityNumbers = residents
            .Select(r => NormalizeOptional(r.IdentityNumber))
            .Where(n => n is not null)
            .Cast<string>()
            .ToList();
        if (identityNumbers.Distinct(StringComparer.Ordinal).Count() != identityNumbers.Count)
            return "Số CMND/CCCD bị trùng trong danh sách.";

        foreach (var resident in residents)
        {
            if (resident.DateOfBirth == default)
                return "Ngày sinh nhân khẩu là bắt buộc.";

            if (resident.IdentityIssuedAt == DateTimeOffset.MinValue)
                return "Ngày cấp giấy tờ không hợp lệ.";

            var identityNumber = NormalizeOptional(resident.IdentityNumber);
            if (identityNumber is null)
                continue;

            if (await profiles.ResidentIdentityExistsAsync(identityNumber, resident.Id, ct))
                return "Số CMND/CCCD đã được sử dụng.";
        }

        return null;
    }

    private async Task<bool> SaveWithUniqueConflictHandlingAsync(CancellationToken ct)
    {
        try
        {
            await profiles.SaveChangesAsync(ct);
            return true;
        }
        catch (DbUpdateException exception) when (FindPostgresException(exception) is
               { SqlState: PostgresErrorCodes.UniqueViolation })
        {
            return false;
        }
    }

    private static PostgresException? FindPostgresException(Exception exception)
    {
        for (var current = exception; current is not null; current = current.InnerException!)
        {
            if (current is PostgresException postgresException)
                return postgresException;
            if (current.InnerException is null)
                break;
        }

        return null;
    }

    /// <summary>
    /// Căn hộ đang có nhân khẩu chưa chuyển đi thì không được chuyển sang Đang cho thuê / Đang sửa chữa.
    /// Dùng chung cho PATCH trạng thái và PUT hồ sơ để hai đường vào cùng một luật.
    /// </summary>
    private async Task<string?> ValidateStatusChangeAsync(
        int apartmentId, ApartmentStatus target, ApartmentStatus current, CancellationToken ct)
    {
        if (target == current || target is not (ApartmentStatus.DangChoThue or ApartmentStatus.DangSuaChua))
            return null;

        return await profiles.HasActiveResidentsAsync(apartmentId, ct)
            ? "Căn hộ đang có nhân khẩu chưa chuyển đi; không thể chuyển sang Đang cho thuê hoặc Đang sửa chữa. " +
              "Vui lòng ghi nhận biến động chuyển đi cho nhân khẩu trước."
            : null;
    }

    private static string? ValidateSingleHead(IReadOnlyCollection<ResidentEntity> residents)
    {
        var heads = residents.Count(r => r.Relationship == ResidentRelationship.ChuHo);
        return heads switch
        {
            0 => "Hộ khẩu phải có một nhân khẩu là chủ hộ.",
            1 => null,
            _ => "Hộ khẩu chỉ được có một chủ hộ."
        };
    }

    private static ProfileOperationResult<T> Conflict<T>(string message) =>
        new(ProfileStatus.Conflict, Message: message);

    private static ApartmentProfileResponse Map(ApartmentEntity apartment) =>
    new(apartment.Id, apartment.Code, apartment.BuildingId, apartment.Building.Name,
        apartment.Type, apartment.Floor, apartment.Area, apartment.BedroomCount,
        apartment.Status, apartment.Notes,
        apartment.Household is null ? null : Map(apartment.Household));

    private static ApartmentOwnershipResponse Map(ApartmentOwnershipEntity ownership) =>
        new(ownership.Id, ownership.ResidentId, ownership.Resident.FullName,
            ownership.Role, ownership.FromDate, ownership.ToDate);

    private static HouseholdProfileResponse Map(HouseholdEntity household) =>
        new(household.Id, household.ApartmentId, household.HouseholdNumber, household.HeadName,
            household.HouseNumber, household.RegisteredAt, household.Residents.OrderBy(r => r.Id).Select(Map).ToList());

    private static ResidentProfileResponse Map(ResidentEntity resident) =>
        new(resident.Id, resident.FullName, resident.Alias, resident.DateOfBirth, resident.Gender,
            resident.PlaceOfBirth, resident.Hometown, resident.Ethnicity, resident.Religion,
            resident.Occupation, resident.Workplace, resident.IdentityNumber, resident.IdentityIssuedAt,
            resident.IdentityIssuePlace, resident.PreviousResidence, resident.Notes, resident.ResidenceStatus,
            resident.Relationship, resident.PhoneNumber, resident.Email);

    /// <summary>Dùng chung với ResidentChangeService (chuyển đến, tạm trú) để hai nơi chuẩn hóa nhân khẩu giống nhau.</summary>
    internal static ResidentEntity CreateResident(ResidentProfileRequest request)
    {
        var resident = new ResidentEntity();
        UpdateResident(resident, request);
        return resident;
    }

    private static void UpdateResident(ResidentEntity resident, ResidentProfileRequest request)
    {
        resident.FullName = NormalizeRequired(request.FullName);
        resident.Alias = NormalizeOptional(request.Alias);
        resident.DateOfBirth = NormalizeDate(request.DateOfBirth);
        resident.Gender = NormalizeRequired(request.Gender);
        resident.PlaceOfBirth = NormalizeOptional(request.PlaceOfBirth);
        resident.Hometown = NormalizeOptional(request.Hometown);
        resident.Ethnicity = NormalizeOptional(request.Ethnicity);
        resident.Religion = NormalizeOptional(request.Religion);
        resident.Occupation = NormalizeOptional(request.Occupation);
        resident.Workplace = NormalizeOptional(request.Workplace);
        resident.IdentityNumber = NormalizeOptional(request.IdentityNumber);
        resident.IdentityIssuedAt = request.IdentityIssuedAt is { } issuedAt
            ? NormalizeDate(issuedAt)
            : null;
        resident.IdentityIssuePlace = NormalizeOptional(request.IdentityIssuePlace);
        resident.PreviousResidence = NormalizeOptional(request.PreviousResidence);
        resident.PhoneNumber = NormalizeOptional(request.PhoneNumber);
        resident.Email = NormalizeOptional(request.Email);
        resident.Notes = NormalizeOptional(request.Notes);
        if (request.Relationship is { } relationship)
            resident.Relationship = relationship;
    }

    private static string NormalizeRequired(string value) => value.Trim();
    private static string NormalizeCode(string value) => value.Trim().ToUpperInvariant();
    internal static string? NormalizeOptional(string? value) =>
        string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    private static DateTimeOffset NormalizeDate(DateTimeOffset value) =>
        // These are calendar dates, so preserve the submitted date instead of shifting it by its UTC offset.
        new(value.Year, value.Month, value.Day, 0, 0, 0, TimeSpan.Zero);
}

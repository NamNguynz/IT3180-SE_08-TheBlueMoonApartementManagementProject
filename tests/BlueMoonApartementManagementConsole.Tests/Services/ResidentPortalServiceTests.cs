using BlueMoonApartementManagementConsole.Models;
using BlueMoonApartementManagementConsole.Models.DTOs;
using BlueMoonApartementManagementConsole.Models.Entities;
using BlueMoonApartementManagementConsole.Models.Enums;
using BlueMoonApartementManagementConsole.Repositories;
using BlueMoonApartementManagementConsole.Services;
using BlueMoonApartementManagementConsole.Tests.Fakes;
using Microsoft.Extensions.Time.Testing;

namespace BlueMoonApartementManagementConsole.Tests.Services;

/// <summary>
/// Cổng cư dân (G4): cư dân chỉ thấy hộ gắn với tài khoản của mình; yêu cầu liên kết phải khớp duy nhất
/// một nhân khẩu và chỉ có hiệu lực khi BQT duyệt.
/// </summary>
public class ResidentPortalServiceTests
{
    private readonly FakeResidentPortalRepository _repo = new();
    private readonly FakeAuditService _audit = new();
    private readonly FakeNotificationPublisher _notifications = new();
    private readonly FakeTimeProvider _clock = new(new DateTimeOffset(2026, 12, 11, 8, 0, 0, TimeSpan.Zero));
    private readonly FakeResidentPeriodAccessRepository _periodAccess;
    private readonly ResidentPortalService _service;
    private readonly HouseholdEntity _household;
    private readonly ResidentEntity _head;
    private readonly ResidentEntity _child;

    public ResidentPortalServiceTests()
    {
        _periodAccess = new FakeResidentPeriodAccessRepository(_repo.Residents);
        _service = new ResidentPortalService(_repo, new ResidentPeriodAccessService(_periodAccess), _audit, _notifications, _clock);

        var building = new BuildingEntity { Id = 1, Name = "Tòa A" };
        var apartment = new ApartmentEntity { Id = 1, Code = "A-101", Building = building };
        _household = new HouseholdEntity
        {
            Id = 1, HouseholdNumber = "HK-0001", HouseNumber = "P101", HeadName = "Nguyễn Văn Chủ",
            Apartment = apartment, RegisteredAt = DateTimeOffset.UtcNow
        };
        _head = new ResidentEntity
        {
            Id = 1, FullName = "Nguyễn Văn Chủ", Gender = "Nam", Relationship = ResidentRelationship.ChuHo,
            DateOfBirth = new DateTimeOffset(1980, 4, 20, 0, 0, 0, TimeSpan.Zero),
            IdentityNumber = "001234567890", ResidenceStatus = ResidenceStatus.ThuongTru,
            Household = _household, HouseholdId = _household.Id
        };
        _child = new ResidentEntity
        {
            Id = 2, FullName = "Nguyễn Thị Con", Gender = "Nữ", Relationship = ResidentRelationship.Con,
            DateOfBirth = new DateTimeOffset(2010, 6, 15, 0, 0, 0, TimeSpan.Zero),
            IdentityNumber = "001234567777", ResidenceStatus = ResidenceStatus.ThuongTru,
            Household = _household, HouseholdId = _household.Id
        };
        _household.Residents.Add(_head);
        _household.Residents.Add(_child);
        _repo.Households.Add(_household);
        _repo.Residents.Add(_head);
        _repo.Residents.Add(_child);

        // Hộ thứ hai để chứng minh không bị lộ chéo
        var otherHousehold = new HouseholdEntity
        {
            Id = 2, HouseholdNumber = "HK-0002", HouseNumber = "P102", HeadName = "Trần Văn Khác",
            Apartment = new ApartmentEntity { Id = 2, Code = "A-102", Building = building },
            RegisteredAt = DateTimeOffset.UtcNow
        };
        var otherHead = new ResidentEntity
        {
            Id = 3, FullName = "Trần Văn Khác", Gender = "Nam", Relationship = ResidentRelationship.ChuHo,
            DateOfBirth = new DateTimeOffset(1975, 1, 1, 0, 0, 0, TimeSpan.Zero),
            ResidenceStatus = ResidenceStatus.ThuongTru, Household = otherHousehold,
            HouseholdId = otherHousehold.Id
        };
        otherHousehold.Residents.Add(otherHead);
        _repo.Households.Add(otherHousehold);
        _repo.Residents.Add(otherHead);
    }

    private static SubmitResidentClaimRequest Claim(int residentDay = 20, string name = "Nguyễn Văn Chủ") => new()
    {
        HouseholdNumber = "HK-0001",
        FullName = name,
        DateOfBirth = new DateTimeOffset(1980, 4, residentDay, 0, 0, 0, TimeSpan.Zero)
    };

    // ===== Xem hộ của mình =====

    [Fact]
    public async Task GetMyHousehold_ReturnsOnlyLinkedHousehold_AndMasksIdentity()
    {
        _head.UserId = 5;

        var result = await _service.GetMyHouseholdAsync(5);

        Assert.NotNull(result);
        Assert.Equal(1, result!.HouseholdId);
        Assert.Equal("HK-0001", result.HouseholdNumber);
        Assert.Equal("A-101", result.ApartmentCode);
        Assert.Equal("Tòa A", result.BuildingName);
        Assert.Equal(2, result.Members.Count);
        Assert.True(result.Members[0].IsHead);
        Assert.Equal("•••890", result.Members[0].MaskedIdentityNumber);
        Assert.Equal("•••777", result.Members[1].MaskedIdentityNumber);
    }

    [Fact]
    public async Task GetMyHousehold_UnlinkedAccount_ReturnsNull()
    {
        Assert.Null(await _service.GetMyHouseholdAsync(99));
    }

    // ===== Trang chủ: căn hộ của tôi =====

    [Fact]
    public async Task GetMyHome_LivingApartmentAndOwnedApartments_AreMerged()
    {
        _head.UserId = 5;
        var owned = new ApartmentEntity
        {
            Id = 3, Code = "B-201", Building = _household.Apartment!.Building, Floor = 2, Area = 80m
        };
        _repo.Ownerships.Add(Ownership(1, owned, ApartmentOwnershipRole.ChuSoHuu));
        // Đang ở và cũng có quyền trên chính căn đó: gộp một dòng, vẫn giữ cờ đang ở.
        _repo.Ownerships.Add(Ownership(2, _household.Apartment, ApartmentOwnershipRole.NguoiThue));

        var result = await _service.GetMyHomeAsync(5);

        Assert.NotNull(result);
        Assert.Equal("Nguyễn Văn Chủ", result!.FullName);
        Assert.Equal(2, result.Apartments.Count);
        var living = Assert.Single(result.Apartments, a => a.ApartmentId == 1);
        Assert.True(living.IsResiding);
        Assert.Equal("A-101", living.Code);
        Assert.Equal(ApartmentOwnershipRole.NguoiThue, living.OwnershipRole);
        var other = Assert.Single(result.Apartments, a => a.ApartmentId == 3);
        Assert.False(other.IsResiding);
        Assert.Equal("B-201", other.Code);
        Assert.Equal(ApartmentOwnershipRole.ChuSoHuu, other.OwnershipRole);
    }

    [Fact]
    public async Task GetMyHome_IgnoresEndedOwnership()
    {
        _head.UserId = 5;
        var apartment = new ApartmentEntity { Id = 4, Code = "C-301", Building = _household.Apartment!.Building };
        var ownership = Ownership(3, apartment, ApartmentOwnershipRole.ChuSoHuu);
        ownership.ToDate = new DateOnly(2026, 1, 1);
        _repo.Ownerships.Add(ownership);

        var result = await _service.GetMyHomeAsync(5);

        Assert.NotNull(result);
        Assert.DoesNotContain(result!.Apartments, a => a.ApartmentId == 4);
    }

    [Fact]
    public async Task GetMyHome_UnlinkedAccount_ReturnsNull()
    {
        Assert.Null(await _service.GetMyHomeAsync(99));
    }

    private ApartmentOwnershipEntity Ownership(int id, ApartmentEntity apartment, ApartmentOwnershipRole role) => new()
    {
        Id = id,
        ApartmentId = apartment.Id,
        Apartment = apartment,
        ResidentId = _head.Id,
        Resident = _head,
        Role = role,
        FromDate = new DateOnly(2026, 1, 1)
    };

    // ===== Gửi yêu cầu liên kết =====

    [Fact]
    public async Task SubmitLinkClaim_MatchingResident_CreatesPendingClaim()
    {
        var result = await _service.SubmitLinkClaimAsync(5, "cudan", Claim());

        Assert.Equal(ProfileStatus.Success, result.Status);
        var claim = Assert.Single(_repo.Claims);
        Assert.Equal(ResidentClaimStatus.ChoDuyet, claim.Status);
        Assert.Equal(_head.Id, claim.ResidentId);
        Assert.Equal(5, claim.UserId);
        Assert.Equal(_clock.GetUtcNow(), claim.CreatedAt);
        Assert.Equal(TimeSpan.Zero, claim.ProposedDateOfBirth.Offset);
        Assert.Contains(_audit.Entries, e => e.Action == AuditAction.SubmitResidentClaim);

        // Hàng đợi BQT nhận thông báo xác thực, không phải hộ nào khác.
        var notice = Assert.Single(_notifications.Published);
        Assert.Equal(NotificationAudience.ManagementBoard, notice.Audience);
        Assert.Null(notice.HouseholdId);
        Assert.Contains("HK-0001", notice.Content);
        Assert.Equal(5, notice.ActorId);
    }

    [Theory]
    [InlineData("Nguyễn Văn Khác", 20)]
    [InlineData("Nguyễn Văn Chủ", 21)]
    public async Task SubmitLinkClaim_WrongNameOrBirthDate_StillCreatesPendingClaimForAdmin(string name, int day)
    {
        var result = await _service.SubmitLinkClaimAsync(5, "cudan", Claim(day, name));

        Assert.Equal(ProfileStatus.Success, result.Status);
        var claim = Assert.Single(_repo.Claims);
        Assert.Equal(ResidentClaimStatus.ChoDuyet, claim.Status);
        Assert.Null(claim.ResidentId);
        Assert.Equal(_household.Id, claim.HouseholdId);
        Assert.Equal("HK-0001", claim.ProposedHouseholdNumber);
    }

    [Fact]
    public async Task SubmitLinkClaim_UnknownHousehold_StillCreatesPendingClaimForAdmin()
    {
        var result = await _service.SubmitLinkClaimAsync(5, "cudan", Claim() with { HouseholdNumber = "KHÔNG-CÓ" });

        Assert.Equal(ProfileStatus.Success, result.Status);
        var claim = Assert.Single(_repo.Claims);
        Assert.Null(claim.ResidentId);
        Assert.Null(claim.HouseholdId);
        Assert.Equal("KHÔNG-CÓ", claim.ProposedHouseholdNumber);
    }

    [Fact]
    public async Task SubmitLinkClaim_WhenAccountAlreadyLinked_IsConflict()
    {
        _head.UserId = 5;

        var result = await _service.SubmitLinkClaimAsync(5, "cudan", Claim());

        Assert.Equal(ProfileStatus.Conflict, result.Status);
        Assert.Empty(_repo.Claims);
    }

    [Fact]
    public async Task SubmitLinkClaim_WhenClaimPending_IsConflict()
    {
        _repo.Claims.Add(new ResidentClaimEntity
        {
            Id = 1, UserId = 5, ResidentId = _head.Id, Resident = _head,
            Status = ResidentClaimStatus.ChoDuyet, Kind = ResidentClaimKind.LienKet
        });

        var result = await _service.SubmitLinkClaimAsync(5, "cudan", Claim());

        Assert.Equal(ProfileStatus.Conflict, result.Status);
        Assert.Single(_repo.Claims);
    }

    [Fact]
    public async Task SubmitLinkClaim_WhenResidentLinkedToOtherAccount_IsConflict()
    {
        _head.UserId = 9;

        var result = await _service.SubmitLinkClaimAsync(5, "cudan", Claim());

        Assert.Equal(ProfileStatus.Conflict, result.Status);
        Assert.Empty(_repo.Claims);
    }

    // ===== BQT duyệt / từ chối =====

    private ResidentClaimEntity SeedPendingClaim()
    {
        var claim = new ResidentClaimEntity
        {
            Id = 10, UserId = 5, User = new AppUserEntity { Id = 5, Username = "cudan" },
            ResidentId = _head.Id, Resident = _head,
            Kind = ResidentClaimKind.LienKet, Status = ResidentClaimStatus.ChoDuyet,
            ProposedFullName = _head.FullName, ProposedDateOfBirth = _head.DateOfBirth,
            CreatedAt = _clock.GetUtcNow()
        };
        _repo.Claims.Add(claim);
        return claim;
    }

    [Fact]
    public async Task Approve_LinksAccountToResident_AndAudits()
    {
        var claim = SeedPendingClaim();

        var result = await _service.ApproveAsync(1, "admin", claim.Id, new ReviewResidentClaimRequest { Note = "Khớp giấy tờ" });

        Assert.Equal(ProfileStatus.Success, result.Status);
        Assert.Equal(5, _head.UserId);
        Assert.Equal(ResidentClaimStatus.ChapNhan, claim.Status);
        Assert.Equal("Khớp giấy tờ", claim.ReviewNote);
        Assert.Equal(1, claim.ReviewedById);
        Assert.Contains(_audit.Entries, e => e.Action == AuditAction.ApproveResidentClaim);

        var notice = Assert.Single(_notifications.Published);
        Assert.Equal(NotificationAudience.Household, notice.Audience);
        Assert.Equal(_household.Id, notice.HouseholdId);
        Assert.Equal(1, notice.ActorId);
    }

    [Fact]
    public async Task Approve_AlreadyReviewed_IsConflict()
    {
        var claim = SeedPendingClaim();
        claim.Status = ResidentClaimStatus.TuChoi;

        var result = await _service.ApproveAsync(1, "admin", claim.Id, new ReviewResidentClaimRequest());

        Assert.Equal(ProfileStatus.Conflict, result.Status);
        Assert.Null(_head.UserId);
    }

    [Fact]
    public async Task Approve_WhenAccountLinkedMeanwhile_IsConflict()
    {
        var claim = SeedPendingClaim();
        _child.UserId = 5;

        var result = await _service.ApproveAsync(1, "admin", claim.Id, new ReviewResidentClaimRequest());

        Assert.Equal(ProfileStatus.Conflict, result.Status);
        Assert.Null(_head.UserId);
    }

    [Fact]
    public async Task Approve_ClaimWithoutMatchedResident_IsRejected()
    {
        var claim = new ResidentClaimEntity
        {
            Id = 30, UserId = 5, User = new AppUserEntity { Id = 5, Username = "cudan" },
            HouseholdId = _household.Id, Household = _household,
            Kind = ResidentClaimKind.LienKet, Status = ResidentClaimStatus.ChoDuyet,
            ProposedFullName = "Nguyễn Văn Chủ", ProposedHouseholdNumber = "HK-0001",
            CreatedAt = _clock.GetUtcNow()
        };
        _repo.Claims.Add(claim);

        var result = await _service.ApproveAsync(1, "admin", claim.Id, new ReviewResidentClaimRequest());

        Assert.Equal(ProfileStatus.Invalid, result.Status);
        Assert.Contains("chưa khớp", result.Message);
        Assert.Equal(ResidentClaimStatus.ChoDuyet, claim.Status);
    }

    [Fact]
    public async Task Reject_SetsStatusAndNote_DoesNotLink()
    {
        var claim = SeedPendingClaim();

        var result = await _service.RejectAsync(1, "admin", claim.Id, new ReviewResidentClaimRequest { Note = "Sai ngày sinh" });

        Assert.Equal(ProfileStatus.Success, result.Status);
        Assert.Null(_head.UserId);
        Assert.Equal(ResidentClaimStatus.TuChoi, claim.Status);
        Assert.Equal("Sai ngày sinh", claim.ReviewNote);
        Assert.Contains(_audit.Entries, e => e.Action == AuditAction.RejectResidentClaim);
    }

    // ===== Tự khai báo nhân khẩu mới =====

    private static SubmitNewResidentClaimRequest NewResidentClaim(
        string name = "Nguyễn Văn Mới", int day = 5, ResidentRelationship relationship = ResidentRelationship.Con) => new()
    {
        HouseholdNumber = "HK-0001",
        FullName = name,
        DateOfBirth = new DateTimeOffset(1995, 3, day, 0, 0, 0, TimeSpan.Zero),
        Gender = "Nam",
        Relationship = relationship
    };

    [Fact]
    public async Task SubmitNewResidentClaim_CreatesPendingClaim()
    {
        var result = await _service.SubmitNewResidentClaimAsync(5, "cudan", NewResidentClaim());

        Assert.Equal(ProfileStatus.Success, result.Status);
        var claim = Assert.Single(_repo.Claims);
        Assert.Equal(ResidentClaimKind.TaoMoi, claim.Kind);
        Assert.Equal(ResidentClaimStatus.ChoDuyet, claim.Status);
        Assert.Equal(_household.Id, claim.HouseholdId);
        Assert.Equal("Nam", claim.ProposedGender);
        Assert.Equal(ResidentRelationship.Con, claim.ProposedRelationship);
        Assert.Equal(TimeSpan.Zero, claim.ProposedDateOfBirth.Offset);
        Assert.Contains(_audit.Entries, e => e.Action == AuditAction.SubmitResidentClaim);
    }

    [Fact]
    public async Task SubmitNewResidentClaim_DuplicateNameAndBirthDate_IsRejected()
    {
        var result = await _service.SubmitNewResidentClaimAsync(5, "cudan",
            NewResidentClaim(name: "Nguyễn Văn Chủ") with { DateOfBirth = _head.DateOfBirth });

        Assert.Equal(ProfileStatus.Conflict, result.Status);
        Assert.Empty(_repo.Claims);
    }

    [Fact]
    public async Task SubmitNewResidentClaim_ChuHoWhenHouseholdAlreadyHasHead_IsRejected()
    {
        var result = await _service.SubmitNewResidentClaimAsync(5, "cudan",
            NewResidentClaim(relationship: ResidentRelationship.ChuHo));

        Assert.Equal(ProfileStatus.Conflict, result.Status);
        Assert.Empty(_repo.Claims);
    }

    [Fact]
    public async Task SubmitNewResidentClaim_UnknownHousehold_IsRejected()
    {
        var result = await _service.SubmitNewResidentClaimAsync(5, "cudan",
            NewResidentClaim() with { HouseholdNumber = "KHÔNG-CÓ" });

        Assert.Equal(ProfileStatus.Invalid, result.Status);
        Assert.Empty(_repo.Claims);
    }

    [Fact]
    public async Task ApproveNewResidentClaim_CreatesResidentLinkedToAccount()
    {
        var claim = new ResidentClaimEntity
        {
            Id = 20, UserId = 5, User = new AppUserEntity { Id = 5, Username = "cudan" },
            HouseholdId = _household.Id, Household = _household,
            Kind = ResidentClaimKind.TaoMoi, Status = ResidentClaimStatus.ChoDuyet,
            ProposedFullName = "Nguyễn Văn Mới",
            ProposedDateOfBirth = new DateTimeOffset(1995, 3, 5, 0, 0, 0, TimeSpan.Zero),
            ProposedGender = "Nam", ProposedRelationship = ResidentRelationship.Con,
            CreatedAt = _clock.GetUtcNow()
        };
        _repo.Claims.Add(claim);

        var result = await _service.ApproveAsync(1, "admin", claim.Id, new ReviewResidentClaimRequest());

        Assert.Equal(ProfileStatus.Success, result.Status);
        Assert.Equal(ResidentClaimStatus.ChapNhan, claim.Status);
        var created = Assert.Single(_household.Residents, r => r.FullName == "Nguyễn Văn Mới");
        Assert.Equal(5, created.UserId);
        Assert.Equal(ResidentRelationship.Con, created.Relationship);
        Assert.Equal(ResidenceStatus.ThuongTru, created.ResidenceStatus);
        Assert.Contains(_audit.Entries, e => e.Action == AuditAction.ApproveResidentClaim);
    }

    // ===== Khoản cần đóng & lịch sử thanh toán (PBI-017/018) =====

    private void SeedBilling()
    {
        var period = new BillingPeriodEntity
        {
            Id = 1, Year = 2026, Month = 12,
            ChargeDate = new DateOnly(2026, 12, 1), DueDate = new DateOnly(2026, 12, 15),
            CreatedAt = _clock.GetUtcNow()
        };
        var fee = new FeeItemEntity
        {
            Id = 1, Code = "PHI_DV", Name = "Phí dịch vụ", CalculationBasis = CalculationBasis.DienTich
        };
        var item = new BillingPeriodItemEntity
        {
            Id = 1, BillingPeriodId = period.Id, BillingPeriod = period,
            FeeItemId = fee.Id, FeeItem = fee, RateMode = RateMode.Chung, Rate = 7_000m
        };
        _repo.Receivables.Add(new ReceivableEntity
        {
            Id = 1, BillingPeriodItemId = item.Id, BillingPeriodItem = item,
            HouseholdId = _household.Id, Quantity = 70m, Rate = 7_000m, Amount = 490_000m
        });
        _repo.Payments.Add(new PaymentEntity
        {
            Id = 1, BillingPeriodId = period.Id, BillingPeriod = period,
            HouseholdId = _household.Id, Amount = 200_000m, Method = PaymentMethod.TienMat,
            PaidAt = _clock.GetUtcNow(), RecordedAt = _clock.GetUtcNow()
        });
    }

    [Fact]
    public async Task GetMyDues_GroupsByPeriod_ComputesPaidAndRemaining()
    {
        _head.UserId = 5;
        SeedBilling();

        var due = Assert.Single(await _service.GetMyDuesAsync(5));

        Assert.Equal(2026, due.Year);
        Assert.Equal(12, due.Month);
        Assert.Equal(490_000m, due.TotalDue);
        Assert.Equal(200_000m, due.TotalPaid);
        Assert.Equal(290_000m, due.Remaining);
        Assert.Equal(PaymentStatus.NopMotPhan, due.Status);
        var line = Assert.Single(due.Lines);
        Assert.Equal("PHI_DV", line.Code);
        Assert.Equal(70m, line.Quantity);
    }

    [Fact]
    public async Task GetMyPaymentHistory_ReturnsPeriodAndMethod()
    {
        _head.UserId = 5;
        SeedBilling();

        var payment = Assert.Single(await _service.GetMyPaymentHistoryAsync(5));

        Assert.Equal(2026, payment.Year);
        Assert.Equal(12, payment.Month);
        Assert.Equal(200_000m, payment.Amount);
        Assert.Equal(PaymentMethod.TienMat, payment.Method);
    }

    [Fact]
    public async Task DuesAndPayments_UnlinkedAccount_AreEmpty()
    {
        Assert.Empty(await _service.GetMyDuesAsync(99));
        Assert.Empty(await _service.GetMyPaymentHistoryAsync(99));
    }

    [Fact]
    public async Task DuesAndPayments_MovedOut_KeepOnlyPeriodsChargedUpToTheMoveOutDate()
    {
        _head.UserId = 5;
        _head.ResidenceStatus = ResidenceStatus.DaChuyenDi;
        SeedBilling(); // kỳ 12/2026, ngày tính phí 01/12/2026

        // G5-14: chuyển đi 30/11 thì kỳ tính phí 01/12 là kỳ mới, không còn hiện
        _periodAccess.MoveOutDates[_head.Id] = new DateOnly(2026, 11, 30);
        Assert.Empty(await _service.GetMyDuesAsync(5));
        Assert.Empty(await _service.GetMyPaymentHistoryAsync(5));

        // Chuyển đi đúng ngày tính phí: kỳ đó là kỳ cũ, vẫn thấy số còn thiếu và lần đã nộp
        _periodAccess.MoveOutDates[_head.Id] = new DateOnly(2026, 12, 1);
        Assert.Equal(290_000m, Assert.Single(await _service.GetMyDuesAsync(5)).Remaining);
        Assert.Equal(200_000m, Assert.Single(await _service.GetMyPaymentHistoryAsync(5)).Amount);
    }

    private sealed class FakeResidentPortalRepository : IResidentPortalRepository
    {
        private int _nextClaimId = 1;
        public List<ResidentEntity> Residents { get; } = [];
        public List<HouseholdEntity> Households { get; } = [];
        public List<ResidentClaimEntity> Claims { get; } = [];
        public List<ReceivableEntity> Receivables { get; } = [];
        public List<PaymentEntity> Payments { get; } = [];
        public List<ApartmentOwnershipEntity> Ownerships { get; } = [];
        public int SaveCount { get; private set; }

        public Task<ResidentEntity?> GetResidentByUserIdAsync(int userId, CancellationToken ct = default) =>
            Task.FromResult(Residents.FirstOrDefault(r => r.UserId == userId));

        public Task<HouseholdEntity?> GetHouseholdByNumberAsync(string householdNumber, CancellationToken ct = default) =>
            Task.FromResult(Households.FirstOrDefault(h => h.HouseholdNumber == householdNumber));

        public Task<bool> UserHasResidentAsync(int userId, CancellationToken ct = default) =>
            Task.FromResult(Residents.Any(r => r.UserId == userId));

        public Task<bool> HasPendingClaimAsync(int userId, CancellationToken ct = default) =>
            Task.FromResult(Claims.Any(c => c.UserId == userId && c.Status == ResidentClaimStatus.ChoDuyet));

        public Task<ResidentEntity?> GetResidentByIdAsync(int id, CancellationToken ct = default) =>
            Task.FromResult(Residents.FirstOrDefault(r => r.Id == id));

        public Task<List<ResidentEntity>> GetUnlinkedResidentsAsync(CancellationToken ct = default) =>
            Task.FromResult(Residents.Where(r => r.UserId == null).ToList());

        public Task AddClaimAsync(ResidentClaimEntity claim, CancellationToken ct = default)
        {
            claim.Id = _nextClaimId++;
            if (claim.ResidentId is int residentId)
                claim.Resident = Residents.First(r => r.Id == residentId);
            claim.Household ??= Households.FirstOrDefault(h => h.Id == claim.HouseholdId);
            claim.User = new AppUserEntity { Id = claim.UserId, Username = "cudan" };
            Claims.Add(claim);
            return Task.CompletedTask;
        }

        public Task<ResidentClaimEntity?> GetClaimByIdAsync(int id, CancellationToken ct = default) =>
            Task.FromResult(Claims.FirstOrDefault(c => c.Id == id));

        public Task<List<ResidentClaimEntity>> GetClaimsByUserAsync(int userId, CancellationToken ct = default) =>
            Task.FromResult(Claims.Where(c => c.UserId == userId).ToList());

        public Task<List<ResidentClaimEntity>> GetPendingClaimsAsync(CancellationToken ct = default) =>
            Task.FromResult(Claims.Where(c => c.Status == ResidentClaimStatus.ChoDuyet).ToList());

        public Task<int?> GetHouseholdIdByUserIdAsync(int userId, CancellationToken ct = default) =>
            Task.FromResult(Residents.Where(r => r.UserId == userId)
                .Select(r => (int?)r.HouseholdId).FirstOrDefault());

        public Task<List<ApartmentOwnershipEntity>> GetActiveOwnershipsByResidentAsync(
            int residentId, CancellationToken ct = default) =>
            Task.FromResult(Ownerships
                .Where(o => o.ResidentId == residentId && o.ToDate == null)
                .OrderBy(o => o.Apartment.Code)
                .ToList());

        public Task<(string? PhoneNumber, string? Email)> GetContactByUserIdAsync(
            int userId, CancellationToken ct = default)
        {
            var resident = Residents.FirstOrDefault(r => r.UserId == userId);
            return Task.FromResult((resident?.PhoneNumber, resident?.Email));
        }

        public Task<List<ReceivableEntity>> GetReceivablesByHouseholdAsync(
            int householdId, CancellationToken ct = default) =>
            Task.FromResult(Receivables.Where(r => r.HouseholdId == householdId).ToList());

        public Task<List<PaymentEntity>> GetPaymentsByHouseholdAsync(
            int householdId, CancellationToken ct = default) =>
            Task.FromResult(Payments.Where(p => p.HouseholdId == householdId)
                .OrderByDescending(p => p.RecordedAt).ThenByDescending(p => p.Id).ToList());

        public Task SaveChangesAsync(CancellationToken ct = default)
        {
            SaveCount++;
            return Task.CompletedTask;
        }
    }

    /// <summary>Đọc nhân khẩu từ cùng danh sách với kho cổng cư dân; ngày chuyển đi đặt theo id nhân khẩu.</summary>
    private sealed class FakeResidentPeriodAccessRepository(List<ResidentEntity> residents) : IResidentPeriodAccessRepository
    {
        public Dictionary<int, DateOnly> MoveOutDates { get; } = [];

        public Task<ResidentOfUser?> GetResidentOfUserAsync(int userId, CancellationToken ct = default) =>
            Task.FromResult(residents
                .Where(r => r.UserId == userId)
                .Select(r => new ResidentOfUser(r.Id, r.HouseholdId, r.ResidenceStatus))
                .FirstOrDefault());

        public Task<DateOnly?> GetMoveOutDateAsync(int residentId, CancellationToken ct = default) =>
            Task.FromResult(MoveOutDates.TryGetValue(residentId, out var day) ? day : (DateOnly?)null);
    }
}

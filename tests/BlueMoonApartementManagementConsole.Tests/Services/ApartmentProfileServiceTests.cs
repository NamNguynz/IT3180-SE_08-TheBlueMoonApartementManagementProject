using BlueMoonApartementManagementConsole.Models.DTOs;
using BlueMoonApartementManagementConsole.Models.Entities;
using BlueMoonApartementManagementConsole.Repositories;
using BlueMoonApartementManagementConsole.Services;
using BlueMoonApartementManagementConsole.Tests.Fakes;
using Microsoft.Extensions.Time.Testing;

namespace BlueMoonApartementManagementConsole.Tests.Services;

public sealed class ApartmentProfileServiceTests
{
    private readonly FakeApartmentProfileRepository _repository = new();
    private readonly FakeAuditService _audit = new();
    private readonly FakeTimeProvider _clock = new(new DateTimeOffset(2026, 12, 23, 8, 0, 0, TimeSpan.Zero));
    private readonly ApartmentProfileService _service;

    public ApartmentProfileServiceTests() =>
        _service = new ApartmentProfileService(_repository, _audit, _clock);

    [Fact]
    public async Task CreateApartment_NormalizesUniqueCode_AndWritesAudit()
    {
        var result = await _service.CreateApartmentAsync(1, "admin", ApartmentRequest(" a-101 "));

        Assert.Equal(ProfileStatus.Success, result.Status);
        Assert.Equal("A-101", result.Data!.Code);
        Assert.Equal(AuditAction.CreateApartmentProfile, Assert.Single(_audit.Entries).Action);

        var duplicate = await _service.CreateApartmentAsync(1, "admin", ApartmentRequest("a-101"));
        Assert.Equal(ProfileStatus.Conflict, duplicate.Status);
    }

    [Fact]
    public async Task CreateHousehold_NormalizesCalendarDates_AndIncludesResidents()
    {
        var apartment = _repository.SeedApartment("A-101");
        var registeredAt = new DateTimeOffset(2026, 11, 8, 0, 0, 0, TimeSpan.FromHours(7));
        var birthDate = new DateTimeOffset(1980, 4, 20, 0, 0, 0, TimeSpan.FromHours(7));

        var result = await _service.CreateHouseholdAsync(
            1, "admin", apartment.Id, new CreateHouseholdRequest
            {
                HouseholdNumber = " HK-1 ",
                HouseNumber = " A-101 ",
                RegisteredAt = registeredAt,
                Residents = [Resident(" Nguyen Van An ", birthDate)]
            });

        Assert.Equal(ProfileStatus.Success, result.Status);
        Assert.Equal("HK-1", result.Data!.HouseholdNumber);
        Assert.Equal("Nguyen Van An", result.Data.HeadName);
        Assert.Equal("Nguyen Van An", Assert.Single(result.Data.Residents).FullName);
        Assert.Equal(new DateTimeOffset(2026, 11, 8, 0, 0, 0, TimeSpan.Zero), result.Data.RegisteredAt);
        Assert.Equal(new DateTimeOffset(1980, 4, 20, 0, 0, 0, TimeSpan.Zero),
            result.Data.Residents[0].DateOfBirth);
        Assert.Equal(AuditAction.CreateHouseholdProfile, Assert.Single(_audit.Entries).Action);
    }

    [Fact]
    public async Task CreateHousehold_WithoutHead_IsRejected()
    {
        var apartment = _repository.SeedApartment("A-101");
        var registeredAt = DateTimeOffset.Parse("2026-11-08T00:00:00+00:00");

        var result = await _service.CreateHouseholdAsync(
            1, "admin", apartment.Id, new CreateHouseholdRequest
            {
                HouseholdNumber = "HK-1",
                HouseNumber = "A-101",
                RegisteredAt = registeredAt,
                Residents =
                [
                    Resident("Nguyen Van An", registeredAt) with
                    {
                        Relationship = ResidentRelationship.Khac
                    }
                ]
            });

        Assert.Equal(ProfileStatus.Invalid, result.Status);
        Assert.Contains("chủ hộ", result.Message);
        Assert.Empty(_audit.Entries);
    }

    [Fact]
    public async Task CreateHousehold_SavesResidentContact()
    {
        var apartment = _repository.SeedApartment("A-101");
        var registeredAt = DateTimeOffset.Parse("2026-11-08T00:00:00+00:00");

        var result = await _service.CreateHouseholdAsync(
            1, "admin", apartment.Id, new CreateHouseholdRequest
            {
                HouseholdNumber = "HK-1",
                HouseNumber = "A-101",
                RegisteredAt = registeredAt,
                Residents =
                [
                    Resident("Nguyen Van An", registeredAt) with
                    {
                        PhoneNumber = "0901234567",
                        Email = "an@example.com"
                    }
                ]
            });

        Assert.Equal(ProfileStatus.Success, result.Status);
        Assert.Equal("0901234567", result.Data!.Residents[0].PhoneNumber);
        Assert.Equal("an@example.com", result.Data.Residents[0].Email);
    }

    [Fact]
    public async Task UpdateHousehold_UpdatesMatchingResident_AndRetainsResidentsNotSubmitted()
    {
        var apartment = _repository.SeedApartment("A-101");
        var household = _repository.SeedHousehold(apartment.Id, "HK-1");
        var existingResident = _repository.SeedResident(household, "Nguyen Van An", "001");
        _repository.SeedResident(household, "Nguyen Thi Binh", "002");

        var result = await _service.UpdateHouseholdAsync(
            1, "admin", household.Id, new UpdateHouseholdRequest
            {
                HouseholdNumber = "HK-1",
                HouseNumber = "A-101",
                RegisteredAt = DateTimeOffset.Parse("2026-11-08T00:00:00+00:00"),
                Residents = [Resident(existingResident.Id, "Nguyen Van An", "2000")]
            });

        Assert.Equal(ProfileStatus.Success, result.Status);
        Assert.Equal(2, result.Data!.Residents.Count);
        Assert.Contains(result.Data.Residents, r => r.IdentityNumber == "2000");
        Assert.Contains(result.Data.Residents, r => r.IdentityNumber == "002");
        Assert.Equal(AuditAction.UpdateHouseholdProfile, Assert.Single(_audit.Entries).Action);
    }

    [Fact]
    public async Task UpdateHousehold_RejectsResidentFromDifferentHousehold()
    {
        var apartment = _repository.SeedApartment("A-101");
        var otherApartment = _repository.SeedApartment("A-102");
        var household = _repository.SeedHousehold(apartment.Id, "HK-1");
        var otherHousehold = _repository.SeedHousehold(otherApartment.Id, "HK-2");
        var otherResident = _repository.SeedResident(otherHousehold, "Other Resident", "003");

        var result = await _service.UpdateHouseholdAsync(
            1, "admin", household.Id, new UpdateHouseholdRequest
            {
                HouseholdNumber = "HK-1",
                HouseNumber = "A-101",
                RegisteredAt = DateTimeOffset.UtcNow,
                Residents = [Resident(otherResident.Id, "Other Resident", "003")]
            });

        Assert.Equal(ProfileStatus.Invalid, result.Status);
        Assert.Empty(_audit.Entries);
    }

    [Fact]
    [Trait("TestId", "K2")]
    public async Task CreateApartment_SavesType_AndReturnsIt()
    {
        var result = await _service.CreateApartmentAsync(1, "admin", ApartmentRequest("K-101", ApartmentType.Kiot));

        Assert.Equal(ProfileStatus.Success, result.Status);
        Assert.Equal(ApartmentType.Kiot, result.Data!.Type);
    }

    [Fact]
    [Trait("TestId", "K2")]
    public async Task UpdateApartment_ChangesType()
    {
        var created = await _service.CreateApartmentAsync(1, "admin", ApartmentRequest("P-3001", ApartmentType.CanHo));

        var result = await _service.UpdateApartmentAsync(1, "admin", created.Data!.Id, new UpdateApartmentRequest
        {
            Code = "P-3001",
            BuildingId = 1,
            Type = ApartmentType.Penthouse,
            Floor = 30,
            Area = 250m,
            BedroomCount = 4,
            Status = ApartmentStatus.DangChoThue
        });

        Assert.Equal(ProfileStatus.Success, result.Status);
        Assert.Equal(ApartmentType.Penthouse, result.Data!.Type);
    }

    [Fact]
    [Trait("TestId", "K8")]
    public async Task UpdateApartmentStatus_ChangesStatus_AndWritesAudit()
    {
        var created = await _service.CreateApartmentAsync(1, "admin", ApartmentRequest("S-1001"));

        var result = await _service.UpdateApartmentStatusAsync(1, "admin", created.Data!.Id,
            new UpdateApartmentStatusRequest { Status = ApartmentStatus.DaChoThue });

        Assert.Equal(ProfileStatus.Success, result.Status);
        Assert.Equal(ApartmentStatus.DaChoThue, result.Data!.Status);
        Assert.Equal(2, _audit.Entries.Count);
        Assert.Equal(AuditAction.CreateApartmentProfile, _audit.Entries[0].Action);
        Assert.Equal(AuditAction.UpdateApartmentStatus, _audit.Entries[1].Action);
    }

    [Fact]
    [Trait("TestId", "K9")]
    public async Task UpdateApartmentStatus_RejectsForbiddenStatus_WhenActiveResidentsExist()
    {
        var apartment = _repository.SeedApartment("R-1001");
        apartment.Status = ApartmentStatus.DaChoThue;
        var household = _repository.SeedHousehold(apartment.Id, "HK-9");
        _repository.SeedResident(household, "Nguyen Van Cu", "009");

        foreach (var target in new[] { ApartmentStatus.DangChoThue, ApartmentStatus.DangSuaChua })
        {
            var result = await _service.UpdateApartmentStatusAsync(1, "admin", apartment.Id,
                new UpdateApartmentStatusRequest { Status = target });

            Assert.Equal(ProfileStatus.Conflict, result.Status);
            Assert.Contains("nhân khẩu", result.Message, StringComparison.OrdinalIgnoreCase);
            Assert.Equal(ApartmentStatus.DaChoThue, apartment.Status);
        }

        Assert.Empty(_audit.Entries);
    }

    [Fact]
    [Trait("TestId", "K9")]
    public async Task UpdateApartmentStatus_AllowsForbiddenStatus_WhenAllResidentsMovedOut()
    {
        var apartment = _repository.SeedApartment("R-1002");
        apartment.Status = ApartmentStatus.DaChoThue;
        var household = _repository.SeedHousehold(apartment.Id, "HK-10");
        var resident = _repository.SeedResident(household, "Da Chuyen Di", "010");
        resident.ResidenceStatus = ResidenceStatus.DaChuyenDi;

        var result = await _service.UpdateApartmentStatusAsync(1, "admin", apartment.Id,
            new UpdateApartmentStatusRequest { Status = ApartmentStatus.DangSuaChua });

        Assert.Equal(ProfileStatus.Success, result.Status);
        Assert.Equal(ApartmentStatus.DangSuaChua, result.Data!.Status);
    }

    [Fact]
    [Trait("TestId", "K9")]
    public async Task UpdateApartment_Put_RejectsForbiddenStatus_WhenActiveResidentsExist()
    {
        var apartment = _repository.SeedApartment("R-1003");
        apartment.Status = ApartmentStatus.DaChoThue;
        var household = _repository.SeedHousehold(apartment.Id, "HK-11");
        _repository.SeedResident(household, "Con O Day", "011");

        var result = await _service.UpdateApartmentAsync(1, "admin", apartment.Id, new UpdateApartmentRequest
        {
            Code = "R-1003",
            BuildingId = 1,
            Type = ApartmentType.CanHo,
            Floor = 1,
            Area = 60m,
            BedroomCount = 2,
            Status = ApartmentStatus.DangChoThue
        });

        Assert.Equal(ProfileStatus.Conflict, result.Status);
        Assert.Equal(ApartmentStatus.DaChoThue, apartment.Status);
        Assert.Empty(_audit.Entries);
    }

    [Fact]
    public async Task AddOwnership_IsIndependentOfHousehold_AndWritesAudit()
    {
        var apartment = _repository.SeedApartment("A-201");
        var household = _repository.SeedHousehold(apartment.Id, "HK-20");
        var resident = _repository.SeedResident(household, "Nguyen Van Chu", "020");
        var ownedApartment = _repository.SeedApartment("A-202");

        // Nhân khẩu đang ở hộ của A-201 nhưng có thể sở hữu A-202.
        var result = await _service.AddOwnershipAsync(1, "admin", ownedApartment.Id,
            new CreateApartmentOwnershipRequest
            {
                ResidentId = resident.Id,
                Role = ApartmentOwnershipRole.ChuSoHuu,
                FromDate = new DateOnly(2026, 1, 1)
            });

        Assert.Equal(ProfileStatus.Success, result.Status);
        Assert.Equal("Nguyen Van Chu", result.Data!.ResidentName);
        Assert.Null(result.Data.ToDate);
        Assert.Equal(AuditAction.CreateApartmentOwnership, Assert.Single(_audit.Entries).Action);
        Assert.Single(await _service.GetOwnershipsAsync(ownedApartment.Id));
        Assert.Empty(await _service.GetOwnershipsAsync(apartment.Id));
    }

    [Fact]
    public async Task AddOwnership_RejectsDuplicateActiveOwnership()
    {
        var apartment = _repository.SeedApartment("A-203");
        var household = _repository.SeedHousehold(apartment.Id, "HK-21");
        var resident = _repository.SeedResident(household, "Tran Van Trung", "021");
        var request = new CreateApartmentOwnershipRequest
        {
            ResidentId = resident.Id,
            Role = ApartmentOwnershipRole.ChuSoHuu,
            FromDate = new DateOnly(2026, 2, 1)
        };

        Assert.Equal(ProfileStatus.Success,
            (await _service.AddOwnershipAsync(1, "admin", apartment.Id, request)).Status);
        var duplicate = await _service.AddOwnershipAsync(1, "admin", apartment.Id, request);

        Assert.Equal(ProfileStatus.Conflict, duplicate.Status);
        Assert.Single(await _service.GetOwnershipsAsync(apartment.Id));
        Assert.Single(_audit.Entries);
    }

    [Fact]
    public async Task AddOwnership_ReturnsNotFound_WhenApartmentMissing()
    {
        var result = await _service.AddOwnershipAsync(1, "admin", 999,
            new CreateApartmentOwnershipRequest
            {
                ResidentId = 1,
                Role = ApartmentOwnershipRole.ChuSoHuu,
                FromDate = new DateOnly(2026, 1, 1)
            });

        Assert.Equal(ProfileStatus.NotFound, result.Status);
    }

    [Fact]
    public async Task AddOwnership_RejectsUnknownResident()
    {
        var apartment = _repository.SeedApartment("A-204");

        var result = await _service.AddOwnershipAsync(1, "admin", apartment.Id,
            new CreateApartmentOwnershipRequest
            {
                ResidentId = 999,
                Role = ApartmentOwnershipRole.NguoiThue,
                FromDate = new DateOnly(2026, 1, 1)
            });

        Assert.Equal(ProfileStatus.Invalid, result.Status);
        Assert.Contains("Nhân khẩu", result.Message);
        Assert.Empty(_audit.Entries);
    }

    [Fact]
    public async Task EndOwnership_SetsToDate_AndWritesAudit_Once()
    {
        var apartment = _repository.SeedApartment("A-205");
        var household = _repository.SeedHousehold(apartment.Id, "HK-22");
        var resident = _repository.SeedResident(household, "Le Thi Ket", "022");
        var created = await _service.AddOwnershipAsync(1, "admin", apartment.Id,
            new CreateApartmentOwnershipRequest
            {
                ResidentId = resident.Id,
                Role = ApartmentOwnershipRole.NguoiThue,
                FromDate = new DateOnly(2026, 1, 1)
            });

        var ended = await _service.EndOwnershipAsync(1, "admin", apartment.Id, created.Data!.Id);

        Assert.Equal(ProfileStatus.Success, ended.Status);
        // Đồng hồ giả là 23/12/2026 (UTC)
        Assert.Equal(new DateOnly(2026, 12, 23), ended.Data!.ToDate);
        Assert.Equal(AuditAction.EndApartmentOwnership, _audit.Entries[^1].Action);

        var again = await _service.EndOwnershipAsync(1, "admin", apartment.Id, created.Data.Id);
        Assert.Equal(ProfileStatus.Conflict, again.Status);
    }

    [Fact]
    public async Task EndOwnership_StartedToday_UsesFromDateAsEndDate()
    {
        var apartment = _repository.SeedApartment("A-206");
        var household = _repository.SeedHousehold(apartment.Id, "HK-23");
        var resident = _repository.SeedResident(household, "Pham Van Hom Nay", "023");
        var created = await _service.AddOwnershipAsync(1, "admin", apartment.Id,
            new CreateApartmentOwnershipRequest
            {
                ResidentId = resident.Id,
                Role = ApartmentOwnershipRole.ChuSoHuu,
                FromDate = new DateOnly(2026, 12, 23)
            });

        var ended = await _service.EndOwnershipAsync(1, "admin", apartment.Id, created.Data!.Id);

        Assert.Equal(ProfileStatus.Success, ended.Status);
        Assert.Equal(new DateOnly(2026, 12, 23), ended.Data!.ToDate);
    }

    private static CreateApartmentRequest ApartmentRequest(string code, ApartmentType type = ApartmentType.CanHo) => new()
    {
        Code = code,
        BuildingId = 1,
        Type = type,
        Floor = 1,
        Area = 68.5m,
        BedroomCount = 2,
        Status = ApartmentStatus.DangChoThue
    };

    private static ResidentProfileRequest Resident(string name, DateTimeOffset dateOfBirth) => new()
    {
        FullName = name,
        DateOfBirth = dateOfBirth,
        Gender = "Nam",
        IdentityNumber = "001",
        Relationship = ResidentRelationship.ChuHo
    };

    private static ResidentProfileRequest Resident(int id, string name, string identityNumber) => new()
    {
        Id = id,
        FullName = name,
        DateOfBirth = DateTimeOffset.Parse("1980-04-20T00:00:00+00:00"),
        Gender = "Nam",
        IdentityNumber = identityNumber,
        Relationship = ResidentRelationship.ChuHo
    };

    private sealed class FakeApartmentProfileRepository : IApartmentProfileRepository
    {
        private readonly List<BuildingEntity> _buildings = [new BuildingEntity { Id = 1, Name = "A" }];
        private readonly List<ApartmentEntity> _apartments = [];
        private readonly List<HouseholdEntity> _households = [];
        private readonly List<ApartmentOwnershipEntity> _ownerships = [];
        private int _nextApartmentId = 1;
        private int _nextHouseholdId = 1;
        private int _nextResidentId = 1;
        private int _nextOwnershipId = 1;

        public Task<List<ApartmentEntity>> GetApartmentsAsync(CancellationToken ct = default) =>
            Task.FromResult(_apartments);

        public Task<PagedResult<ApartmentListRow>> QueryApartmentsAsync(
            ApartmentListQuery query, CancellationToken ct = default) =>
            Task.FromResult(new PagedResult<ApartmentListRow>([], 0, query.Page, query.PageSize));

        public Task<ApartmentEntity?> GetApartmentByIdAsync(int id, bool tracking, CancellationToken ct = default) =>
            Task.FromResult(_apartments.SingleOrDefault(a => a.Id == id));

        public Task<BuildingEntity?> GetBuildingAsync(int id, CancellationToken ct = default) =>
            Task.FromResult(_buildings.SingleOrDefault(b => b.Id == id));

        public Task<HouseholdEntity?> GetHouseholdByApartmentIdAsync(int apartmentId, CancellationToken ct = default) =>
            Task.FromResult(_households.SingleOrDefault(h => h.ApartmentId == apartmentId));

        public Task<bool> HasActiveResidentsAsync(int apartmentId, CancellationToken ct = default) =>
            Task.FromResult(_households.Where(h => h.ApartmentId == apartmentId)
                .SelectMany(h => h.Residents)
                .Any(r => r.ResidenceStatus != ResidenceStatus.DaChuyenDi));

        public Task<HouseholdEntity?> GetHouseholdByIdAsync(int id, CancellationToken ct = default) =>
            Task.FromResult(_households.SingleOrDefault(h => h.Id == id));

        public Task<bool> ApartmentCodeExistsAsync(string code, int? exceptId = null, CancellationToken ct = default) =>
            Task.FromResult(_apartments.Any(a => a.Code == code && a.Id != exceptId));

        public Task<bool> HouseholdNumberExistsAsync(string number, int? exceptId = null, CancellationToken ct = default) =>
            Task.FromResult(_households.Any(h => h.HouseholdNumber == number && h.Id != exceptId));

        public Task<bool> ResidentIdentityExistsAsync(string identityNumber, int? exceptId = null, CancellationToken ct = default) =>
            Task.FromResult(_households.SelectMany(h => h.Residents)
                .Any(r => r.IdentityNumber == identityNumber && r.Id != exceptId));

        public Task AddApartmentAsync(ApartmentEntity apartment, CancellationToken ct = default)
        {
            apartment.Id = _nextApartmentId++;
            _apartments.Add(apartment);
            return Task.CompletedTask;
        }

        public Task AddHouseholdAsync(HouseholdEntity household, CancellationToken ct = default)
        {
            household.Id = _nextHouseholdId++;
            foreach (var resident in household.Residents)
                resident.Id = _nextResidentId++;
            _households.Add(household);
            return Task.CompletedTask;
        }

        public Task<List<ApartmentOwnershipEntity>> GetOwnershipsAsync(int apartmentId, CancellationToken ct = default) =>
            Task.FromResult(_ownerships.Where(o => o.ApartmentId == apartmentId)
                .OrderBy(o => o.ToDate == null ? 0 : 1)
                .ThenByDescending(o => o.FromDate)
                .ToList());

        public Task<ApartmentOwnershipEntity?> GetOwnershipByIdAsync(
            int apartmentId, int ownershipId, CancellationToken ct = default) =>
            Task.FromResult(_ownerships.SingleOrDefault(o =>
                o.Id == ownershipId && o.ApartmentId == apartmentId));

        public Task<ResidentEntity?> GetResidentByIdAsync(int residentId, CancellationToken ct = default) =>
            Task.FromResult(_households.SelectMany(h => h.Residents).SingleOrDefault(r => r.Id == residentId));

        public Task<bool> ActiveOwnershipExistsAsync(int apartmentId, int residentId, CancellationToken ct = default) =>
            Task.FromResult(_ownerships.Any(o =>
                o.ApartmentId == apartmentId && o.ResidentId == residentId && o.ToDate == null));

        public Task AddOwnershipAsync(ApartmentOwnershipEntity ownership, CancellationToken ct = default)
        {
            ownership.Id = _nextOwnershipId++;
            _ownerships.Add(ownership);
            return Task.CompletedTask;
        }

        public Task SaveChangesAsync(CancellationToken ct = default)
        {
            foreach (var resident in _households.SelectMany(h => h.Residents).Where(r => r.Id == 0))
                resident.Id = _nextResidentId++;
            return Task.CompletedTask;
        }

        public ApartmentEntity SeedApartment(string code)
        {
            var apartment = new ApartmentEntity
            {
                Id = _nextApartmentId++,
                Code = code,
                BuildingId = 1,
                Building = _buildings[0]
            };
            _apartments.Add(apartment);
            return apartment;
        }

        public HouseholdEntity SeedHousehold(int apartmentId, string number)
        {
            var household = new HouseholdEntity
            {
                Id = _nextHouseholdId++,
                ApartmentId = apartmentId,
                HouseholdNumber = number
            };
            _households.Add(household);
            return household;
        }

        public ResidentEntity SeedResident(HouseholdEntity household, string name, string identityNumber)
        {
            var resident = new ResidentEntity
            {
                Id = _nextResidentId++,
                HouseholdId = household.Id,
                FullName = name,
                IdentityNumber = identityNumber,
                DateOfBirth = DateTimeOffset.UtcNow,
                Gender = "Nam"
            };
            household.Residents.Add(resident);
            return resident;
        }
    }
}

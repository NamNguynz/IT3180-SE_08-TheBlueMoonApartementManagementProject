using BlueMoonApartementManagementConsole.Infrastructure.Validation;
using BlueMoonApartementManagementConsole.Models.DTOs;
using BlueMoonApartementManagementConsole.Models.Entities;
using BlueMoonApartementManagementConsole.Services;
using BlueMoonApartementManagementConsole.Tests.Fakes;
using Microsoft.Extensions.Time.Testing;

namespace BlueMoonApartementManagementConsole.Tests.Services;

/// <summary>
/// Quy tắc của module gửi xe (PBI-039; AC-010, AC-011): loại xe, bãi và ô, gán hộ, đăng ký xe, biển số, nhật ký.
/// Chạy trên kho giả trong bộ nhớ. Hash biển số, mã hóa và ràng buộc DB được kiểm ở test tích hợp ParkingApiTests.
/// Biển số trong test là dữ liệu giả (RSK-008).
/// </summary>
public class ParkingServiceTests
{
    private const int Actor = 7;
    private const string ActorName = "bqt_test";
    private const string Plate = "29A12345";

    private readonly FakeParkingRepository _repo = new();
    private readonly FakeAuditService _audit = new();
    private readonly FakeTimeProvider _clock = new(new DateTimeOffset(2026, 12, 16, 8, 0, 0, TimeSpan.Zero));

    private ParkingService Service => new(_repo, _audit, new FakeNotificationPublisher(), _clock);

    private VehicleTypeEntity Motorbike => _repo.Types.FirstOrDefault(t => t.Name == "Xe máy") ?? _repo.AddType("Xe máy", true);
    private VehicleTypeEntity Bicycle => _repo.Types.FirstOrDefault(t => t.Name == "Xe đạp") ?? _repo.AddType("Xe đạp", false);

    /// <summary>Hộ giả; mặc định 4 người nên được gửi 3 xe (quy tắc n − 1).</summary>
    private int NewHousehold(string number, int members = 4)
    {
        var id = _repo.Households.Count + 1;
        _repo.Households[id] = number;
        _repo.Members[id] = members;
        return id;
    }

    /// <summary>Bãi 2 × 2 mã B1, ô nào cũng là chỗ gửi xe.</summary>
    private async Task<ParkingZoneDetail> NewZoneWithParkingSlotsAsync(string code = "B1")
    {
        var created = await Service.CreateZoneAsync(Actor, ActorName,
            new CreateParkingZoneRequest { Code = code, Name = "Hầm " + code, Rows = 2, Cols = 2 });
        var zone = created.Data!;
        var update = await Service.UpdateSlotsAsync(Actor, ActorName, zone.Id, new UpdateParkingSlotsRequest
        {
            SlotIds = zone.Slots.Select(s => s.Id).ToList(),
            Status = ParkingSlotStatus.ChoGuiXe
        });
        Assert.Equal(ParkingStatus.Success, update.Status);
        return zone;
    }

    private async Task<int> AssignedSlotAsync(ParkingZoneDetail zone, int householdId, int index = 0)
    {
        var slotId = zone.Slots[index].Id;
        var result = await Service.AssignSlotAsync(Actor, ActorName, slotId,
            new AssignParkingSlotRequest { HouseholdId = householdId });
        Assert.Equal(ParkingStatus.Success, result.Status);
        return slotId;
    }

    private static CreateVehicleRequest NewVehicle(int householdId, int typeId, string? plate = Plate, int? slotId = null) =>
        new() { HouseholdId = householdId, VehicleTypeId = typeId, Plate = plate, SlotId = slotId };

    // ===== Loại xe (G6-2) =====

    [Fact]
    public async Task CreateVehicleType_TrimsName_SavesAndAudits()
    {
        var result = await Service.CreateVehicleTypeAsync(Actor, ActorName,
            new CreateVehicleTypeRequest { Name = "  Xe tải mini ", RequiresPlate = true });

        Assert.Equal(ParkingStatus.Success, result.Status);
        Assert.Equal("Xe tải mini", result.Data!.Name);
        Assert.True(result.Data.RequiresPlate);
        Assert.True(result.Data.IsActive);
        var log = Assert.Single(_audit.Entries);
        Assert.Equal(AuditAction.CreateVehicleType, log.Action);
        Assert.Equal(Actor, log.UserId);
        Assert.Equal(result.Data.Id.ToString(), log.Target);
    }

    [Fact]
    public async Task CreateVehicleType_DuplicateNameIgnoringCase_IsRejected()
    {
        _repo.AddType("Xe máy", true);

        var result = await Service.CreateVehicleTypeAsync(Actor, ActorName,
            new CreateVehicleTypeRequest { Name = " xe MÁY", RequiresPlate = true });

        Assert.Equal(ParkingStatus.Conflict, result.Status);
        Assert.Single(_repo.Types);
        Assert.Empty(_audit.Entries);
    }

    [Theory]
    [InlineData("   ")]
    [InlineData("")]
    public async Task CreateVehicleType_EmptyName_IsRejected(string name)
    {
        var result = await Service.CreateVehicleTypeAsync(Actor, ActorName,
            new CreateVehicleTypeRequest { Name = name, RequiresPlate = false });

        Assert.Equal(ParkingStatus.Invalid, result.Status);
        Assert.Empty(_repo.Types);
        Assert.Empty(_audit.Entries);
    }

    [Fact]
    public async Task CreateVehicleType_MissingRequiresPlate_IsRejected()
    {
        var result = await Service.CreateVehicleTypeAsync(Actor, ActorName,
            new CreateVehicleTypeRequest { Name = "Xe buýt", RequiresPlate = null });

        Assert.Equal(ParkingStatus.Invalid, result.Status);
        Assert.Empty(_repo.Types);
    }

    [Fact]
    public async Task UpdateVehicleType_CanRenameAndDeactivate_AndAudits()
    {
        var type = _repo.AddType("Xe điện", true);

        var result = await Service.UpdateVehicleTypeAsync(Actor, ActorName, type.Id,
            new UpdateVehicleTypeRequest { Name = "Xe máy điện", RequiresPlate = false, IsActive = false });

        Assert.Equal(ParkingStatus.Success, result.Status);
        Assert.Equal("Xe máy điện", type.Name);
        Assert.False(type.RequiresPlate);
        Assert.False(type.IsActive);
        Assert.Equal(AuditAction.UpdateVehicleType, Assert.Single(_audit.Entries).Action);
    }

    [Fact]
    public async Task UpdateVehicleType_NotFound_AndNameTakenByAnother_AreRejected()
    {
        _repo.AddType("Xe máy", true);
        var other = _repo.AddType("Ô tô", true);

        var missing = await Service.UpdateVehicleTypeAsync(Actor, ActorName, 99,
            new UpdateVehicleTypeRequest { Name = "X", RequiresPlate = true, IsActive = true });
        var taken = await Service.UpdateVehicleTypeAsync(Actor, ActorName, other.Id,
            new UpdateVehicleTypeRequest { Name = "XE MÁY", RequiresPlate = true, IsActive = true });

        Assert.Equal(ParkingStatus.NotFound, missing.Status);
        Assert.Equal(ParkingStatus.Conflict, taken.Status);
        Assert.Equal("Ô tô", other.Name);
        Assert.Empty(_audit.Entries);
    }

    // ===== Bãi =====

    [Fact]
    public async Task CreateZone_GeneratesEverySlotEmpty_WithReadableCodes_AndAudits()
    {
        var result = await Service.CreateZoneAsync(Actor, ActorName,
            new CreateParkingZoneRequest { Code = " b1 ", Name = " Hầm B1 ", Rows = 3, Cols = 4, Note = " tầng hầm " });

        Assert.Equal(ParkingStatus.Success, result.Status);
        var zone = result.Data!;
        Assert.Equal("B1", zone.Code);
        Assert.Equal("Hầm B1", zone.Name);
        Assert.Equal("tầng hầm", zone.Note);
        Assert.Equal(12, zone.Slots.Count);
        Assert.All(zone.Slots, s => Assert.Equal(ParkingSlotStatus.Trong, s.Status));
        Assert.Equal("B1-01-01", zone.Slots[0].Code);
        Assert.Equal("B1-03-04", zone.Slots[^1].Code);
        Assert.Equal(12, zone.Slots.Select(s => s.Code).Distinct().Count());
        Assert.Equal(12, zone.Slots.Select(s => (s.Row, s.Col)).Distinct().Count());
        var log = Assert.Single(_audit.Entries);
        Assert.Equal(AuditAction.CreateParkingZone, log.Action);
        Assert.Equal(zone.Id.ToString(), log.Target);
    }

    [Theory]
    [InlineData("B 1")]
    [InlineData("B-1")]
    [InlineData("HẦM")]
    [InlineData("ABCDEFGHIJK")]
    [InlineData("   ")]
    public async Task CreateZone_InvalidCode_IsRejected(string code)
    {
        var result = await Service.CreateZoneAsync(Actor, ActorName,
            new CreateParkingZoneRequest { Code = code, Name = "Hầm", Rows = 2, Cols = 2 });

        Assert.Equal(ParkingStatus.Invalid, result.Status);
        Assert.Empty(_repo.Zones);
        Assert.Empty(_audit.Entries);
    }

    [Theory]
    [InlineData(0, 5)]
    [InlineData(5, 0)]
    [InlineData(51, 5)]
    [InlineData(5, 51)]
    public async Task CreateZone_SizeOutsideOneToFifty_IsRejected(int rows, int cols)
    {
        var result = await Service.CreateZoneAsync(Actor, ActorName,
            new CreateParkingZoneRequest { Code = "B1", Name = "Hầm", Rows = rows, Cols = cols });

        Assert.Equal(ParkingStatus.Invalid, result.Status);
        Assert.Empty(_repo.Zones);
    }

    [Fact]
    public async Task CreateZone_EmptyName_IsRejected()
    {
        var result = await Service.CreateZoneAsync(Actor, ActorName,
            new CreateParkingZoneRequest { Code = "B1", Name = "  ", Rows = 2, Cols = 2 });

        Assert.Equal(ParkingStatus.Invalid, result.Status);
        Assert.Empty(_repo.Zones);
    }

    [Fact]
    public async Task CreateZone_BoundarySize_FiftyByFifty_Works()
    {
        var result = await Service.CreateZoneAsync(Actor, ActorName,
            new CreateParkingZoneRequest { Code = "B1", Name = "Hầm lớn", Rows = 50, Cols = 50 });

        Assert.Equal(ParkingStatus.Success, result.Status);
        Assert.Equal(2500, result.Data!.Slots.Count);
        Assert.Equal("B1-50-50", result.Data.Slots[^1].Code);
    }

    [Fact]
    public async Task CreateZone_DuplicateCode_IsRejected_AlsoWhenRaceHitsUniqueIndex()
    {
        await NewZoneWithParkingSlotsAsync("B1");
        _audit.Entries.Clear();

        var duplicate = await Service.CreateZoneAsync(Actor, ActorName,
            new CreateParkingZoneRequest { Code = "b1", Name = "Trùng", Rows = 1, Cols = 1 });
        _repo.FailNextSaveWithUniqueViolation = true;
        var race = await Service.CreateZoneAsync(Actor, ActorName,
            new CreateParkingZoneRequest { Code = "C1", Name = "Đua", Rows = 1, Cols = 1 });

        Assert.Equal(ParkingStatus.Conflict, duplicate.Status);
        Assert.Equal(ParkingStatus.Conflict, race.Status);
        Assert.Empty(_audit.Entries);
    }

    // ===== Đổi trạng thái ô =====

    [Fact]
    public async Task UpdateSlots_SwitchesBetweenEmptyAndParking_AndAudits()
    {
        var zone = (await Service.CreateZoneAsync(Actor, ActorName,
            new CreateParkingZoneRequest { Code = "B1", Name = "Hầm", Rows = 2, Cols = 2 })).Data!;
        _audit.Entries.Clear();

        var toParking = await Service.UpdateSlotsAsync(Actor, ActorName, zone.Id, new UpdateParkingSlotsRequest
        {
            SlotIds = [zone.Slots[0].Id, zone.Slots[1].Id, zone.Slots[1].Id],
            Status = ParkingSlotStatus.ChoGuiXe
        });
        var back = await Service.UpdateSlotsAsync(Actor, ActorName, zone.Id, new UpdateParkingSlotsRequest
        {
            SlotIds = [zone.Slots[0].Id],
            Status = ParkingSlotStatus.Trong
        });

        Assert.Equal(2, toParking.Data!.Count);
        Assert.Equal(ParkingSlotStatus.Trong, back.Data![0].Status);
        Assert.Equal(ParkingSlotStatus.Trong, _repo.Slots.First(s => s.Id == zone.Slots[0].Id).Status);
        Assert.Equal(ParkingSlotStatus.ChoGuiXe, _repo.Slots.First(s => s.Id == zone.Slots[1].Id).Status);
        Assert.Equal([AuditAction.UpdateParkingSlots, AuditAction.UpdateParkingSlots], _audit.Entries.Select(e => e.Action));
    }

    [Fact]
    public async Task UpdateSlots_CannotSetAssignedStatusDirectly()
    {
        var zone = await NewZoneWithParkingSlotsAsync();

        var result = await Service.UpdateSlotsAsync(Actor, ActorName, zone.Id, new UpdateParkingSlotsRequest
        {
            SlotIds = [zone.Slots[0].Id],
            Status = ParkingSlotStatus.DaGanHo
        });

        Assert.Equal(ParkingStatus.Invalid, result.Status);
        Assert.Equal(ParkingSlotStatus.ChoGuiXe, _repo.Slots.First(s => s.Id == zone.Slots[0].Id).Status);
    }

    [Fact]
    public async Task UpdateSlots_AssignedSlotInList_RejectsWholeRequestAndChangesNothing()
    {
        var zone = await NewZoneWithParkingSlotsAsync();
        var household = NewHousehold("HK-1");
        await AssignedSlotAsync(zone, household, index: 1);
        _audit.Entries.Clear();

        var result = await Service.UpdateSlotsAsync(Actor, ActorName, zone.Id, new UpdateParkingSlotsRequest
        {
            SlotIds = [zone.Slots[0].Id, zone.Slots[1].Id],
            Status = ParkingSlotStatus.Trong
        });

        Assert.Equal(ParkingStatus.Conflict, result.Status);
        Assert.Equal(ParkingSlotStatus.ChoGuiXe, _repo.Slots.First(s => s.Id == zone.Slots[0].Id).Status);
        Assert.Equal(ParkingSlotStatus.DaGanHo, _repo.Slots.First(s => s.Id == zone.Slots[1].Id).Status);
        Assert.Empty(_audit.Entries);
    }

    [Fact]
    public async Task UpdateSlots_EmptyOrMissingList_IsRejected()
    {
        var zone = await NewZoneWithParkingSlotsAsync();

        var empty = await Service.UpdateSlotsAsync(Actor, ActorName, zone.Id,
            new UpdateParkingSlotsRequest { SlotIds = [], Status = ParkingSlotStatus.Trong });
        var missing = await Service.UpdateSlotsAsync(Actor, ActorName, zone.Id,
            new UpdateParkingSlotsRequest { Status = ParkingSlotStatus.Trong });

        Assert.Equal(ParkingStatus.Invalid, empty.Status);
        Assert.Equal(ParkingStatus.Invalid, missing.Status);
        Assert.All(_repo.Slots, s => Assert.Equal(ParkingSlotStatus.ChoGuiXe, s.Status));
    }

    [Fact]
    public async Task UpdateSlots_UnknownZone_AndSlotsOfAnotherZone_AreRejected()
    {
        var zoneA = await NewZoneWithParkingSlotsAsync("A1");
        var zoneB = await NewZoneWithParkingSlotsAsync("B1");

        var missing = await Service.UpdateSlotsAsync(Actor, ActorName, 99, new UpdateParkingSlotsRequest
        {
            SlotIds = [zoneA.Slots[0].Id],
            Status = ParkingSlotStatus.Trong
        });
        var foreign = await Service.UpdateSlotsAsync(Actor, ActorName, zoneA.Id, new UpdateParkingSlotsRequest
        {
            SlotIds = [zoneB.Slots[0].Id],
            Status = ParkingSlotStatus.Trong
        });

        Assert.Equal(ParkingStatus.NotFound, missing.Status);
        Assert.Equal(ParkingStatus.Invalid, foreign.Status);
        Assert.Equal(ParkingSlotStatus.ChoGuiXe, _repo.Slots.First(s => s.Id == zoneB.Slots[0].Id).Status);
    }

    // ===== Gán chỗ cho hộ =====

    [Fact]
    public async Task AssignSlot_ToHousehold_MarksAssigned_AndAudits()
    {
        var zone = await NewZoneWithParkingSlotsAsync();
        var household = NewHousehold("HK-1");
        _audit.Entries.Clear();

        var result = await Service.AssignSlotAsync(Actor, ActorName, zone.Slots[0].Id,
            new AssignParkingSlotRequest { HouseholdId = household });

        Assert.Equal(ParkingStatus.Success, result.Status);
        Assert.Equal(ParkingSlotStatus.DaGanHo, result.Data!.Status);
        Assert.Equal(household, result.Data.HouseholdId);
        Assert.Equal("HK-1", result.Data.HouseholdNumber);
        var log = Assert.Single(_audit.Entries);
        Assert.Equal(AuditAction.AssignParkingSlot, log.Action);
        Assert.Contains("B1-01-01", log.Detail);
        Assert.Contains("HK-1", log.Detail);
    }

    [Fact]
    public async Task AssignSlot_EmptyCell_UnknownHousehold_UnknownSlot_AreRejected()
    {
        var zone = (await Service.CreateZoneAsync(Actor, ActorName,
            new CreateParkingZoneRequest { Code = "B1", Name = "Hầm", Rows = 1, Cols = 2 })).Data!;
        var household = NewHousehold("HK-1");
        await Service.UpdateSlotsAsync(Actor, ActorName, zone.Id, new UpdateParkingSlotsRequest
        {
            SlotIds = [zone.Slots[1].Id],
            Status = ParkingSlotStatus.ChoGuiXe
        });
        _audit.Entries.Clear();

        var empty = await Service.AssignSlotAsync(Actor, ActorName, zone.Slots[0].Id,
            new AssignParkingSlotRequest { HouseholdId = household });
        var noHousehold = await Service.AssignSlotAsync(Actor, ActorName, zone.Slots[1].Id,
            new AssignParkingSlotRequest { HouseholdId = 99 });
        var noSlot = await Service.AssignSlotAsync(Actor, ActorName, 999,
            new AssignParkingSlotRequest { HouseholdId = household });

        Assert.Equal(ParkingStatus.Invalid, empty.Status);
        Assert.Equal(ParkingStatus.Invalid, noHousehold.Status);
        Assert.Equal(ParkingStatus.NotFound, noSlot.Status);
        Assert.All(_repo.Slots, s => Assert.NotEqual(ParkingSlotStatus.DaGanHo, s.Status));
        Assert.Empty(_audit.Entries);
    }

    [Fact]
    public async Task AssignSlot_Unassign_ReturnsToParkingSlot()
    {
        var zone = await NewZoneWithParkingSlotsAsync();
        var household = NewHousehold("HK-1");
        var slotId = await AssignedSlotAsync(zone, household);
        _audit.Entries.Clear();

        var result = await Service.AssignSlotAsync(Actor, ActorName, slotId, new AssignParkingSlotRequest { HouseholdId = null });

        Assert.Equal(ParkingStatus.Success, result.Status);
        var slot = _repo.Slots.First(s => s.Id == slotId);
        Assert.Equal(ParkingSlotStatus.ChoGuiXe, slot.Status);
        Assert.Null(slot.HouseholdId);
        Assert.Equal(AuditAction.AssignParkingSlot, Assert.Single(_audit.Entries).Action);
    }

    [Fact]
    public async Task AssignSlot_Unassign_NotAssigned_DoesNothingAndDoesNotAudit()
    {
        var zone = await NewZoneWithParkingSlotsAsync();
        _audit.Entries.Clear();

        var result = await Service.AssignSlotAsync(Actor, ActorName, zone.Slots[0].Id, new AssignParkingSlotRequest());

        Assert.Equal(ParkingStatus.Success, result.Status);
        Assert.Equal(ParkingSlotStatus.ChoGuiXe, _repo.Slots.First(s => s.Id == zone.Slots[0].Id).Status);
        Assert.Empty(_audit.Entries);
    }

    [Fact]
    public async Task AssignSlot_SlotInUseByVehicle_CannotBeUnassignedNorGivenToAnotherHousehold()
    {
        var zone = await NewZoneWithParkingSlotsAsync();
        var household = NewHousehold("HK-1");
        var other = NewHousehold("HK-2");
        var slotId = await AssignedSlotAsync(zone, household);
        var created = await Service.CreateVehicleAsync(Actor, ActorName, NewVehicle(household, Motorbike.Id, slotId: slotId));
        Assert.Equal(ParkingStatus.Success, created.Status);
        _audit.Entries.Clear();

        var unassign = await Service.AssignSlotAsync(Actor, ActorName, slotId, new AssignParkingSlotRequest());
        var reassign = await Service.AssignSlotAsync(Actor, ActorName, slotId, new AssignParkingSlotRequest { HouseholdId = other });

        Assert.Equal(ParkingStatus.Conflict, unassign.Status);
        Assert.Equal(ParkingStatus.Conflict, reassign.Status);
        var slot = _repo.Slots.First(s => s.Id == slotId);
        Assert.Equal(household, slot.HouseholdId);
        Assert.Equal(ParkingSlotStatus.DaGanHo, slot.Status);
        Assert.Empty(_audit.Entries);
    }

    // ===== Đăng ký xe (AC-010, AC-011) =====

    [Fact]
    public async Task CreateVehicle_NormalizesPlate_LinksHousehold_AndAuditsWithoutPlate()
    {
        var household = NewHousehold("HK-1");

        var result = await Service.CreateVehicleAsync(Actor, ActorName, NewVehicle(household, Motorbike.Id, " 29a-123.45 "));

        Assert.Equal(ParkingStatus.Success, result.Status);
        var vehicle = Assert.Single(_repo.Vehicles);
        Assert.Equal(Plate, vehicle.Plate);
        Assert.Equal(household, vehicle.HouseholdId);
        Assert.True(vehicle.IsActive);
        Assert.Equal(_clock.GetUtcNow(), vehicle.CreatedAt);
        Assert.Equal(Plate, result.Data!.Plate);
        Assert.Equal("HK-1", result.Data.HouseholdNumber);
        Assert.Equal("Xe máy", result.Data.VehicleTypeName);

        var log = Assert.Single(_audit.Entries);
        Assert.Equal(AuditAction.CreateVehicle, log.Action);
        Assert.Equal(vehicle.Id.ToString(), log.Target);
        Assert.False(_audit.AnyEntryContains(Plate), "Nhật ký không được chứa biển số (G6-7).");
        Assert.False(_audit.AnyEntryContains("29a-123.45"));
        Assert.False(_audit.AnyEntryContains("123.45"));
    }

    [Theory]
    [InlineData("29A12345")]
    [InlineData("29a-123.45")]
    [InlineData(" 29A 123 45 ")]
    public async Task CreateVehicle_SamePlateInAnotherSpelling_IsRejected(string secondSpelling)
    {
        var household = NewHousehold("HK-1");
        var other = NewHousehold("HK-2");
        await Service.CreateVehicleAsync(Actor, ActorName, NewVehicle(household, Motorbike.Id, Plate));
        _audit.Entries.Clear();

        var result = await Service.CreateVehicleAsync(Actor, ActorName, NewVehicle(other, Motorbike.Id, secondSpelling));

        Assert.Equal(ParkingStatus.Conflict, result.Status);
        Assert.Single(_repo.Vehicles);
        Assert.Empty(_audit.Entries);
    }

    [Fact]
    public async Task CreateVehicle_RaceOnUniqueIndex_IsReportedAsConflict()
    {
        var household = NewHousehold("HK-1");
        _repo.NextAddResult = VehicleSaveResult.Conflict;

        var result = await Service.CreateVehicleAsync(Actor, ActorName, NewVehicle(household, Motorbike.Id));

        Assert.Equal(ParkingStatus.Conflict, result.Status);
        Assert.Empty(_audit.Entries);
    }

    [Fact]
    public async Task CreateVehicle_TypeRequiringPlate_WithoutPlate_IsRejected()
    {
        var household = NewHousehold("HK-1");

        foreach (var plate in new string?[] { null, "", "   ", "-." })
        {
            var result = await Service.CreateVehicleAsync(Actor, ActorName, NewVehicle(household, Motorbike.Id, plate));

            Assert.Equal(ParkingStatus.Invalid, result.Status);
            Assert.Contains("biển số", result.Message);
        }
        Assert.Empty(_repo.Vehicles);
        Assert.Empty(_audit.Entries);
    }

    [Theory]
    [InlineData("ABC")]
    [InlineData("1234567")]
    [InlineData("29A1")]
    public async Task CreateVehicle_PlateWithWrongFormat_IsRejected(string plate)
    {
        var household = NewHousehold("HK-1");

        var result = await Service.CreateVehicleAsync(Actor, ActorName, NewVehicle(household, Motorbike.Id, plate));

        Assert.Equal(ParkingStatus.Invalid, result.Status);
        Assert.Contains("định dạng", result.Message);
        Assert.Empty(_repo.Vehicles);
    }

    [Fact]
    public async Task CreateVehicle_BicycleWithoutPlate_Works_Twice_AndStoresNoPlate()
    {
        var household = NewHousehold("HK-1");

        var first = await Service.CreateVehicleAsync(Actor, ActorName, NewVehicle(household, Bicycle.Id, null));
        var second = await Service.CreateVehicleAsync(Actor, ActorName, NewVehicle(household, Bicycle.Id, "  "));

        Assert.Equal(ParkingStatus.Success, first.Status);
        Assert.Equal(ParkingStatus.Success, second.Status);
        Assert.All(_repo.Vehicles, v => Assert.Null(v.Plate));
        Assert.Equal(2, _repo.Vehicles.Count);
    }

    [Fact]
    public async Task CreateVehicle_BicycleWithPlateGiven_StillMustBeWellFormed()
    {
        var household = NewHousehold("HK-1");

        var bad = await Service.CreateVehicleAsync(Actor, ActorName, NewVehicle(household, Bicycle.Id, "xyz"));
        var good = await Service.CreateVehicleAsync(Actor, ActorName, NewVehicle(household, Bicycle.Id, "29-B1 123.45"));

        Assert.Equal(ParkingStatus.Invalid, bad.Status);
        Assert.Equal(ParkingStatus.Success, good.Status);
        Assert.Equal("29B112345", good.Data!.Plate);
    }

    [Fact]
    public async Task CreateVehicle_UnknownHousehold_UnknownType_InactiveType_MissingIds_AreRejected()
    {
        var household = NewHousehold("HK-1");
        var retired = _repo.AddType("Xe lam", true, isActive: false);

        var results = new[]
        {
            await Service.CreateVehicleAsync(Actor, ActorName, NewVehicle(99, Motorbike.Id)),
            await Service.CreateVehicleAsync(Actor, ActorName, NewVehicle(household, 99)),
            await Service.CreateVehicleAsync(Actor, ActorName, NewVehicle(household, retired.Id)),
            await Service.CreateVehicleAsync(Actor, ActorName, new CreateVehicleRequest { VehicleTypeId = Motorbike.Id, Plate = Plate }),
            await Service.CreateVehicleAsync(Actor, ActorName, new CreateVehicleRequest { HouseholdId = household, Plate = Plate })
        };

        Assert.All(results, r => Assert.Equal(ParkingStatus.Invalid, r.Status));
        Assert.Empty(_repo.Vehicles);
        Assert.Empty(_audit.Entries);
    }

    [Fact]
    public async Task CreateVehicle_WithSlotAssignedToSameHousehold_Works_AndSecondVehicleCannotShareIt()
    {
        var zone = await NewZoneWithParkingSlotsAsync();
        var household = NewHousehold("HK-1");
        var slotId = await AssignedSlotAsync(zone, household);

        var first = await Service.CreateVehicleAsync(Actor, ActorName, NewVehicle(household, Motorbike.Id, slotId: slotId));
        var second = await Service.CreateVehicleAsync(Actor, ActorName, NewVehicle(household, Motorbike.Id, "30A12345", slotId));

        Assert.Equal(ParkingStatus.Success, first.Status);
        Assert.Equal("B1-01-01", first.Data!.SlotCode);
        Assert.Equal(slotId, first.Data.SlotId);
        Assert.Equal(ParkingStatus.Conflict, second.Status);
        Assert.Single(_repo.Vehicles);
    }

    [Fact]
    public async Task CreateVehicle_SlotNotAssignedToThisHousehold_IsRejected()
    {
        var zone = await NewZoneWithParkingSlotsAsync();
        var household = NewHousehold("HK-1");
        var other = NewHousehold("HK-2");
        var assignedToOther = await AssignedSlotAsync(zone, other, index: 0);
        var notAssigned = zone.Slots[1].Id;

        var results = new[]
        {
            await Service.CreateVehicleAsync(Actor, ActorName, NewVehicle(household, Motorbike.Id, slotId: assignedToOther)),
            await Service.CreateVehicleAsync(Actor, ActorName, NewVehicle(household, Motorbike.Id, slotId: notAssigned)),
            await Service.CreateVehicleAsync(Actor, ActorName, NewVehicle(household, Motorbike.Id, slotId: 999))
        };

        Assert.All(results, r => Assert.Equal(ParkingStatus.Invalid, r.Status));
        Assert.Empty(_repo.Vehicles);
    }

    // ===== Sửa, ngừng gửi =====

    [Fact]
    public async Task UpdateVehicle_ChangesPlateAndType_KeepingOwnPlateIsAllowed()
    {
        var household = NewHousehold("HK-1");
        var car = _repo.AddType("Ô tô", true);
        var created = (await Service.CreateVehicleAsync(Actor, ActorName, NewVehicle(household, Motorbike.Id))).Data!;
        _audit.Entries.Clear();

        var same = await Service.UpdateVehicleAsync(Actor, ActorName, created.Id,
            new UpdateVehicleRequest { VehicleTypeId = Motorbike.Id, Plate = "29a-123.45" });
        var changed = await Service.UpdateVehicleAsync(Actor, ActorName, created.Id,
            new UpdateVehicleRequest { VehicleTypeId = car.Id, Plate = "30A-1234" });

        Assert.Equal(ParkingStatus.Success, same.Status);
        Assert.Equal(ParkingStatus.Success, changed.Status);
        var vehicle = Assert.Single(_repo.Vehicles);
        Assert.Equal("30A1234", vehicle.Plate);
        Assert.Equal(car.Id, vehicle.VehicleTypeId);
        Assert.Equal("Ô tô", changed.Data!.VehicleTypeName);
        Assert.All(_audit.Entries, e => Assert.Equal(AuditAction.UpdateVehicle, e.Action));
        Assert.False(_audit.AnyEntryContains("30A1234"));
        Assert.False(_audit.AnyEntryContains(Plate));
    }

    [Fact]
    public async Task UpdateVehicle_PlateOfAnotherVehicle_IsRejected_AndNothingChanges()
    {
        var household = NewHousehold("HK-1");
        await Service.CreateVehicleAsync(Actor, ActorName, NewVehicle(household, Motorbike.Id, "29A12345"));
        var second = (await Service.CreateVehicleAsync(Actor, ActorName, NewVehicle(household, Motorbike.Id, "30A12345"))).Data!;
        _audit.Entries.Clear();

        var result = await Service.UpdateVehicleAsync(Actor, ActorName, second.Id,
            new UpdateVehicleRequest { VehicleTypeId = Motorbike.Id, Plate = "29a 123.45" });

        Assert.Equal(ParkingStatus.Conflict, result.Status);
        Assert.Equal("30A12345", _repo.Vehicles.First(v => v.Id == second.Id).Plate);
        Assert.Empty(_audit.Entries);
    }

    [Fact]
    public async Task UpdateVehicle_NotFound_InactiveType_Missing_Stopped_AreRejected()
    {
        var household = NewHousehold("HK-1");
        var retired = _repo.AddType("Xe lam", true, isActive: false);
        var vehicle = (await Service.CreateVehicleAsync(Actor, ActorName, NewVehicle(household, Motorbike.Id))).Data!;
        _audit.Entries.Clear();

        var missing = await Service.UpdateVehicleAsync(Actor, ActorName, 99,
            new UpdateVehicleRequest { VehicleTypeId = Motorbike.Id, Plate = Plate });
        var toRetired = await Service.UpdateVehicleAsync(Actor, ActorName, vehicle.Id,
            new UpdateVehicleRequest { VehicleTypeId = retired.Id, Plate = Plate });
        var noType = await Service.UpdateVehicleAsync(Actor, ActorName, vehicle.Id, new UpdateVehicleRequest { Plate = Plate });
        await Service.StopVehicleAsync(Actor, ActorName, vehicle.Id);
        _audit.Entries.Clear();
        var stopped = await Service.UpdateVehicleAsync(Actor, ActorName, vehicle.Id,
            new UpdateVehicleRequest { VehicleTypeId = Motorbike.Id, Plate = "30A12345" });

        Assert.Equal(ParkingStatus.NotFound, missing.Status);
        Assert.Equal(ParkingStatus.Invalid, toRetired.Status);
        Assert.Equal(ParkingStatus.Invalid, noType.Status);
        Assert.Equal(ParkingStatus.Conflict, stopped.Status);
        Assert.Equal(Plate, _repo.Vehicles.Single().Plate);
        Assert.Empty(_audit.Entries);
    }

    [Fact]
    public async Task UpdateVehicle_CanMoveToAnotherSlotOfTheSameHousehold_AndClearIt()
    {
        var zone = await NewZoneWithParkingSlotsAsync();
        var household = NewHousehold("HK-1");
        var slotA = await AssignedSlotAsync(zone, household, 0);
        var slotB = await AssignedSlotAsync(zone, household, 1);
        var vehicle = (await Service.CreateVehicleAsync(Actor, ActorName, NewVehicle(household, Motorbike.Id, slotId: slotA))).Data!;

        var moved = await Service.UpdateVehicleAsync(Actor, ActorName, vehicle.Id,
            new UpdateVehicleRequest { VehicleTypeId = Motorbike.Id, Plate = Plate, SlotId = slotB });
        var cleared = await Service.UpdateVehicleAsync(Actor, ActorName, vehicle.Id,
            new UpdateVehicleRequest { VehicleTypeId = Motorbike.Id, Plate = Plate, SlotId = null });

        Assert.Equal(slotB, moved.Data!.SlotId);
        Assert.Equal("B1-01-02", moved.Data.SlotCode);
        Assert.Null(cleared.Data!.SlotId);
        Assert.Null(_repo.Vehicles.Single().SlotId);
    }

    [Fact]
    public async Task StopVehicle_FreesSlotAndKeepsHistory_AndPlateCanBeRegisteredAgain()
    {
        var zone = await NewZoneWithParkingSlotsAsync();
        var household = NewHousehold("HK-1");
        var other = NewHousehold("HK-2");
        var slotId = await AssignedSlotAsync(zone, household);
        var vehicle = (await Service.CreateVehicleAsync(Actor, ActorName, NewVehicle(household, Motorbike.Id, slotId: slotId))).Data!;
        _audit.Entries.Clear();

        var stop = await Service.StopVehicleAsync(Actor, ActorName, vehicle.Id);
        var again = await Service.StopVehicleAsync(Actor, ActorName, vehicle.Id);
        var reuse = await Service.CreateVehicleAsync(Actor, ActorName, NewVehicle(other, Motorbike.Id, Plate));

        Assert.Equal(ParkingStatus.Success, stop.Status);
        Assert.False(stop.Data!.IsActive);
        Assert.Null(stop.Data.SlotId);
        var stored = _repo.Vehicles.First(v => v.Id == vehicle.Id);
        Assert.False(stored.IsActive);
        Assert.Null(stored.SlotId);
        Assert.Equal(Plate, stored.Plate);
        Assert.Equal(ParkingStatus.Conflict, again.Status);
        Assert.Equal(ParkingStatus.Success, reuse.Status);
        Assert.Equal(2, _repo.Vehicles.Count);
        Assert.Equal([AuditAction.StopVehicle, AuditAction.CreateVehicle], _audit.Entries.Select(e => e.Action));
        Assert.False(_audit.AnyEntryContains(Plate));
    }

    [Fact]
    public async Task StopVehicle_NotFound_IsRejected()
    {
        var result = await Service.StopVehicleAsync(Actor, ActorName, 99);

        Assert.Equal(ParkingStatus.NotFound, result.Status);
        Assert.Empty(_audit.Entries);
    }

    // ===== Hạn mức (n − 1) (G6-1, G6-10, G6-11, G6-16) =====

    private Task<ParkingOperationResult<VehicleResponse>> RegisterAsync(int household, int typeId, string? plate) =>
        Service.CreateVehicleAsync(Actor, ActorName, NewVehicle(household, typeId, plate));

    [Theory]
    [InlineData(0, 0)]
    [InlineData(1, 0)]
    [InlineData(2, 1)]
    [InlineData(3, 2)]
    [InlineData(5, 4)]
    public void VehicleLimit_IsMembersMinusOne_NeverNegative(int members, int limit)
    {
        Assert.Equal(limit, ParkingRules.VehicleLimit(members));
    }

    [Fact]
    public async Task ThirdVehicle_OfThreePersonHousehold_IsRejected_NothingSaved_NotAudited()
    {
        var household = NewHousehold("HK-1", members: 3);
        Assert.Equal(ParkingStatus.Success, (await RegisterAsync(household, Motorbike.Id, "29A10001")).Status);
        Assert.Equal(ParkingStatus.Success, (await RegisterAsync(household, Motorbike.Id, "29A10002")).Status);
        _audit.Entries.Clear();

        var third = await RegisterAsync(household, Motorbike.Id, "29A10003");

        Assert.Equal(ParkingStatus.LimitExceeded, third.Status);
        Assert.Equal("Hộ HK-1 có 3 nhân khẩu nên được gửi tối đa 2 xe; đang có 2 xe.", third.Message);
        Assert.Equal(2, _repo.Vehicles.Count);
        Assert.Empty(_audit.Entries);
    }

    [Fact]
    public async Task OnePersonHousehold_CannotRegisterEvenTheFirstVehicle()
    {
        var household = NewHousehold("HK-1", members: 1);

        var result = await RegisterAsync(household, Motorbike.Id, Plate);

        Assert.Equal(ParkingStatus.LimitExceeded, result.Status);
        Assert.Contains("tối đa 0 xe", result.Message);
        Assert.Empty(_repo.Vehicles);
        Assert.Empty(_audit.Entries);
    }

    [Fact]
    public async Task HouseholdWithoutResidents_IsRejectedWithItsOwnMessage()
    {
        var household = NewHousehold("HK-1", members: 0);

        var result = await RegisterAsync(household, Bicycle.Id, null);

        Assert.Equal(ParkingStatus.Invalid, result.Status);
        Assert.Contains("không còn nhân khẩu", result.Message);
        Assert.Empty(_repo.Vehicles);
        Assert.Empty(_audit.Entries);
    }

    [Fact]
    public async Task TwoPersonHousehold_GetsExactlyOneVehicle()
    {
        var household = NewHousehold("HK-1", members: 2);

        var first = await RegisterAsync(household, Motorbike.Id, "29A10001");
        var second = await RegisterAsync(household, Motorbike.Id, "29A10002");

        Assert.Equal(ParkingStatus.Success, first.Status);
        Assert.Equal(ParkingStatus.LimitExceeded, second.Status);
        Assert.Single(_repo.Vehicles);
    }

    [Fact]
    public async Task BicyclesCountToo_MotorbikePlusBicycleFillsAThreePersonHousehold()
    {
        var household = NewHousehold("HK-1", members: 3);
        await RegisterAsync(household, Motorbike.Id, "29A10001");
        await RegisterAsync(household, Bicycle.Id, null);

        var next = await RegisterAsync(household, Bicycle.Id, null);

        Assert.Equal(ParkingStatus.LimitExceeded, next.Status);
        Assert.Equal(2, _repo.Vehicles.Count);
    }

    [Fact]
    public async Task StoppedVehicle_DoesNotCount_SoAnotherCanBeRegistered()
    {
        var household = NewHousehold("HK-1", members: 2);
        var first = (await RegisterAsync(household, Motorbike.Id, "29A10001")).Data!;
        await Service.StopVehicleAsync(Actor, ActorName, first.Id);

        var again = await RegisterAsync(household, Motorbike.Id, "29A10002");

        Assert.Equal(ParkingStatus.Success, again.Status);
        Assert.Equal(2, _repo.Vehicles.Count);
    }

    [Fact]
    public async Task ShrunkHousehold_KeepsItsVehicles_CanStillEdit_CannotAddMore()
    {
        var household = NewHousehold("HK-1", members: 3);
        var first = (await RegisterAsync(household, Motorbike.Id, "29A10001")).Data!;
        await RegisterAsync(household, Motorbike.Id, "29A10002");
        _repo.Members[household] = 2;   // một người chuyển đi
        _audit.Entries.Clear();

        var edit = await Service.UpdateVehicleAsync(Actor, ActorName, first.Id,
            new UpdateVehicleRequest { VehicleTypeId = Motorbike.Id, Plate = "29A10009" });
        var add = await RegisterAsync(household, Motorbike.Id, "29A10003");

        Assert.Equal(ParkingStatus.Success, edit.Status);
        Assert.Equal(ParkingStatus.LimitExceeded, add.Status);
        Assert.Contains("tối đa 1 xe; đang có 2 xe", add.Message);
        Assert.Equal(2, _repo.Vehicles.Count(v => v.IsActive));
        Assert.Single(_audit.Entries);
    }

    [Fact]
    public async Task LimitReachedBetweenCheckAndSave_IsReportedAsLimit_NotAudited()
    {
        var household = NewHousehold("HK-1", members: 3);
        _repo.NextAddResult = VehicleSaveResult.LimitExceeded;

        var result = await RegisterAsync(household, Motorbike.Id, Plate);

        Assert.Equal(ParkingStatus.LimitExceeded, result.Status);
        Assert.Empty(_repo.Vehicles);
        Assert.Empty(_audit.Entries);
    }

    [Fact]
    public async Task HouseholdQuotas_ReportLimitAndActiveVehiclesOnly()
    {
        var a = NewHousehold("HK-1", members: 4);
        var b = NewHousehold("HK-2", members: 1);
        var first = (await RegisterAsync(a, Motorbike.Id, "29A10001")).Data!;
        await RegisterAsync(a, Motorbike.Id, "29A10002");
        await Service.StopVehicleAsync(Actor, ActorName, first.Id);

        var quotas = await Service.GetHouseholdQuotasAsync();

        var quotaA = quotas.Single(q => q.HouseholdId == a);
        Assert.Equal((4, 3, 1), (quotaA.MemberCount, quotaA.Limit, quotaA.ActiveVehicles));
        var quotaB = quotas.Single(q => q.HouseholdId == b);
        Assert.Equal((1, 0, 0), (quotaB.MemberCount, quotaB.Limit, quotaB.ActiveVehicles));
    }

    [Fact]
    public async Task HouseholdSlots_ListOnlyThatHousehold_WithTheVehicleUsingEachSlot()
    {
        var zone = await NewZoneWithParkingSlotsAsync();
        var a = NewHousehold("HK-1");
        var b = NewHousehold("HK-2");
        var used = await AssignedSlotAsync(zone, a, 0);
        var free = await AssignedSlotAsync(zone, a, 1);
        await AssignedSlotAsync(zone, b, 2);
        var vehicle = (await Service.CreateVehicleAsync(Actor, ActorName, NewVehicle(a, Motorbike.Id, slotId: used))).Data!;

        var slots = await Service.GetHouseholdSlotsAsync(a);

        Assert.Equal([used, free], slots.Select(s => s.SlotId));
        Assert.Equal(vehicle.Id, slots[0].VehicleId);
        Assert.Null(slots[1].VehicleId);
    }

    // ===== Đọc =====

    [Fact]
    public async Task GetVehicles_FiltersByHousehold_AndByWholePlateOnly()
    {
        var a = NewHousehold("HK-1");
        var b = NewHousehold("HK-2");
        await Service.CreateVehicleAsync(Actor, ActorName, NewVehicle(a, Motorbike.Id, "29A12345"));
        await Service.CreateVehicleAsync(Actor, ActorName, NewVehicle(b, Motorbike.Id, "30B54321"));

        var ofA = await Service.GetVehiclesAsync(a, null);
        var byPlate = await Service.GetVehiclesAsync(null, " 30b-543.21");
        var partial = await Service.GetVehiclesAsync(null, "30B54");
        var all = await Service.GetVehiclesAsync(null, null);

        Assert.Equal("HK-1", Assert.Single(ofA).HouseholdNumber);
        Assert.Equal("HK-2", Assert.Single(byPlate).HouseholdNumber);
        Assert.Empty(partial);
        Assert.Equal(2, all.Count);
    }

    [Fact]
    public async Task GetZones_ReportsParkingAndAssignedCounts()
    {
        var zone = await NewZoneWithParkingSlotsAsync();
        var household = NewHousehold("HK-1");
        await AssignedSlotAsync(zone, household);

        var summary = Assert.Single(await Service.GetZonesAsync());

        Assert.Equal(4, summary.SlotCount);
        Assert.Equal(1, summary.AssignedCount);
        Assert.Equal(2, summary.Rows);
        Assert.Equal(2, summary.Cols);
    }
}

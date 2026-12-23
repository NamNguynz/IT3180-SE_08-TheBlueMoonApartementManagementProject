using BlueMoonApartementManagementConsole.Infrastructure;
using BlueMoonApartementManagementConsole.Models.DTOs;
using BlueMoonApartementManagementConsole.Models.Entities;
using BlueMoonApartementManagementConsole.Services;
using BlueMoonApartementManagementConsole.Tests.Fakes;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.Time.Testing;

namespace BlueMoonApartementManagementConsole.Tests.Services;

/// <summary>
/// Cư dân tự chọn chỗ gửi xe: xe gắn nhân khẩu + hộ nơi ở, tối đa 3 chỗ/người (cấu hình được),
/// mỗi chỗ một xe, biển số không trùng, và chỉ hủy được xe của chính mình.
/// Chạy trên kho giả trong bộ nhớ; ràng buộc DB được kiểm ở test tích hợp.
/// </summary>
public class ResidentParkingServiceTests
{
    private const int UserId = 5;
    private const string Plate = "29A12345";

    private readonly FakeParkingRepository _repo = new();
    private readonly FakeAuditService _audit = new();
    private readonly FakeNotificationPublisher _notifications = new();
    private readonly FakeTimeProvider _clock = new(new DateTimeOffset(2026, 12, 23, 8, 0, 0, TimeSpan.Zero));

    private ResidentParkingService Service(ParkingOptions? options = null) =>
        new(_repo, _audit, _notifications, Options.Create(options ?? new ParkingOptions()), _clock);

    private ResidentEntity NewResident(int householdId = 1, int userId = UserId)
    {
        // Link() của kho giả đọc số hộ khẩu từ điển Households nên hộ phải tồn tại.
        if (!_repo.Households.ContainsKey(householdId))
        {
            _repo.Households[householdId] = "HK-" + householdId;
            _repo.Members[householdId] = 2;
        }
        return new ResidentEntity
        {
            Id = userId,
            FullName = "Nguyễn Văn Cư",
            UserId = userId,
            HouseholdId = householdId,
            Household = new HouseholdEntity { Id = householdId, HouseholdNumber = "HK-" + householdId },
            ResidenceStatus = ResidenceStatus.ThuongTru
        };
    }

    /// <summary>Bãi 1 hàng, mỗi ô một trạng thái; trả về các ô theo thứ tự cột.</summary>
    private async Task<List<ParkingSlotEntity>> NewZoneAsync(params ParkingSlotStatus[] statuses)
    {
        var zone = new ParkingZoneEntity { Code = "B1", Name = "Hầm B1", Rows = 1, Cols = statuses.Length };
        for (var i = 0; i < statuses.Length; i++)
        {
            zone.Slots.Add(new ParkingSlotEntity
            {
                Row = 1, Col = i + 1, Code = $"B1-01-{i + 1:00}", Status = statuses[i]
            });
        }
        await _repo.AddZoneAsync(zone);
        return zone.Slots;
    }

    private static RegisterResidentVehicleRequest Request(int typeId, int slotId, string? plate = Plate) =>
        new() { VehicleTypeId = typeId, SlotId = slotId, Plate = plate };

    [Fact]
    public async Task Register_RecordsVehicleForResidentAndTheirHousehold_SavesAndAudits()
    {
        var resident = NewResident();
        _repo.Residents.Add(resident);
        var type = _repo.AddType("Xe máy", true);
        var slot = (await NewZoneAsync(ParkingSlotStatus.Trong))[0];

        var result = await Service().RegisterAsync(UserId, "cudan", Request(type.Id, slot.Id));

        Assert.Equal(ParkingStatus.Success, result.Status);
        var vehicle = Assert.Single(_repo.Vehicles);
        Assert.Equal(resident.HouseholdId, vehicle.HouseholdId);
        Assert.Equal(resident.Id, vehicle.ResidentId);
        Assert.Equal(slot.Id, vehicle.SlotId);
        Assert.Equal(Plate, vehicle.Plate);
        Assert.True(vehicle.IsActive);
        Assert.Equal(slot.Code, result.Data!.SlotCode);
        var log = Assert.Single(_audit.Entries);
        Assert.Equal(AuditAction.CreateVehicle, log.Action);
        Assert.Equal(UserId, log.UserId);
        var notice = Assert.Single(_notifications.Published);
        Assert.Equal(NotificationAudience.ManagementBoard, notice.Audience);
        Assert.Contains(slot.Code, notice.Content);
    }

    [Fact]
    public async Task Register_RejectsWhenResidentReachedTheConfiguredLimit()
    {
        var resident = NewResident();
        _repo.Residents.Add(resident);
        var type = _repo.AddType("Xe máy", true);
        var slots = await NewZoneAsync(ParkingSlotStatus.Trong, ParkingSlotStatus.Trong);
        await Service(new ParkingOptions { MaxSlotsPerResident = 1 })
            .RegisterAsync(UserId, "cudan", Request(type.Id, slots[0].Id));

        var result = await Service(new ParkingOptions { MaxSlotsPerResident = 1 })
            .RegisterAsync(UserId, "cudan", Request(type.Id, slots[1].Id, "29A99999"));

        Assert.Equal(ParkingStatus.LimitExceeded, result.Status);
        Assert.Contains("tối đa 1 chỗ", result.Message);
        Assert.Single(_repo.Vehicles);
    }

    [Fact]
    public async Task Register_RejectsSlotThatAlreadyHasAVehicle()
    {
        var resident = NewResident();
        _repo.Residents.Add(resident);
        var type = _repo.AddType("Xe máy", true);
        var slot = (await NewZoneAsync(ParkingSlotStatus.Trong))[0];
        await Service().RegisterAsync(UserId, "cudan", Request(type.Id, slot.Id));

        var result = await Service().RegisterAsync(UserId, "cudan", Request(type.Id, slot.Id, "29A99999"));

        Assert.Equal(ParkingStatus.Conflict, result.Status);
        Assert.Single(_repo.Vehicles);
    }

    [Fact]
    public async Task Register_RejectsDuplicatePlate()
    {
        var resident = NewResident();
        _repo.Residents.Add(resident);
        var type = _repo.AddType("Xe máy", true);
        var slots = await NewZoneAsync(ParkingSlotStatus.Trong, ParkingSlotStatus.Trong);
        await Service().RegisterAsync(UserId, "cudan", Request(type.Id, slots[0].Id));

        var result = await Service().RegisterAsync(UserId, "cudan", Request(type.Id, slots[1].Id));

        Assert.Equal(ParkingStatus.Conflict, result.Status);
        Assert.Contains("Biển số", result.Message);
    }

    [Fact]
    public async Task Register_UnlinkedAccount_IsNotFound()
    {
        var type = _repo.AddType("Xe máy", true);
        var slot = (await NewZoneAsync(ParkingSlotStatus.Trong))[0];

        var result = await Service().RegisterAsync(UserId, "cudan", Request(type.Id, slot.Id));

        Assert.Equal(ParkingStatus.NotFound, result.Status);
        Assert.Empty(_repo.Vehicles);
        Assert.Empty(_audit.Entries);
    }

    [Fact]
    public async Task Cancel_StopsOwnVehicle_AndFreesTheSlot()
    {
        var resident = NewResident();
        _repo.Residents.Add(resident);
        var type = _repo.AddType("Xe máy", true);
        var slot = (await NewZoneAsync(ParkingSlotStatus.Trong))[0];
        var created = await Service().RegisterAsync(UserId, "cudan", Request(type.Id, slot.Id));

        var result = await Service().CancelAsync(UserId, "cudan", created.Data!.Id);

        Assert.Equal(ParkingStatus.Success, result.Status);
        var vehicle = Assert.Single(_repo.Vehicles);
        Assert.False(vehicle.IsActive);
        Assert.Null(vehicle.SlotId);
        Assert.Equal(AuditAction.StopVehicle, _audit.Entries[^1].Action);
        var board = await _repo.GetResidentSlotBoardAsync();
        Assert.True(board.Single().Available);
    }

    [Fact]
    public async Task Cancel_SomeoneElsesVehicle_IsNotFound()
    {
        var owner = NewResident(householdId: 1, userId: 5);
        var other = NewResident(householdId: 2, userId: 6);
        _repo.Residents.Add(owner);
        _repo.Residents.Add(other);
        var type = _repo.AddType("Xe máy", true);
        var slot = (await NewZoneAsync(ParkingSlotStatus.Trong))[0];
        var created = await Service().RegisterAsync(owner.UserId!.Value, "cudan1", Request(type.Id, slot.Id));

        var result = await Service().CancelAsync(other.UserId!.Value, "cudan2", created.Data!.Id);

        Assert.Equal(ParkingStatus.NotFound, result.Status);
        Assert.True(Assert.Single(_repo.Vehicles).IsActive);
    }
}

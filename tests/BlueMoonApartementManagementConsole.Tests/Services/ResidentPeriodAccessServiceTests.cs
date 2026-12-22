using BlueMoonApartementManagementConsole.Repositories;
using BlueMoonApartementManagementConsole.Services;

namespace BlueMoonApartementManagementConsole.Tests.Services;

/// <summary>
/// Kỳ thu tài khoản cư dân được xem (G5-14), dùng chung cho thẻ Khoản cần đóng, lịch sử nộp, mã QR và chứng từ:
/// đang ở thì xem mọi kỳ của hộ; đã chuyển đi thì chỉ các kỳ có ngày tính phí không sau ngày chuyển đi.
/// </summary>
public class ResidentPeriodAccessServiceTests
{
    private const int UserId = 5;
    private const int ResidentId = 1;
    private const int HouseholdId = 7;
    private static readonly DateOnly MovedOutOn = new(2026, 12, 10);

    private readonly FakeRepository _repo = new();
    private readonly ResidentPeriodAccessService _service;

    public ResidentPeriodAccessServiceTests() => _service = new ResidentPeriodAccessService(_repo);

    [Fact]
    public async Task UnlinkedAccount_HasNoAccess()
    {
        Assert.Null(await _service.GetAsync(UserId));
    }

    [Theory]
    [InlineData(ResidenceStatus.ThuongTru)]
    [InlineData(ResidenceStatus.TamTru)]
    [InlineData(ResidenceStatus.TamVang)]
    public async Task StillLiving_SeesEveryPeriodOfTheHousehold(ResidenceStatus status)
    {
        _repo.Resident = new ResidentOfUser(ResidentId, HouseholdId, status);

        var access = (await _service.GetAsync(UserId))!;

        Assert.Equal((HouseholdId, (DateOnly?)null), (access.HouseholdId, access.LastChargeDate));
        Assert.True(access.CanSee(new DateOnly(2027, 1, 1)));
    }

    [Fact]
    public async Task MovedOut_SeesOnlyPeriodsChargedOnOrBeforeTheMoveOutDate()
    {
        _repo.Resident = new ResidentOfUser(ResidentId, HouseholdId, ResidenceStatus.DaChuyenDi);
        _repo.MoveOutDate = MovedOutOn;

        var access = (await _service.GetAsync(UserId))!;

        Assert.Equal(HouseholdId, access.HouseholdId);
        Assert.True(access.CanSee(new DateOnly(2026, 12, 1)));   // tính phí trước ngày chuyển: kỳ cũ
        Assert.True(access.CanSee(MovedOutOn));                  // tính phí đúng ngày chuyển: vẫn là kỳ cũ
        Assert.False(access.CanSee(new DateOnly(2026, 12, 11))); // tính phí sau ngày chuyển: kỳ mới
        Assert.False(access.CanSee(new DateOnly(2027, 1, 1)));
    }

    [Fact]
    public async Task MovedOut_WithoutMoveOutRecord_SeesNoPeriod()
    {
        _repo.Resident = new ResidentOfUser(ResidentId, HouseholdId, ResidenceStatus.DaChuyenDi);

        var access = (await _service.GetAsync(UserId))!;

        Assert.Equal(HouseholdId, access.HouseholdId);
        Assert.False(access.CanSee(new DateOnly(2000, 1, 1)));
    }

    private sealed class FakeRepository : IResidentPeriodAccessRepository
    {
        public ResidentOfUser? Resident { get; set; }
        public DateOnly? MoveOutDate { get; set; }

        public Task<ResidentOfUser?> GetResidentOfUserAsync(int userId, CancellationToken ct = default) =>
            Task.FromResult(userId == UserId ? Resident : null);

        public Task<DateOnly?> GetMoveOutDateAsync(int residentId, CancellationToken ct = default) =>
            Task.FromResult(residentId == ResidentId ? MoveOutDate : null);
    }
}

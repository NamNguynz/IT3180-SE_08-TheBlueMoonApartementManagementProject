using BlueMoonApartementManagementConsole.Models.Entities;
using BlueMoonApartementManagementConsole.Services;
using BlueMoonApartementManagementConsole.Tests.Fakes;
using Microsoft.AspNetCore.Identity;

namespace BlueMoonApartementManagementConsole.Tests.Services;

/// <summary>Trang Hồ sơ lấy ngày tạo qua service thay vì truy vấn DbContext.</summary>
public class OwnProfileInfoTests
{
    private readonly FakeAppUserRepo _repo = new();
    private readonly AccountManagementService _service;

    public OwnProfileInfoTests()
    {
        _service = new AccountManagementService(_repo, new PasswordHasher<AppUserEntity>(), new FakeAuditService(), new FakeNotificationPublisher());
    }

    [Fact]
    public async Task GetOwnInfo_ReturnsCreatedAtRolesAndMustChangeFlag()
    {
        var createdAt = new DateTimeOffset(2026, 11, 7, 3, 0, 0, TimeSpan.Zero);
        var user = _repo.Seed(new AppUserEntity
        {
            Username = "multi",
            Role = UserRole.BQT,
            CreatedAt = createdAt,
            MustChangePassword = true
        });
        user.AddRole(UserRole.CU_DAN);

        var info = await _service.GetOwnInfoAsync(user.Id);

        Assert.NotNull(info);
        Assert.Equal(createdAt, info!.CreatedAt);
        Assert.Equal([UserRole.BQT.ToString(), UserRole.CU_DAN.ToString()], info.Roles.Order());
        Assert.True(info.MustChangePassword);
    }

    [Fact]
    public async Task GetOwnInfo_UnknownUser_ReturnsNull()
    {
        Assert.Null(await _service.GetOwnInfoAsync(999));
    }
}

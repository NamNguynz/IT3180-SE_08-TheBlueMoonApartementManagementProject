using BlueMoonApartementManagementConsole.Models.DTOs;
using BlueMoonApartementManagementConsole.Models.Entities;
using BlueMoonApartementManagementConsole.Services;
using BlueMoonApartementManagementConsole.Tests.Fakes;
using Microsoft.AspNetCore.Identity;

namespace BlueMoonApartementManagementConsole.Tests.Services;

/// <summary>Quy tắc đổi vai trò đang dùng: chỉ được chuyển sang vai trò tài khoản đã được cấp.</summary>
public class SwitchRoleTests
{
    private readonly FakeAppUserRepo _repo = new();
    private readonly FakeAuditService _audit = new();
    private readonly AccountManagementService _service;
    private readonly AppUserEntity _multiRole;

    public SwitchRoleTests()
    {
        _service = new AccountManagementService(_repo, new PasswordHasher<AppUserEntity>(), _audit, new FakeNotificationPublisher());
        _multiRole = _repo.Seed("multi_role", UserRole.BQT);
        _multiRole.AddRole(UserRole.CU_DAN);
    }

    [Fact]
    public async Task Switch_ToGrantedRole_Succeeds_AndReturnsAllRoles()
    {
        var result = await _service.SwitchRoleAsync(_multiRole.Id, UserRole.CU_DAN);

        Assert.Equal(ManageStatus.Success, result.Status);
        Assert.Equal([UserRole.BQT, UserRole.CU_DAN], result.AvailableRoles!.Order());
    }

    [Fact]
    public async Task Switch_ToRoleNotGranted_IsRejected()
    {
        var result = await _service.SwitchRoleAsync(_multiRole.Id, UserRole.KE_TOAN);

        Assert.Equal(ManageStatus.Invalid, result.Status);
        Assert.Contains("không có vai trò", result.Message);
    }

    [Fact]
    public async Task Switch_UnknownAccount_IsNotFound()
    {
        var result = await _service.SwitchRoleAsync(999, UserRole.CU_DAN);

        Assert.Equal(ManageStatus.NotFound, result.Status);
    }

    [Fact]
    public async Task Switch_InactiveAccount_IsNotFound()
    {
        _multiRole.IsActive = false;

        var result = await _service.SwitchRoleAsync(_multiRole.Id, UserRole.CU_DAN);

        Assert.Equal(ManageStatus.NotFound, result.Status);
    }
}

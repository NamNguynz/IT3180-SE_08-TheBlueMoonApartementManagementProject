using System.Security.Cryptography;
using BlueMoonApartementManagementConsole.Models.DTOs;
using BlueMoonApartementManagementConsole.Models.Entities;
using BlueMoonApartementManagementConsole.Repositories;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Options;

namespace BlueMoonApartementManagementConsole.Services;


public class AccountManagementService(
    IAppUserRepo users,
    IPasswordHasher<AppUserEntity> hasher,
    IAuditService audit,
    INotificationPublisher notifications,
    IOptions<LoginLockoutOptions>? lockoutOptions = null,
    IResidentPortalRepository? residents = null) : IAccountManagementService
{
    // Số lần sai và thời gian khóa dùng chung với đăng nhập (G3, issue #69)
    private readonly LoginLockoutOptions lockout = lockoutOptions?.Value ?? new();
    private const int MaxDepth = 100;

    public async Task<IReadOnlyList<AccountDto>> GetAccountsAsync(int actorId, CancellationToken ct = default)
    {
        var all = await users.GetAllAsync(ct);
        var byId = all.ToDictionary(u => u.Id);

        return all.Select(u => new AccountDto(
                u.Id, u.Username, u.FullName, u.Role.ToString(), u.Status.ToString(),
                u.IsActive, u.GrantedById, u.LockedUntil,
                CanManage: CheckManage(byId, actorId, u.Id, out _) == ManageStatus.Success,
                Roles: u.RoleList.Select(r => r.ToString()).ToList())).ToList();
    }

    public async Task<IReadOnlyList<UnlinkedResidentResponse>> GetUnlinkedResidentsAsync(CancellationToken ct = default)
    {
        if (residents is null) return [];
        return (await residents.GetUnlinkedResidentsAsync(ct))
            .Select(r => new UnlinkedResidentResponse(r.Id, r.FullName, r.Household?.HouseholdNumber ?? string.Empty))
            .ToList();
    }

    public async Task<ManageResult> CreateAsync(int actorId, CreateAccountRequest req, CancellationToken ct = default)
    {
        var byId = (await users.GetAllAsync(ct)).ToDictionary(u => u.Id);
        if (!byId.TryGetValue(actorId, out var actor) || !IsActiveBqt(actor))
            return new(ManageStatus.Forbidden);

        var username = req.Username?.Trim() ?? string.Empty;
        var fullName = req.FullName?.Trim() ?? string.Empty;
        var role = req.Role ?? UserRole.CU_DAN;

        if (username.Length is < 3 or > 50)
            return new(ManageStatus.Invalid, Message: "Tài khoản phải từ 3 đến 50 ký tự.");
        if (fullName.Length is 0 or > 100)
            return new(ManageStatus.Invalid, Message: "Tên người dùng phải từ 1 đến 100 ký tự.");
        if (!Enum.IsDefined(role))
            return new(ManageStatus.Invalid, Message: "Vai trò không hợp lệ.");
        if (await users.UsernameExistsAsync(username, ct))
            return new(ManageStatus.Conflict, Message: "Tài khoản này đã tồn tại.");

        // Hồ sơ nhân khẩu liên kết là không bắt buộc; nếu chọn thì phải tồn tại và chưa có tài khoản.
        ResidentEntity? resident = null;
        if (req.ResidentId is int residentId)
        {
            if (residents is null)
                return new(ManageStatus.Invalid, Message: "Không liên kết được hồ sơ nhân khẩu.");
            resident = await residents.GetResidentByIdAsync(residentId, ct);
            if (resident is null)
                return new(ManageStatus.NotFound, Message: "Không tìm thấy nhân khẩu.");
            if (resident.UserId is not null)
                return new(ManageStatus.Conflict, Message: "Nhân khẩu đã được liên kết với tài khoản khác.");
        }

        var tempPassword = GenerateTempPassword();
        var user = new AppUserEntity
        {
            Username = username,
            FullName = fullName,
            Role = role,
            Status = UserStatus.Approved,
            IsActive = true,
            GrantedById = actor.Id,
            ApprovedById = actor.Id,
            ApprovedAt = DateTimeOffset.UtcNow,
            MustChangePassword = true
        };
        user.AddRole(role);
        user.PasswordHash = hasher.HashPassword(user, tempPassword);

        await users.AddAsync(user, ct);
        await users.SaveChangesAsync(ct);

        if (resident is not null)
        {
            resident.UserId = user.Id;
            await residents!.SaveChangesAsync(ct);
        }

        await audit.LogAsync(AuditAction.CreateAccount, actor.Username, actor.Id, user.Id.ToString(),
            $"Tạo tài khoản {user.Username}, vai trò {role}" +
            (resident is null ? "" : $", gắn hồ sơ nhân khẩu #{resident.Id}"), ct);

        return new(ManageStatus.Success, TempPassword: tempPassword, Id: user.Id);
    }

    public async Task<ManageResult> GrantRoleAsync(int actorId, int targetId, UserRole role, CancellationToken ct = default)
    {
        if (!Enum.IsDefined(role))
            return new(ManageStatus.Invalid, Message: "Vai trò không hợp lệ.");

        var (status, byId, target) = await CheckAsync(actorId, targetId, ct);
        if (status != ManageStatus.Success) return new(status);

        if (target!.HasRole(role))
            return new(ManageStatus.Conflict, Message: "Tài khoản đã có vai trò này.");

        target.AddRole(role);
        await users.SaveChangesAsync(ct);

        await audit.LogAsync(AuditAction.GrantRole, byId[actorId].Username, actorId,
            target.Id.ToString(), $"Cấp vai trò {role} cho {target.Username}", ct);

        // Hàng đợi BQT: thay đổi quyền của tài khoản phải hiện cho cả Ban quản trị.
        await notifications.NotifyManagementBoardAsync(
            "Cấp quyền tài khoản",
            $"{byId[actorId].Username} đã cấp vai trò {role} cho {target.Username}.",
            actorId, ct);

        return new(ManageStatus.Success);
    }

    public async Task<ManageResult> RevokeRoleAsync(int actorId, int targetId, UserRole role, CancellationToken ct = default)
    {
        if (!Enum.IsDefined(role))
            return new(ManageStatus.Invalid, Message: "Vai trò không hợp lệ.");

        var (status, byId, target) = await CheckAsync(actorId, targetId, ct);
        if (status != ManageStatus.Success) return new(status);

        if (!target!.HasRole(role))
            return new(ManageStatus.Conflict, Message: "Tài khoản không có vai trò này.");

        if (!target.RemoveRole(role))
            return new(ManageStatus.Invalid, Message: "Tài khoản phải còn ít nhất một vai trò.");

        await users.SaveChangesAsync(ct);

        await audit.LogAsync(AuditAction.RevokeRole, byId[actorId].Username, actorId,
            target.Id.ToString(), $"Xóa vai trò {role} của {target.Username}", ct);

        return new(ManageStatus.Success);
    }

    /// <summary>
    /// BQT/Kế toán tự cộng vai trò Cư dân cho chính mình (ví dụ vừa là quản lý vừa là cư dân).
    /// Tự động Approved và ghi nhật ký; không đụng tới các vai trò đang có.
    /// </summary>
    public async Task<ManageResult> AddResidentRoleAsync(int userId, CancellationToken ct = default)
    {
        var user = await users.GetByIdAsync(userId, ct);
        if (user is null) return new(ManageStatus.NotFound);
        if (!user.HasRole(UserRole.BQT) && !user.HasRole(UserRole.KE_TOAN))
            return new(ManageStatus.Forbidden);
        if (!user.IsActive || user.Status != UserStatus.Approved)
            return new(ManageStatus.Forbidden);

        if (user.HasRole(UserRole.CU_DAN))
            return new(ManageStatus.Conflict, Message: "Tài khoản đã có vai trò Cư dân.");

        user.AddRole(UserRole.CU_DAN);
        user.Status = UserStatus.Approved;
        await users.SaveChangesAsync(ct);

        await audit.LogAsync(AuditAction.GrantRole, user.Username, user.Id, user.Id.ToString(),
            "Tự thêm vai trò Cư dân", ct);

        return new(ManageStatus.Success);
    }

    public async Task<ManageResult> SetActiveAsync(int actorId, int targetId, bool active, CancellationToken ct = default)
    {
        var (status, byId, target) = await CheckAsync(actorId, targetId, ct);
        if (status != ManageStatus.Success) return new(status);

        if (target!.IsActive == active)
            return new(ManageStatus.Conflict, Message: active ? "Tài khoản đang hoạt động." : "Tài khoản đã bị vô hiệu hóa.");

        target.IsActive = active;
        await users.SaveChangesAsync(ct);

        await audit.LogAsync(active ? AuditAction.EnableAccount : AuditAction.DisableAccount,
            byId[actorId].Username, actorId, target.Id.ToString(), $"Tài khoản {target.Username}", ct);

        return new(ManageStatus.Success);
    }

    public async Task<ManageResult> UnlockAsync(int actorId, int targetId, CancellationToken ct = default)
    {
        var (status, byId, target) = await CheckAsync(actorId, targetId, ct);
        if (status != ManageStatus.Success) return new(status);

        target!.FailedAttempts = 0;
        target.LockedUntil = null;
        await users.SaveChangesAsync(ct);

        await audit.LogAsync(AuditAction.UnlockAccount, byId[actorId].Username, actorId, target.Id.ToString(), $"Mở khóa tài khoản {target.Username}", ct);

        return new(ManageStatus.Success);
    }

    public async Task<ManageResult> ResetPasswordAsync(int actorId, int targetId, CancellationToken ct = default)
    {
        var (status, byId, target) = await CheckAsync(actorId, targetId, ct);
        if (status != ManageStatus.Success) return new(status);

        var tempPassword = GenerateTempPassword();
        target!.PasswordHash = hasher.HashPassword(target, tempPassword);
        target.MustChangePassword = true;
        // Mọi phiên đang mở của tài khoản này bị đăng xuất (G2)
        target.SecurityStamp = AppUserEntity.NewSecurityStamp();
        target.FailedAttempts = 0;
        target.LockedUntil = null;
        await users.SaveChangesAsync(ct);

        await audit.LogAsync(AuditAction.ResetPassword, byId[actorId].Username, actorId, target.Id.ToString(), $"Cấp lại mật khẩu cho {target.Username}", ct);

        return new(ManageStatus.Success, TempPassword: tempPassword);
    }

    public async Task<ManageResult> ChangeOwnPasswordAsync(int userId, ChangePasswordRequest req, CancellationToken ct = default)
    {
        var user = await users.GetByIdAsync(userId, ct);
        if (user is null) return new(ManageStatus.NotFound);

        // G3 (issue #69): dùng chung bộ đếm sai và thời gian khóa với đăng nhập (AuthService)
        var now = DateTimeOffset.UtcNow;
        var lockedMessage = $"Tài khoản tạm bị khóa do nhập sai mật khẩu nhiều lần. Vui lòng đăng nhập lại sau {lockout.Minutes} phút.";
        if (user.LockedUntil is { } until && until > now)
        {
            await audit.LogAsync(AuditAction.LoginLocked, user.Username, user.Id, user.Id.ToString(),
                $"Đổi mật khẩu khi đang bị khóa, khóa đến {until.ToLocalTime():HH:mm:ss dd/MM/yyyy}", ct);
            return new(ManageStatus.Locked, Message: lockedMessage);
        }

        if (hasher.VerifyHashedPassword(user, user.PasswordHash, req.CurrentPassword) == PasswordVerificationResult.Failed)
        {
            var attempt = ++user.FailedAttempts;
            var locked = attempt >= lockout.MaxFailedAttempts;
            if (locked)
            {
                user.LockedUntil = now.Add(lockout.Duration);
                user.FailedAttempts = 0;
                // Đăng xuất mọi phiên đang mở (cùng cơ chế G2), để người dùng máy bị bỏ quên không ở lại được trong app
                user.SecurityStamp = AppUserEntity.NewSecurityStamp();
            }
            await users.SaveChangesAsync(ct);
            await audit.LogAsync(AuditAction.LoginFailed, user.Username, user.Id, user.Id.ToString(),
                $"Sai mật khẩu hiện tại khi đổi mật khẩu, lần {attempt}", ct);

            if (!locked)
                return new(ManageStatus.Invalid, Message: "Mật khẩu hiện tại không đúng.");

            await audit.LogAsync(AuditAction.LoginLocked, user.Username, user.Id, user.Id.ToString(),
                $"Khóa đến {user.LockedUntil!.Value.ToLocalTime():HH:mm:ss dd/MM/yyyy}, đăng xuất mọi phiên", ct);
            return new(ManageStatus.Locked, Message: lockedMessage);
        }

        if (!PasswordRules.HasValidLength(req.NewPassword))
            return new(ManageStatus.Invalid,
                Message: $"Mật khẩu mới phải từ {PasswordRules.MinLength} đến {PasswordRules.MaxLength} ký tự.");

        if (req.NewPassword == req.CurrentPassword)
            return new(ManageStatus.Invalid, Message: "Mật khẩu mới phải khác mật khẩu hiện tại.");

        user.PasswordHash = hasher.HashPassword(user, req.NewPassword);
        user.MustChangePassword = false;
        user.PasswordChangedAt = DateTimeOffset.UtcNow;
        user.FailedAttempts = 0;
        user.LockedUntil = null;
        // Các phiên khác bị đăng xuất (G2). Phiên đang đổi được ProfileController cấp lại cookie với mã mới
        user.SecurityStamp = AppUserEntity.NewSecurityStamp();
        await users.SaveChangesAsync(ct);

        await audit.LogAsync(AuditAction.ChangePassword, user.Username, user.Id, user.Id.ToString(), null, ct);

        // Trả mã bảo mật mới để controller cấp lại cookie cho phiên đang đổi mật khẩu.
        return new(ManageStatus.Success, SecurityStamp: user.SecurityStamp);
    }

    /// <summary>
    /// Kiểm tra tài khoản có vai trò muốn chuyển sang không. Việc ký lại cookie là hạ tầng HTTP,
    /// controller chỉ dựng claim từ kết quả này.
    /// </summary>
    public async Task<SwitchRoleResult> SwitchRoleAsync(int userId, UserRole role, CancellationToken ct = default)
    {
        var user = await users.GetByIdAsync(userId, ct);
        if (user is null || !user.IsActive)
            return new(ManageStatus.NotFound, Message: "Không tìm thấy tài khoản.");

        var available = user.RoleList;
        if (!available.Contains(role))
            return new(ManageStatus.Invalid, Message: "Tài khoản không có vai trò này.");

        return new(ManageStatus.Success, available);
    }

    /// <summary>Thông tin tài khoản cho trang Hồ sơ; View không đọc DbContext trực tiếp.</summary>
    public async Task<ProfileInfoResponse?> GetOwnInfoAsync(int userId, CancellationToken ct = default)
    {
        var user = await users.GetByIdAsync(userId, ct);
        if (user is null) return null;

        // SĐT/email lấy từ nhân khẩu đã liên kết với tài khoản (nếu có), không bắt buộc.
        var contact = residents is null
            ? (PhoneNumber: (string?)null, Email: (string?)null)
            : await residents.GetContactByUserIdAsync(userId, ct);

        return new ProfileInfoResponse(
            user.CreatedAt,
            user.RoleList.Select(role => role.ToString()).ToList(),
            user.MustChangePassword,
            contact.PhoneNumber,
            contact.Email);
    }

    // ===== Phạm vi thao tác =====

    private async Task<(ManageStatus Status, Dictionary<int, AppUserEntity> ById, AppUserEntity? Target)> CheckAsync(
        int actorId, int targetId, CancellationToken ct)
    {
        var byId = (await users.GetAllAsync(ct)).ToDictionary(u => u.Id);
        var status = CheckManage(byId, actorId, targetId, out var target);
        return (status, byId, target);
    }

    private static ManageStatus CheckManage(
        IReadOnlyDictionary<int, AppUserEntity> byId, int actorId, int targetId, out AppUserEntity? target)
    {
        target = null;

        if (!byId.TryGetValue(actorId, out var actor) || !IsActiveBqt(actor))
            return ManageStatus.Forbidden;

        if (!byId.TryGetValue(targetId, out target))
            return ManageStatus.NotFound;

        if (target.Id == actor.Id)
            return ManageStatus.Self;

        // Cư dân thuần (không có vai trò BQT/Kế toán): mọi BQT đều thao tác được
        if (!target.HasRole(UserRole.BQT) && !target.HasRole(UserRole.KE_TOAN))
            return ManageStatus.Success;

        // BQT và Kế toán: chỉ thao tác trên nhánh do mình cấp, ở mọi độ sâu
        return IsAncestor(actor.Id, target, byId) ? ManageStatus.Success : ManageStatus.Forbidden;
    }

    private static bool IsAncestor(int ancestorId, AppUserEntity node, IReadOnlyDictionary<int, AppUserEntity> byId)
    {
        var current = node.GrantedById;
        var depth = 0;

        while (current is int id && depth++ < MaxDepth)
        {
            if (id == ancestorId) return true;
            if (!byId.TryGetValue(id, out var parent)) return false;
            current = parent.GrantedById;
        }

        return false;
    }

    private static bool IsActiveBqt(AppUserEntity u) =>
        u.HasRole(UserRole.BQT) && u.Status == UserStatus.Approved && u.IsActive;

    private static string GenerateTempPassword(int length = 12)
    {
        const string chars = "ABCDEFGHJKLMNPQRSTUVWXYZabcdefghjkmnpqrstuvwxyz23456789";
        return string.Create(length, chars, (span, set) =>
        {
            for (var i = 0; i < span.Length; i++)
                span[i] = set[RandomNumberGenerator.GetInt32(set.Length)];
        });
    }
}

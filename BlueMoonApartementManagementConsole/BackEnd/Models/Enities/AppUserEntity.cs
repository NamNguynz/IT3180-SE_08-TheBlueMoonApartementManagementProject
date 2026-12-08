using System.ComponentModel.DataAnnotations.Schema;

namespace BlueMoonApartementManagementConsole.BackEnd.Models.Enities
{
    public enum UserRole
    {
        BQT,
        KE_TOAN,
        CU_DAN
    }
    public enum UserStatus
    {
        PendingApproval,
        Approved
    }
    public class AppUserEntity
    {
        public int Id { get; set; }
        public string Username { get; set; } = string.Empty;
        public string PasswordHash { get; set; } = string.Empty;
        public string FullName { get; set; } = string.Empty;
        public UserRole Role { get; set; }
        public UserStatus Status { get; set; } = UserStatus.PendingApproval;
        public int? ApprovedById { get; set; }
        public DateTimeOffset? ApprovedAt { get; set; }
        public bool IsActive { get; set; } = true;
        public int FailedAttempts { get; set; }
        public DateTimeOffset? LockedUntil { get; set; }
        public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
        public int? GrantedById { get; set; }          // người cấp tài khoản; null với admin gốc và cư dân tự đăng ký chưa duyệt
        public bool MustChangePassword { get; set; }   // true khi mật khẩu do BQT cấp lại, buộc đổi ở lần đăng nhập sau
        public DateTimeOffset? PasswordChangedAt { get; set; }

        /// <summary>
        /// Mã ngẫu nhiên ghi vào cookie lúc đăng nhập. Đổi mật khẩu hoặc được cấp lại mật khẩu thì đổi mã,
        /// mọi phiên đang mở mang mã cũ bị đăng xuất ở request kế tiếp (lỗi G2, PBI-027).
        /// </summary>
        public string SecurityStamp { get; set; } = NewSecurityStamp();

        /// <summary>Các vai trò được cấp cho tài khoản (bảng user_roles).</summary>
        public ICollection<UserRoleEntity> Roles { get; set; } = new List<UserRoleEntity>();

        /// <summary>
        /// Danh sách vai trò hiện có, gồm cả vai trò chính (users.Role) để dữ liệu cũ và test
        /// chỉ ghi users.Role vẫn hoạt động. Sắp xếp mạnh nhất trước: BQT &gt; KE_TOAN &gt; CU_DAN.
        /// </summary>
        [NotMapped]
        public IReadOnlyList<UserRole> RoleList =>
            Roles.Select(r => r.Role).Append(Role).Distinct()
                .OrderByDescending(RolePriority).ToList();

        public bool HasRole(UserRole role) => RoleList.Contains(role);

        /// <summary>Thêm một vai trò nếu chưa có, rồi cập nhật users.Role = vai trò mạnh nhất.</summary>
        public void AddRole(UserRole role)
        {
            if (!HasRole(role))
                Roles.Add(new UserRoleEntity { UserId = Id, Role = role });
            Role = StrongestRole(RoleList);
        }

        /// <summary>Xóa một vai trò; không cho xóa vai trò cuối cùng của tài khoản.</summary>
        public bool RemoveRole(UserRole role)
        {
            var current = RoleList;
            if (current.Count <= 1 || !current.Contains(role)) return false;

            // Vai trò chính (users.Role) có thể chưa có dòng trong user_roles: ghi bù các vai trò còn lại
            foreach (var remaining in current.Where(r => r != role))
            {
                if (!Roles.Any(r => r.Role == remaining))
                    Roles.Add(new UserRoleEntity { UserId = Id, Role = remaining });
            }

            foreach (var row in Roles.Where(r => r.Role == role).ToList())
                Roles.Remove(row);

            Role = StrongestRole(Roles.Select(r => r.Role));
            return true;
        }

        public static int RolePriority(UserRole role) => role switch
        {
            UserRole.BQT => 3,
            UserRole.KE_TOAN => 2,
            _ => 1
        };

        public static UserRole StrongestRole(IEnumerable<UserRole> roles) =>
            roles.OrderByDescending(RolePriority).First();

        public static string NewSecurityStamp() => Guid.NewGuid().ToString("N");
    }
}

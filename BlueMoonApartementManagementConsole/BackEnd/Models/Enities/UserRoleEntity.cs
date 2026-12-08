namespace BlueMoonApartementManagementConsole.BackEnd.Models.Enities
{
    /// <summary>
    /// Một vai trò của tài khoản. Một tài khoản có thể có nhiều vai trò (BQT, KE_TOAN, CU_DAN);
    /// users.Role vẫn giữ vai trò mạnh nhất để tương thích dữ liệu và báo cáo cũ.
    /// </summary>
    public class UserRoleEntity
    {
        public int Id { get; set; }
        public int UserId { get; set; }
        public UserRole Role { get; set; }
        public int? GrantedById { get; set; }      // người cấp vai trò; null khi tự đăng ký / cư dân tự thêm
        public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;

        public AppUserEntity? User { get; set; }
    }
}

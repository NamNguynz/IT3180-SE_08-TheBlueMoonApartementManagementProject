using BlueMoonApartementManagementConsole.Models.Entities;

namespace BlueMoonApartementManagementConsole.Models.DTOs
{
    // Role trên LoginRequest chỉ còn để tương thích mã cũ; đăng nhập không kiểm tra tư cách,
    // vai trò hiển thị lấy theo danh sách vai trò của tài khoản (mạnh nhất trước).
    public record LoginRequest(string Username, string Password, UserRole? Role = null);
    // Đăng ký tự phục vụ luôn tạo tài khoản Cư dân; các vai trò khác do BQT cấp sau.
    public record RegisterRequest(string Username, string Password, string FullName, UserRole? Role = null);
    public record PendingUserDto(
        int Id, string Username, string FullName, string Role, DateTimeOffset CreatedAt,
        IReadOnlyList<string>? Roles = null);
    public record ApiError(string Code, string Message);
    public record ManageResult(
        ManageStatus Status,
        string? TempPassword = null,   // chỉ có khi tạo hoặc cấp lại mật khẩu; hiển thị một lần
        int? Id = null,
        string? Message = null,
        string? SecurityStamp = null // chỉ có sau khi đổi mật khẩu, để cấp lại cookie cho phiên hiện tại
    );
    // Tạo tài khoản: Role là vai trò khởi điểm (bỏ trống thì là Cư dân);
    // ResidentId (không bắt buộc) liên kết luôn tài khoản với một hồ sơ nhân khẩu chưa có tài khoản.
    public record CreateAccountRequest(string Username, string FullName, UserRole? Role = null, int? ResidentId = null);
    public record UnlinkedResidentResponse(int Id, string FullName, string HouseholdNumber);
    public record ChangePasswordRequest(string CurrentPassword, string NewPassword);
    public record GrantRoleRequest(UserRole Role);
    public record SwitchRoleRequest(UserRole Role);
    // Kết quả đổi vai trò đang dùng trong phiên: danh sách vai trò khả dụng để controller dựng lại claim.
    public record SwitchRoleResult(
        ManageStatus Status,
        IReadOnlyList<UserRole>? AvailableRoles = null,
        string? Message = null);
    // Thông tin tài khoản đang đăng nhập cho trang Hồ sơ (không cần View truy vấn DbContext).
    public record ProfileInfoResponse(
        DateTimeOffset CreatedAt,
        IReadOnlyList<string> Roles,
        bool MustChangePassword,
        string? PhoneNumber = null,
        string? Email = null);
    public record AccountDto(
        int Id,
        string Username,
        string FullName,
        string Role,
        string Status,
        bool IsActive,
        int? GrantedById,
        DateTimeOffset? LockedUntil,
        bool CanManage,   // để UI ẩn/hiện nút thao tác
        IReadOnlyList<string>? Roles = null);
}

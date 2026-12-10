namespace BlueMoonApartementManagementConsole.Models.Entities;

/// <summary>
/// Yêu cầu của tài khoản cư dân muốn được gắn với một nhân khẩu (liên kết hồ sơ có sẵn)
/// hoặc tạo hồ sơ nhân khẩu mới. BQT duyệt thì mới có hiệu lực; dữ liệu chính thức không đổi khi chờ duyệt.
/// </summary>
public class ResidentClaimEntity
{
    public int Id { get; set; }

    /// <summary>Tài khoản gửi yêu cầu.</summary>
    public int UserId { get; set; }
    public AppUserEntity User { get; set; } = null!;

    /// <summary>Nhân khẩu được yêu cầu liên kết (đã khớp duy nhất khi gửi).</summary>
    public int ResidentId { get; set; }
    public ResidentEntity Resident { get; set; } = null!;

    public ResidentClaimKind Kind { get; set; }

    public ResidentClaimStatus Status { get; set; } = ResidentClaimStatus.ChoDuyet;

    /// <summary>Thông tin người gửi khai, giữ lại để đối chiếu khi duyệt.</summary>
    public string ProposedFullName { get; set; } = string.Empty;
    public DateTimeOffset ProposedDateOfBirth { get; set; }

    public string? Note { get; set; }

    public DateTimeOffset CreatedAt { get; set; }

    public int? ReviewedById { get; set; }
    public AppUserEntity? ReviewedBy { get; set; }
    public DateTimeOffset? ReviewedAt { get; set; }
    public string? ReviewNote { get; set; }
}

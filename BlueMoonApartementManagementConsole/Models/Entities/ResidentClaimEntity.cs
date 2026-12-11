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

    /// <summary>Nhân khẩu được yêu cầu liên kết (LienKet) hoặc được tạo khi duyệt (TaoMoi).</summary>
    public int? ResidentId { get; set; }
    public ResidentEntity? Resident { get; set; }

    /// <summary>Hộ mà cư dân khai báo thuộc về (chỉ dùng cho yêu cầu TaoMoi).</summary>
    public int? HouseholdId { get; set; }
    public HouseholdEntity? Household { get; set; }

    public ResidentClaimKind Kind { get; set; }

    public ResidentClaimStatus Status { get; set; } = ResidentClaimStatus.ChoDuyet;

    /// <summary>Thông tin người gửi khai, giữ lại để đối chiếu khi duyệt.</summary>
    public string ProposedFullName { get; set; } = string.Empty;

    /// <summary>Số hộ khẩu người gửi khai (kể cả khi không tìm thấy hộ để BQT điều chỉnh).</summary>
    public string ProposedHouseholdNumber { get; set; } = string.Empty;

    public DateTimeOffset ProposedDateOfBirth { get; set; }

    /// <summary>Chỉ dùng cho yêu cầu TaoMoi: giới tính và quan hệ với chủ hộ.</summary>
    public string? ProposedGender { get; set; }
    public ResidentRelationship? ProposedRelationship { get; set; }

    public string? Note { get; set; }

    public DateTimeOffset CreatedAt { get; set; }

    public int? ReviewedById { get; set; }
    public AppUserEntity? ReviewedBy { get; set; }
    public DateTimeOffset? ReviewedAt { get; set; }
    public string? ReviewNote { get; set; }
}

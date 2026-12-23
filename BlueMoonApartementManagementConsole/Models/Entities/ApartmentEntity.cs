namespace BlueMoonApartementManagementConsole.Models.Entities;





public class ApartmentEntity
{
    public int Id { get; set; }
    public string Code { get; set; } = string.Empty;
    public int BuildingId { get; set; }
    public BuildingEntity Building { get; set; } = null!;
    public ApartmentType Type { get; set; } = ApartmentType.CanHo;
    public int Floor { get; set; }
    public decimal Area { get; set; }
    public int BedroomCount { get; set; }
    public ApartmentStatus Status { get; set; } = ApartmentStatus.DangChoThue;
    public string? Notes { get; set; }
    public HouseholdEntity? Household { get; set; }
}

public class HouseholdEntity
{
    public int Id { get; set; }
    public int ApartmentId { get; set; }
    public string HouseholdNumber { get; set; } = string.Empty;
    public string HeadName { get; set; } = string.Empty;
    public string HouseNumber { get; set; } = string.Empty;
    public DateTimeOffset RegisteredAt { get; set; }
    public ApartmentEntity Apartment { get; set; } = null!;
    public List<ResidentEntity> Residents { get; set; } = [];
}

public class ResidentEntity
{
    public int Id { get; set; }
    public int HouseholdId { get; set; }
    public string FullName { get; set; } = string.Empty;
    public string? Alias { get; set; }
    public DateTimeOffset DateOfBirth { get; set; }
    public string Gender { get; set; } = string.Empty;
    public string? PlaceOfBirth { get; set; }
    public string? Hometown { get; set; }
    public string? Ethnicity { get; set; }
    public string? Religion { get; set; }
    public string? Occupation { get; set; }
    public string? Workplace { get; set; }
    public string? IdentityNumber { get; set; }

    /// <summary>
    /// HMAC của số giấy tờ, do AppDbContext tự tính khi lưu. Dùng để kiểm trùng,
    /// vì cột IdentityNumber lưu bản mã, mỗi lần mã hóa một khác (PBI-030).
    /// </summary>
    public string? IdentityNumberHash { get; set; }
    public DateTimeOffset? IdentityIssuedAt { get; set; }
    public string? IdentityIssuePlace { get; set; }
    public string? PreviousResidence { get; set; }

    /// <summary>Số điện thoại liên hệ (không bắt buộc, lưu mã hóa như dữ liệu cá nhân khác).</summary>
    public string? PhoneNumber { get; set; }

    /// <summary>Email liên hệ (không bắt buộc, lưu mã hóa như dữ liệu cá nhân khác).</summary>
    public string? Email { get; set; }

    public string? Notes { get; set; }

    /// <summary>Nhân khẩu có trước PBI-007 nhận mặc định ThuongTru.</summary>
    public ResidenceStatus ResidenceStatus { get; set; } = ResidenceStatus.ThuongTru;

    /// <summary>Quan hệ với chủ hộ; dữ liệu cũ mặc định Khac và được backfill khi nâng cấp.</summary>
    public ResidentRelationship Relationship { get; set; } = ResidentRelationship.Khac;

    /// <summary>Tài khoản đăng nhập của nhân khẩu (một tài khoản gắn tối đa một nhân khẩu).</summary>
    public int? UserId { get; set; }

    public HouseholdEntity Household { get; set; } = null!;
}

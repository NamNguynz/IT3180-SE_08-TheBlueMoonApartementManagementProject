namespace BlueMoonApartementManagementConsole.Models.Entities;

/// <summary>
/// Quyền sở hữu/thuê một căn hộ của một nhân khẩu. Độc lập với hộ khẩu nơi người đó đang ở:
/// một người vừa có thể là thành viên hộ A và là chủ sở hữu căn B, C.
/// Các khoản phí theo căn vẫn ghi cho hộ đang ở (hoặc chủ sở hữu khi căn trống), không tính trùng.
/// </summary>
public sealed class ApartmentOwnershipEntity
{
    public int Id { get; set; }

    public int ApartmentId { get; set; }
    public ApartmentEntity Apartment { get; set; } = null!;

    public int ResidentId { get; set; }
    public ResidentEntity Resident { get; set; } = null!;

    public ApartmentOwnershipRole Role { get; set; } = ApartmentOwnershipRole.ChuSoHuu;

    public DateOnly FromDate { get; set; }
    public DateOnly? ToDate { get; set; }

    public int CreatedById { get; set; }
    public AppUserEntity CreatedBy { get; set; } = null!;
    public DateTimeOffset CreatedAt { get; set; }
}

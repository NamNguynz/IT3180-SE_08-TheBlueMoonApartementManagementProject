namespace BlueMoonApartementManagementConsole.Models.Entities;

/// <summary>Loại xe có đơn giá riêng (xe máy, ô tô, xe điện, xe đạp...). BQT thêm hoặc ngừng dùng, không xóa (G6-2).</summary>
public class VehicleTypeEntity
{
    public int Id { get; set; }
    public string Name { get; set; } = string.Empty;

    /// <summary>Loại xe cần biển số (xe đạp thì không).</summary>
    public bool RequiresPlate { get; set; }

    /// <summary>Ngừng dùng thì không đăng ký thêm xe loại này; xe đã đăng ký giữ nguyên.</summary>
    public bool IsActive { get; set; } = true;
}

/// <summary>Một bãi gửi xe dạng lưới Rows × Cols ô.</summary>
public class ParkingZoneEntity
{
    public int Id { get; set; }

    /// <summary>Mã ngắn, viết hoa, không trùng; là tiền tố mã chỗ đỗ (vd B1 → B1-03-05).</summary>
    public string Code { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public int Rows { get; set; }
    public int Cols { get; set; }
    public string? Note { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public List<ParkingSlotEntity> Slots { get; set; } = [];
}

/// <summary>Một ô của lưới. Hàng và cột đếm từ 1.</summary>
public class ParkingSlotEntity
{
    public int Id { get; set; }
    public int ZoneId { get; set; }
    public ParkingZoneEntity Zone { get; set; } = null!;
    public int Row { get; set; }
    public int Col { get; set; }

    /// <summary>Mã chỗ đỗ, không trùng toàn hệ thống: "{mã khu}-{hàng 2 chữ số}-{cột 2 chữ số}".</summary>
    public string Code { get; set; } = string.Empty;
    public ParkingSlotStatus Status { get; set; } = ParkingSlotStatus.Trong;

    /// <summary>Có giá trị khi và chỉ khi Status là DaGanHo.</summary>
    public int? HouseholdId { get; set; }
    public HouseholdEntity? Household { get; set; }
}

/// <summary>Phương tiện của một hộ. Biển số lưu bản mã (đã chuẩn hóa) kèm PlateHash để kiểm trùng và tìm chính xác (G6-7).</summary>
public class VehicleEntity
{
    public int Id { get; set; }
    public int HouseholdId { get; set; }
    public HouseholdEntity Household { get; set; } = null!;
    public int VehicleTypeId { get; set; }
    public VehicleTypeEntity VehicleType { get; set; } = null!;

    /// <summary>Biển số đã chuẩn hóa (viết hoa, bỏ khoảng trắng, "-", "."). Để trống với loại xe không cần biển.</summary>
    public string? Plate { get; set; }

    /// <summary>HMAC của biển số, do AppDbContext tính khi lưu. Không gán tay.</summary>
    public string? PlateHash { get; set; }
    public int? SlotId { get; set; }
    public ParkingSlotEntity? Slot { get; set; }

    /// <summary>
    /// Nhân khẩu sử dụng xe (cư dân tự đăng ký). Null với xe do BQT đăng ký hộ.
    /// Có giá trị thì hạn mức tính theo người này, còn phí vẫn ghi cho hộ nơi người đó ở.
    /// </summary>
    public int? ResidentId { get; set; }
    public ResidentEntity? Resident { get; set; }

    /// <summary>Ngừng gửi thì false: giữ lịch sử, không còn chiếm chỗ đỗ, không còn tính phí ở 6.3.</summary>
    public bool IsActive { get; set; } = true;
    public DateTimeOffset CreatedAt { get; set; }
}

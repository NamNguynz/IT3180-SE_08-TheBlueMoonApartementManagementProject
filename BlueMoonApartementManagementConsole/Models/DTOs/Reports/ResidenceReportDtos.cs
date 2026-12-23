namespace BlueMoonApartementManagementConsole.Models.DTOs;

/// <summary>
/// Bộ lọc báo cáo cư trú: loại kỳ và một ngày mốc, báo cáo lấy trọn ngày/tuần/tháng chứa mốc đó.
/// Không gửi mốc thì lấy hôm nay, tức "tuần hiện tại", "tháng hiện tại".
/// </summary>
public sealed record ResidenceReportQuery(ResidenceReportRange Ky = ResidenceReportRange.Thang, DateOnly? Moc = null);

/// <summary>Báo cáo cư trú trả cho trang xem trước; file Excel và PDF dựng từ đúng bản này nên số liệu luôn khớp.</summary>
public sealed record ResidenceReportResponse(
    ResidenceReportRange Ky,
    string RangeLabel,
    DateOnly From,
    DateOnly To,
    DateTimeOffset GeneratedAt,
    IReadOnlyList<ResidenceChangeCount> ChangeCounts,
    int TotalChanges,
    ResidenceSnapshot Snapshot,
    IReadOnlyList<ResidenceChangeRow> Changes);

/// <summary>Số lượt của một loại biến động trong kỳ.</summary>
public sealed record ResidenceChangeCount(ResidentChangeType Type, string Label, int Count);

/// <summary>
/// Hiện trạng cư trú tại lúc lập báo cáo (hệ thống chỉ lưu tình trạng hiện tại, không dựng lại được một ngày cũ).
/// Không tính người đã chuyển đi.
/// </summary>
public sealed record ResidenceSnapshot(int Households, int ThuongTru, int TamTru, int TamVang, int Total);

/// <summary>Một lần biến động trong kỳ. Số CCCD đã che, chỉ còn 4 số cuối.</summary>
public sealed record ResidenceChangeRow(
    DateOnly FromDate,
    ResidentChangeType Type,
    string TypeLabel,
    string FullName,
    DateOnly DateOfBirth,
    string Gender,
    string IdentityNumber,
    string ApartmentCode,
    string HouseholdNumber,
    string? Place,
    DateOnly? ToDate);

/// <summary>Dòng repository đọc ra, còn số CCCD đầy đủ (đã giải mã); service che số trước khi trả ra ngoài.</summary>
public sealed record ResidenceChangeRecord(
    DateOnly FromDate,
    ResidentChangeType Type,
    string FullName,
    DateTimeOffset DateOfBirth,
    string Gender,
    string? IdentityNumber,
    string ApartmentCode,
    string HouseholdNumber,
    string? Place,
    DateOnly? ToDate);

/// <summary>Số nhân khẩu đang cư trú theo từng tình trạng và số hộ còn người cư trú.</summary>
public sealed record ResidenceStatusCounts(int Households, IReadOnlyDictionary<ResidenceStatus, int> Residents);

using BlueMoonApartementManagementConsole.Data;
using BlueMoonApartementManagementConsole.Models.DTOs;
using Microsoft.EntityFrameworkCore;

namespace BlueMoonApartementManagementConsole.Repositories;

/// <summary>Báo cáo cư trú (PBI-025): đọc biến động nhân khẩu trong một khoảng ngày và hiện trạng cư trú.</summary>
public interface IResidenceReportRepository
{
    /// <summary>Các lần biến động có ngày hiệu lực trong [firstDay, lastDay], cũ trước mới sau.</summary>
    Task<List<ResidenceChangeRecord>> GetChangesAsync(DateOnly firstDay, DateOnly lastDay, CancellationToken ct = default);

    /// <summary>Số nhân khẩu đang cư trú theo tình trạng (trừ người đã chuyển đi) và số hộ còn người cư trú.</summary>
    Task<ResidenceStatusCounts> CountCurrentResidentsAsync(CancellationToken ct = default);
}

public sealed class ResidenceReportRepository(AppDbContext db) : IResidenceReportRepository
{
    // Tham số không đặt tên "from": trong cú pháp truy vấn LINQ, "from" là từ khóa mở mệnh đề mới
    public Task<List<ResidenceChangeRecord>> GetChangesAsync(DateOnly firstDay, DateOnly lastDay, CancellationToken ct = default) =>
        // Lấy hộ theo HouseholdId của biến động (hộ lúc ghi nhận), không theo hộ hiện tại của nhân khẩu.
        // Số CCCD và nơi đi/đến được EF giải mã khi đọc ra (PBI-030).
        (from change in db.ResidentChanges.AsNoTracking()
         join household in db.Households.AsNoTracking() on change.HouseholdId equals household.Id
         where change.FromDate >= firstDay && change.FromDate <= lastDay
         orderby change.FromDate, change.Id
         select new ResidenceChangeRecord(
             change.FromDate,
             change.Type,
             change.Resident.FullName,
             change.Resident.DateOfBirth,
             change.Resident.Gender,
             change.Resident.IdentityNumber,
             household.Apartment.Code,
             household.HouseholdNumber,
             change.Place,
             change.ToDate))
        .ToListAsync(ct);

    public async Task<ResidenceStatusCounts> CountCurrentResidentsAsync(CancellationToken ct = default)
    {
        var current = db.Residents.AsNoTracking().Where(r => r.ResidenceStatus != ResidenceStatus.DaChuyenDi);

        var byStatus = await current
            .GroupBy(r => r.ResidenceStatus)
            .Select(g => new { Status = g.Key, Count = g.Count() })
            .ToListAsync(ct);
        var households = await current.Select(r => r.HouseholdId).Distinct().CountAsync(ct);

        return new ResidenceStatusCounts(households, byStatus.ToDictionary(x => x.Status, x => x.Count));
    }
}

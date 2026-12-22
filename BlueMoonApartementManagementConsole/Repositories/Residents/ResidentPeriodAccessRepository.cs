using BlueMoonApartementManagementConsole.Data;
using Microsoft.EntityFrameworkCore;

namespace BlueMoonApartementManagementConsole.Repositories;

/// <summary>Nhân khẩu gắn với tài khoản cư dân: hộ và tình trạng cư trú (để áp quy tắc người đã chuyển đi).</summary>
public sealed record ResidentOfUser(int ResidentId, int HouseholdId, ResidenceStatus ResidenceStatus);

/// <summary>Dữ liệu để biết tài khoản cư dân được xem những kỳ thu nào trên cổng cư dân (G5-14).</summary>
public interface IResidentPeriodAccessRepository
{
    Task<ResidentOfUser?> GetResidentOfUserAsync(int userId, CancellationToken ct = default);

    /// <summary>Ngày chuyển đi (biến động "Chuyển đi" gần nhất) của nhân khẩu; null nếu không có.</summary>
    Task<DateOnly?> GetMoveOutDateAsync(int residentId, CancellationToken ct = default);
}

public sealed class ResidentPeriodAccessRepository(AppDbContext db) : IResidentPeriodAccessRepository
{
    public Task<ResidentOfUser?> GetResidentOfUserAsync(int userId, CancellationToken ct = default) =>
        db.Residents.AsNoTracking()
            .Where(r => r.UserId == userId)
            .Select(r => new ResidentOfUser(r.Id, r.HouseholdId, r.ResidenceStatus))
            .FirstOrDefaultAsync(ct);

    public Task<DateOnly?> GetMoveOutDateAsync(int residentId, CancellationToken ct = default) =>
        db.ResidentChanges.AsNoTracking()
            .Where(c => c.ResidentId == residentId && c.Type == ResidentChangeType.ChuyenDi)
            .OrderByDescending(c => c.FromDate)
            .Select(c => (DateOnly?)c.FromDate)
            .FirstOrDefaultAsync(ct);
}

using BlueMoonApartementManagementConsole.Data;
using BlueMoonApartementManagementConsole.Models.Entities;
using Microsoft.EntityFrameworkCore;

namespace BlueMoonApartementManagementConsole.Repositories;

/// <summary>
/// Dữ liệu cho cổng cư dân: nhân khẩu gắn tài khoản, hộ của nhân khẩu và yêu cầu liên kết chờ BQT duyệt.
/// </summary>
public interface IResidentPortalRepository
{
    Task<ResidentEntity?> GetResidentByUserIdAsync(int userId, CancellationToken ct = default);
    Task<HouseholdEntity?> GetHouseholdByNumberAsync(string householdNumber, CancellationToken ct = default);
    Task<bool> UserHasResidentAsync(int userId, CancellationToken ct = default);
    Task<bool> HasPendingClaimAsync(int userId, CancellationToken ct = default);
    Task<ResidentEntity?> GetResidentByIdAsync(int id, CancellationToken ct = default);
    Task AddClaimAsync(ResidentClaimEntity claim, CancellationToken ct = default);
    Task<ResidentClaimEntity?> GetClaimByIdAsync(int id, CancellationToken ct = default);
    Task<List<ResidentClaimEntity>> GetClaimsByUserAsync(int userId, CancellationToken ct = default);
    Task<List<ResidentClaimEntity>> GetPendingClaimsAsync(CancellationToken ct = default);
    Task SaveChangesAsync(CancellationToken ct = default);
}

public sealed class ResidentPortalRepository(AppDbContext db) : IResidentPortalRepository
{
    public Task<ResidentEntity?> GetResidentByUserIdAsync(int userId, CancellationToken ct = default) =>
        // Không dùng AsNoTracking: Include Household -> Residents tạo vòng lặp, EF chỉ cho phép khi tracking.
        db.Residents
            .Include(r => r.Household).ThenInclude(h => h.Apartment).ThenInclude(a => a.Building)
            .Include(r => r.Household).ThenInclude(h => h.Residents)
            .FirstOrDefaultAsync(r => r.UserId == userId, ct);

    public Task<HouseholdEntity?> GetHouseholdByNumberAsync(string householdNumber, CancellationToken ct = default) =>
        db.Households.AsNoTracking()
            .Include(h => h.Residents)
            .FirstOrDefaultAsync(h => h.HouseholdNumber == householdNumber, ct);

    public Task<bool> UserHasResidentAsync(int userId, CancellationToken ct = default) =>
        db.Residents.AnyAsync(r => r.UserId == userId, ct);

    public Task<bool> HasPendingClaimAsync(int userId, CancellationToken ct = default) =>
        db.ResidentClaims.AnyAsync(c =>
            c.UserId == userId && c.Status == ResidentClaimStatus.ChoDuyet, ct);

    public Task<ResidentEntity?> GetResidentByIdAsync(int id, CancellationToken ct = default) =>
        db.Residents.Include(r => r.Household).FirstOrDefaultAsync(r => r.Id == id, ct);

    public async Task AddClaimAsync(ResidentClaimEntity claim, CancellationToken ct = default) =>
        await db.ResidentClaims.AddAsync(claim, ct);

    public Task<ResidentClaimEntity?> GetClaimByIdAsync(int id, CancellationToken ct = default) =>
        db.ResidentClaims
            .Include(c => c.Resident).ThenInclude(r => r!.Household)
            .Include(c => c.Household).ThenInclude(h => h!.Residents)
            .Include(c => c.User)
            .FirstOrDefaultAsync(c => c.Id == id, ct);

    public Task<List<ResidentClaimEntity>> GetClaimsByUserAsync(int userId, CancellationToken ct = default) =>
        db.ResidentClaims.AsNoTracking()
            .Include(c => c.Resident).ThenInclude(r => r!.Household)
            .Include(c => c.Household)
            .Include(c => c.User)
            .Where(c => c.UserId == userId)
            .OrderByDescending(c => c.CreatedAt)
            .ThenByDescending(c => c.Id)
            .ToListAsync(ct);

    public Task<List<ResidentClaimEntity>> GetPendingClaimsAsync(CancellationToken ct = default) =>
        db.ResidentClaims.AsNoTracking()
            .Include(c => c.Resident).ThenInclude(r => r!.Household)
            .Include(c => c.Household)
            .Include(c => c.User)
            .Where(c => c.Status == ResidentClaimStatus.ChoDuyet)
            .OrderBy(c => c.CreatedAt)
            .ThenBy(c => c.Id)
            .ToListAsync(ct);

    public Task SaveChangesAsync(CancellationToken ct = default) => db.SaveChangesAsync(ct);
}

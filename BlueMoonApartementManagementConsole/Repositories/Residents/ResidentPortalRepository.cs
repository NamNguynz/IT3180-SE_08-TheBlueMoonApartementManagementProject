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
    /// <summary>Nhân khẩu chưa gắn tài khoản (còn cư trú), cho ô chọn khi tạo tài khoản.</summary>
    Task<List<ResidentEntity>> GetUnlinkedResidentsAsync(CancellationToken ct = default);
    Task AddClaimAsync(ResidentClaimEntity claim, CancellationToken ct = default);
    Task<ResidentClaimEntity?> GetClaimByIdAsync(int id, CancellationToken ct = default);
    Task<List<ResidentClaimEntity>> GetClaimsByUserAsync(int userId, CancellationToken ct = default);
    Task<List<ResidentClaimEntity>> GetPendingClaimsAsync(CancellationToken ct = default);
    Task<int?> GetHouseholdIdByUserIdAsync(int userId, CancellationToken ct = default);

    /// <summary>Quyền sở hữu/thuê còn hiệu lực của nhân khẩu, kèm căn hộ và tòa nhà (trang chủ cư dân).</summary>
    Task<List<ApartmentOwnershipEntity>> GetActiveOwnershipsByResidentAsync(int residentId, CancellationToken ct = default);

    /// <summary>SĐT/email của nhân khẩu gắn tài khoản (trang hồ sơ); (null, null) nếu chưa liên kết.</summary>
    Task<(string? PhoneNumber, string? Email)> GetContactByUserIdAsync(int userId, CancellationToken ct = default);
    Task<List<ReceivableEntity>> GetReceivablesByHouseholdAsync(int householdId, CancellationToken ct = default);
    Task<List<PaymentEntity>> GetPaymentsByHouseholdAsync(int householdId, CancellationToken ct = default);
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

    public Task<List<ResidentEntity>> GetUnlinkedResidentsAsync(CancellationToken ct = default) =>
        db.Residents.AsNoTracking()
            .Include(r => r.Household)
            .Where(r => r.UserId == null && r.ResidenceStatus != ResidenceStatus.DaChuyenDi)
            .OrderBy(r => r.Household!.HouseholdNumber)
            .ThenBy(r => r.FullName)
            .ToListAsync(ct);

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

    public Task<int?> GetHouseholdIdByUserIdAsync(int userId, CancellationToken ct = default) =>
        db.Residents.Where(r => r.UserId == userId).Select(r => (int?)r.HouseholdId).FirstOrDefaultAsync(ct);

    public Task<List<ApartmentOwnershipEntity>> GetActiveOwnershipsByResidentAsync(
        int residentId, CancellationToken ct = default) =>
        db.ApartmentOwnerships.AsNoTracking()
            .Include(o => o.Apartment).ThenInclude(a => a.Building)
            .Where(o => o.ResidentId == residentId && o.ToDate == null)
            .OrderBy(o => o.Apartment.Code)
            .ToListAsync(ct);

    public async Task<(string? PhoneNumber, string? Email)> GetContactByUserIdAsync(
        int userId, CancellationToken ct = default)
    {
        var row = await db.Residents.AsNoTracking()
            .Where(r => r.UserId == userId)
            .Select(r => new { r.PhoneNumber, r.Email })
            .FirstOrDefaultAsync(ct);
        return (row?.PhoneNumber, row?.Email);
    }

    public Task<List<ReceivableEntity>> GetReceivablesByHouseholdAsync(
        int householdId, CancellationToken ct = default) =>
        db.Receivables.AsNoTracking()
            .Include(r => r.BillingPeriodItem).ThenInclude(i => i.FeeItem)
            .Include(r => r.BillingPeriodItem).ThenInclude(i => i.BillingPeriod)
            .Where(r => r.HouseholdId == householdId)
            .ToListAsync(ct);

    public Task<List<PaymentEntity>> GetPaymentsByHouseholdAsync(
        int householdId, CancellationToken ct = default) =>
        db.Payments.AsNoTracking()
            .Include(p => p.BillingPeriod)
            .Where(p => p.HouseholdId == householdId)
            .OrderByDescending(p => p.RecordedAt)
            .ThenByDescending(p => p.Id)
            .ToListAsync(ct);
}

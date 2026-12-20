using BlueMoonApartementManagementConsole.Data;
using BlueMoonApartementManagementConsole.Models.Entities;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace BlueMoonApartementManagementConsole.Repositories;

public sealed class ContributionRepository(AppDbContext db) : IContributionRepository
{
    public Task<bool> NameExistsAsync(string name, CancellationToken ct = default)
    {
        var lowered = name.ToLower();
        return db.ContributionCampaigns.AnyAsync(c => c.Name.ToLower() == lowered, ct);
    }

    public async Task<bool> AddCampaignAsync(ContributionCampaignEntity campaign, CancellationToken ct = default)
    {
        db.ContributionCampaigns.Add(campaign);
        try
        {
            await db.SaveChangesAsync(ct);
            return true;
        }
        catch (DbUpdateException ex) when (ex.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation })
        {
            db.Entry(campaign).State = EntityState.Detached;
            return false;
        }
    }

    public Task<List<ContributionCampaignRow>> GetCampaignsAsync(CancellationToken ct = default) =>
        // Sắp xếp trên entity trước khi chiếu: EF không dịch được OrderBy theo thuộc tính của record tạo bằng constructor
        ProjectCampaigns(db.ContributionCampaigns.AsNoTracking()
                .OrderByDescending(c => c.StartDate)
                .ThenByDescending(c => c.Id))
            .ToListAsync(ct);

    public Task<ContributionCampaignRow?> GetCampaignAsync(int campaignId, CancellationToken ct = default) =>
        ProjectCampaigns(db.ContributionCampaigns.AsNoTracking().Where(c => c.Id == campaignId))
            .SingleOrDefaultAsync(ct);

    public Task<List<ContributionEntity>> GetContributionsAsync(int campaignId, CancellationToken ct = default) =>
        db.Contributions.AsNoTracking()
            .Include(c => c.Household).ThenInclude(h => h.Apartment)
            .Include(c => c.RecordedBy)
            .Where(c => c.CampaignId == campaignId)
            .OrderByDescending(c => c.ContributedAt)
            .ThenByDescending(c => c.Id)
            .ToListAsync(ct);

    public Task<ContributionHouseholdRow?> GetHouseholdAsync(int householdId, CancellationToken ct = default) =>
        db.Households.AsNoTracking()
            .Where(h => h.Id == householdId)
            .Select(h => new ContributionHouseholdRow(h.Id, h.HouseholdNumber, h.Apartment.Code))
            .SingleOrDefaultAsync(ct);

    public async Task AddContributionAsync(ContributionEntity contribution, CancellationToken ct = default)
    {
        db.Contributions.Add(contribution);
        await db.SaveChangesAsync(ct);
    }

    public Task<string?> GetProofPathAsync(int contributionId, CancellationToken ct = default) =>
        db.Contributions.AsNoTracking()
            .Where(c => c.Id == contributionId)
            .Select(c => c.ProofImagePath)
            .SingleOrDefaultAsync(ct);

    /// <summary>Tổng tiền, số lần và số hộ đã đóng góp tính ngay trên SQL, không tải từng lần đóng góp.</summary>
    private static IQueryable<ContributionCampaignRow> ProjectCampaigns(IQueryable<ContributionCampaignEntity> campaigns) =>
        campaigns.Select(c => new ContributionCampaignRow(
            c.Id, c.Name, c.Description, c.StartDate, c.EndDate, c.TargetAmount,
            c.CreatedBy.Username, c.CreatedAt,
            c.Contributions.Sum(x => x.Amount),
            c.Contributions.Count(),
            c.Contributions.Select(x => x.HouseholdId).Distinct().Count()));
}

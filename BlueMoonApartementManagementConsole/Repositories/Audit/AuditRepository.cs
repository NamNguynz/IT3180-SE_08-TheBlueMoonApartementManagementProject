using BlueMoonApartementManagementConsole.Data;
using BlueMoonApartementManagementConsole.Models.DTOs;
using BlueMoonApartementManagementConsole.Models.Entities;
using Microsoft.EntityFrameworkCore;

namespace BlueMoonApartementManagementConsole.Repositories;


public class AuditRepository(AppDbContext db) : IAuditRepository
{
    public async Task AddAsync(AuditLog log, CancellationToken ct = default) =>
        await db.AuditLogs.AddAsync(log, ct);

    public Task SaveChangesAsync(CancellationToken ct = default) =>
        db.SaveChangesAsync(ct);

    public async Task<(List<AuditLog> Items, int Total)> QueryAsync(AuditQuery q, CancellationToken ct = default)
    {
        var query = db.AuditLogs.AsNoTracking().AsQueryable();

        // Npgsql chỉ nhận DateTimeOffset offset 0 cho cột timestamp with time zone.
        if (q.From is { } from)
        {
            var utcFrom = from.ToUniversalTime();
            query = query.Where(a => a.OccurredAt >= utcFrom);
        }
        if (q.To is { } to)
        {
            var utcTo = to.ToUniversalTime();
            query = query.Where(a => a.OccurredAt < utcTo);
        }
        if (q.Action is { } action) query = query.Where(a => a.Action == action);
        if (!string.IsNullOrWhiteSpace(q.Username))
        {
            // Không phân biệt hoa thường, cắt khoảng trắng; Contains là so khớp nguyên văn (không coi % _ là ký tự đại diện).
            var term = q.Username.Trim().ToLowerInvariant();
            query = query.Where(a => a.Username.ToLower().Contains(term));
        }

        var total = await query.CountAsync(ct);

        var items = await query
            .OrderByDescending(a => a.OccurredAt)
            .ThenByDescending(a => a.Id)
            .Skip((q.Page - 1) * q.PageSize)
            .Take(q.PageSize)
            .ToListAsync(ct);

        return (items, total);
    }
}

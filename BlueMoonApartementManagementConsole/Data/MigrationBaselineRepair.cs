using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;

namespace BlueMoonApartementManagementConsole.Data;

/// <summary>
/// Sửa một lần cho database được tạo trước khi squash migration: lịch sử migration cũ không còn khớp
/// migration nào trong assembly, nên EF sẽ cố tạo lại bảng đã tồn tại (42P07: relation "audit_logs" already exists).
/// Khi nhận đúng trường hợp đó, thay lịch sử bằng baseline rồi để MigrateAsync áp các migration mới hơn.
/// Không làm gì với database mới hoặc database đã có baseline.
/// Có thể xóa đoạn này sau khi mọi môi trường đã được tạo lại.
/// </summary>
public static class MigrationBaselineRepair
{
    private const string BaselineMigrationId = "20261210190517_InitialClean";

    public static async Task ApplyAsync(AppDbContext db, ILogger logger, CancellationToken ct = default)
    {
        // Database chưa tồn tại thì MigrateAsync (sau bước này) tự tạo; không được mở kết nối trước đó.
        if (!await db.Database.CanConnectAsync(ct))
            return;

        var historyExists = await db.Database
            .SqlQueryRaw<bool>("SELECT to_regclass('public.\"__EFMigrationsHistory\"') IS NOT NULL AS \"Value\"")
            .SingleAsync(ct);
        if (!historyExists)
            return;

        var applied = await db.Database
            .SqlQueryRaw<string>("SELECT \"MigrationId\" AS \"Value\" FROM \"__EFMigrationsHistory\"")
            .ToListAsync(ct);
        if (applied.Count == 0 || applied.Contains(BaselineMigrationId))
            return;

        // DB đã có ít nhất một migration của bản hiện tại thì không phải trường hợp lịch sử cũ.
        var known = db.Database.GetMigrations().ToHashSet(StringComparer.Ordinal);
        if (applied.Any(known.Contains))
            return;

        // Chỉ sửa khi schema nghiệp vụ đã tồn tại (DB cũ có dữ liệu), tránh đụng DB lạ.
        var legacySchema = await db.Database
            .SqlQueryRaw<bool>("SELECT to_regclass('public.audit_logs') IS NOT NULL AS \"Value\"")
            .SingleAsync(ct);
        if (!legacySchema)
            return;

        await db.Database.ExecuteSqlRawAsync(
            "DELETE FROM \"__EFMigrationsHistory\"; " +
            "INSERT INTO \"__EFMigrationsHistory\" (\"MigrationId\", \"ProductVersion\") VALUES ({0}, {1});",
            [BaselineMigrationId, ProductInfo.GetVersion()], ct);

        logger.LogWarning(
            "Đã chuyển {Count} dòng lịch sử migration cũ sang baseline {Baseline} để áp các migration mới.",
            applied.Count, BaselineMigrationId);
    }
}

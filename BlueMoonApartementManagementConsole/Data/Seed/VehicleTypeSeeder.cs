using BlueMoonApartementManagementConsole.Models.Entities;
using Microsoft.EntityFrameworkCore;

namespace BlueMoonApartementManagementConsole.Data.Seed;

/// <summary>
/// Thêm các loại xe ban đầu khi bảng còn trống (Program.cs gọi lúc khởi động, sau migration).
/// Không dùng HasData: HasData chèn Id cố định nhưng không đẩy bộ đếm Id của PostgreSQL, nên loại xe BQT thêm
/// sau đó sẽ trùng Id. Bảng đã có dữ liệu (kể cả khi BQT đã ngừng hết các loại này) thì không thêm lại.
/// </summary>
public static class VehicleTypeSeeder
{
    public static readonly IReadOnlyList<(string Name, bool RequiresPlate)> DefaultTypes =
    [
        ("Xe máy", true),
        ("Ô tô", true),
        ("Xe điện", true),
        ("Xe đạp", false)
    ];

    public static async Task SeedAsync(AppDbContext db, CancellationToken ct = default)
    {
        if (await db.VehicleTypes.AnyAsync(ct))
            return;

        db.VehicleTypes.AddRange(DefaultTypes.Select(t =>
            new VehicleTypeEntity { Name = t.Name, RequiresPlate = t.RequiresPlate, IsActive = true }));
        await db.SaveChangesAsync(ct);
    }
}

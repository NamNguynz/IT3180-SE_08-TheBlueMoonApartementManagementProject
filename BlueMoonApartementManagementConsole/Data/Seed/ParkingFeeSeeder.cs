using BlueMoonApartementManagementConsole.Models.Entities;
using Microsoft.EntityFrameworkCore;

namespace BlueMoonApartementManagementConsole.Data.Seed;

/// <summary>
/// Tạo khoản phí gửi xe mặc định theo đề bài (PBI-039): xe máy 70.000, ô tô 1.200.000 đ/xe/tháng.
/// Làm lúc khởi động thay vì qua migration hay API, vì API không cho đơn giá hiệu lực trước hôm nay, còn đơn giá
/// mặc định cần tính được cho cả tháng đang chạy (hiệu lực từ ngày 1 của tháng khoản được tạo).
/// Loại xe đã có khoản thu, đã ngừng, đã đổi tên, hoặc mã đã có người dùng thì bỏ qua, không ghi đè.
/// Xe đạp, xe điện không có giá trong đề bài: BQT tự tạo khoản.
/// </summary>
public static class ParkingFeeSeeder
{
    public sealed record DefaultFee(string Code, string Name, string VehicleTypeName, decimal Rate);

    public static readonly IReadOnlyList<DefaultFee> Defaults =
    [
        new("GUIXE_XEMAY", "Phí gửi xe máy", "Xe máy", 70_000m),
        new("GUIXE_OTO", "Phí gửi ô tô", "Ô tô", 1_200_000m)
    ];

    /// <summary>Các khoản còn phải tạo. Hàm thuần, không đọc ghi CSDL.</summary>
    public static IReadOnlyList<FeeItemEntity> Plan(
        IReadOnlyCollection<VehicleTypeEntity> types,
        IReadOnlyCollection<int> typeIdsWithFee,
        IReadOnlyCollection<string> existingCodes,
        bool servicesV2,
        int createdById,
        DateTimeOffset now,
        DateOnly today)
    {
        if (!servicesV2)
            return [];

        var effectiveFrom = new DateOnly(today.Year, today.Month, 1);
        var planned = new List<FeeItemEntity>();
        foreach (var fee in Defaults)
        {
            var type = types.FirstOrDefault(t => t.IsActive && t.Name == fee.VehicleTypeName);
            if (type is null || typeIdsWithFee.Contains(type.Id) || existingCodes.Contains(fee.Code))
                continue;

            planned.Add(new FeeItemEntity
            {
                Code = fee.Code,
                Name = fee.Name,
                FeeType = FeeType.BatBuoc,
                FeeScope = FeeScope.Chung,
                FeeCycle = FeeCycle.Thang,
                CalculationBasis = CalculationBasis.PhuongTien,
                VehicleTypeId = type.Id,
                Unit = "xe",
                RateMode = RateMode.Chung,
                CreatedById = createdById,
                CreatedAt = now,
                Rates = [new FeeRateEntity { Rate = fee.Rate, EffectiveFrom = effectiveFrom }]
            });
        }
        return planned;
    }

    /// <summary>Tạo các khoản còn thiếu và trả về chúng để nơi gọi ghi nhật ký. Cần có tài khoản admin trước.</summary>
    public static async Task<IReadOnlyList<FeeItemEntity>> SeedAsync(
        AppDbContext db, bool servicesV2, TimeProvider clock, CancellationToken ct = default)
    {
        var adminId = await db.Users
            .Where(u => u.Username == AdminSeeder.Username)
            .Select(u => (int?)u.Id)
            .FirstOrDefaultAsync(ct);
        if (adminId is null)
            return [];

        var types = await db.VehicleTypes.AsNoTracking().ToListAsync(ct);
        var typeIdsWithFee = await db.FeeItems.Where(f => f.VehicleTypeId != null)
            .Select(f => f.VehicleTypeId!.Value)
            .ToListAsync(ct);
        var codes = Defaults.Select(d => d.Code).ToList();
        var existingCodes = await db.FeeItems.Where(f => codes.Contains(f.Code)).Select(f => f.Code).ToListAsync(ct);

        var planned = Plan(types, typeIdsWithFee, existingCodes, servicesV2, adminId.Value,
            clock.GetUtcNow(), DateOnly.FromDateTime(clock.GetLocalNow().DateTime));
        if (planned.Count > 0)
        {
            db.FeeItems.AddRange(planned);
            await db.SaveChangesAsync(ct);
        }
        return planned;
    }
}

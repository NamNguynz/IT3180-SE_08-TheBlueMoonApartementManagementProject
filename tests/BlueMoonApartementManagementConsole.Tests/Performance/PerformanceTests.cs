using System.Diagnostics;
using System.Net;
using BlueMoonApartementManagementConsole.BackEnd.Infrastructures.Persistences.DBContexts;
using BlueMoonApartementManagementConsole.BackEnd.Models.Enities;
using BlueMoonApartementManagementConsole.Tests.Integration;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit.Abstractions;

namespace BlueMoonApartementManagementConsole.Tests.Performance;

/// <summary>
/// Khung kiểm hiệu năng theo NFR-004 (≤ 1,5 giây), NFR-005 (≤ 3 giây) và smoke 50 request song song (NFR-006).
/// Tự tạo hơn 200 căn hộ + hộ + nhân khẩu + một kỳ thu có phải thu/đã thu, rồi đo p95 qua HTTP thật.
/// Đây là phép đo cục bộ, không thay thế load test 50 phiên độc lập trước release.
/// Cần PostgreSQL test qua BLUEMOON_TEST_CONNECTION; thiếu thì skip.
/// </summary>
[Collection(SequentialDatabaseCollection.Name)]
[Trait("Category", "Performance")]
public class PerformanceTests(BlueMoonAppFactory factory, ITestOutputHelper output)
    : IClassFixture<BlueMoonAppFactory>
{
    private const int ApartmentCount = 210;
    private const int Iterations = 15;
    private const int ParallelRequests = 50;

    [SkippableFact]
    public async Task CoreQueries_And_ParallelRequests_StayWithinNfrThresholds()
    {
        Skip.If(BlueMoonAppFactory.ConnectionString is null, BlueMoonAppFactory.SkipReason);
        var prefix = "PERF" + Guid.NewGuid().ToString("N")[..8].ToUpperInvariant();

        try
        {
            var periodId = await SeedAsync(prefix);
            var client = await AdminClientAsync();

            var residentList = await MeasureP95Async(() => client.GetAsync("/api/nhan-khau?page=1&pageSize=20"));
            var debtReport = await MeasureP95Async(() =>
                client.GetAsync($"/api/bao-cao/thu-cong-no?kyThu={periodId}&page=1&pageSize=20"));
            var apartmentPage = await MeasureP95Async(() => client.GetAsync("/can-ho/ho-so"));

            output.WriteLine($"200+ căn hộ: nhân khẩu p95={residentList:N1} ms; " +
                             $"công nợ p95={debtReport:N1} ms; trang hồ sơ căn hộ p95={apartmentPage:N1} ms");

            Assert.True(residentList <= 1_500,
                $"Truy vấn nhân khẩu p95 {residentList:N0} ms vượt NFR-004 (1,5 giây)");
            Assert.True(debtReport <= 3_000,
                $"Báo cáo công nợ p95 {debtReport:N0} ms vượt NFR-005 (3 giây)");
            Assert.True(apartmentPage <= 1_500,
                $"Trang hồ sơ căn hộ p95 {apartmentPage:N0} ms vượt NFR-004 (1,5 giây)");

            // Smoke NFR-006: nhiều request đồng thời không lỗi. Chưa phải 50 phiên đăng nhập riêng.
            var responses = await Task.WhenAll(
                Enumerable.Range(0, ParallelRequests)
                    .Select(_ => client.GetAsync("/api/nhan-khau?page=1&pageSize=20")));
            try
            {
                Assert.All(responses, r => Assert.Equal(HttpStatusCode.OK, r.StatusCode));
            }
            finally
            {
                foreach (var response in responses) response.Dispose();
            }
        }
        finally
        {
            await CleanupAsync(prefix);
        }
    }

    private async Task<HttpClient> AdminClientAsync()
    {
        var client = factory.CreateHttpsClient();
        var response = await client.PostAsync(BlueMoonAppFactory.TestSignInPath, null);
        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        return client;
    }

    /// <summary>Gọi 1 lần làm nóng rồi đo <see cref="Iterations"/> lần, trả p95 (ms). Mọi lần phải 200.</summary>
    private static async Task<double> MeasureP95Async(Func<Task<HttpResponseMessage>> call)
    {
        using (var warmUp = await call())
            Assert.Equal(HttpStatusCode.OK, warmUp.StatusCode);

        var times = new List<double>(Iterations);
        for (var i = 0; i < Iterations; i++)
        {
            var stopwatch = Stopwatch.StartNew();
            using var response = await call();
            stopwatch.Stop();
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            times.Add(stopwatch.Elapsed.TotalMilliseconds);
        }

        times.Sort();
        var index = Math.Max((int)Math.Ceiling(times.Count * 0.95) - 1, 0);
        return times[index];
    }

    /// <summary>Tạo dữ liệu quy mô hơn 200 căn, trả Id kỳ thu để chạy báo cáo công nợ.</summary>
    private async Task<int> SeedAsync(string prefix)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var admin = await db.Users.FirstAsync(u => u.Username == "admin");
        var now = DateTimeOffset.UtcNow;

        var building = new BuildingEntity { Name = prefix + " Building", CreatedAt = now };
        db.Buildings.Add(building);
        await db.SaveChangesAsync();

        var fee = new FeeItemEntity
        {
            Code = prefix + "_PHI",
            Name = "Phí test hiệu năng",
            FeeType = FeeType.BatBuoc,
            FeeScope = FeeScope.Chung,
            FeeCycle = FeeCycle.Thang,
            CalculationBasis = CalculationBasis.DienTich,
            Unit = "m²",
            RateMode = RateMode.Chung,
            CreatedById = admin.Id,
            CreatedAt = now,
            Rates = [new FeeRateEntity { Rate = 7_000m, EffectiveFrom = new DateOnly(2026, 1, 1) }]
        };
        db.FeeItems.Add(fee);
        await db.SaveChangesAsync();

        // Kỳ thu ở tương lai xa để không đụng unique index (Year, Month) của dữ liệu test khác.
        var period = new BillingPeriodEntity
        {
            Year = 2100 + Random.Shared.Next(0, 800),
            Month = Random.Shared.Next(1, 13),
            ChargeDate = new DateOnly(2099, 12, 1),
            DueDate = new DateOnly(2099, 12, 15),
            CreatedById = admin.Id,
            CreatedAt = now
        };
        db.BillingPeriods.Add(period);
        await db.SaveChangesAsync();

        var item = new BillingPeriodItemEntity
        {
            BillingPeriodId = period.Id,
            FeeItemId = fee.Id,
            RateMode = RateMode.Chung,
            Rate = 7_000m
        };
        db.BillingPeriodItems.Add(item);
        await db.SaveChangesAsync();

        for (var i = 1; i <= ApartmentCount; i++)
        {
            var apartment = new ApartmentEntity
            {
                Code = $"{prefix}-{i:000}",
                BuildingId = building.Id,
                Type = ApartmentType.CanHo,
                Floor = i % 20 + 1,
                Area = 60m + i % 40,
                BedroomCount = 2,
                Status = ApartmentStatus.DaChoThue
            };
            var household = new HouseholdEntity
            {
                Apartment = apartment,
                HouseholdNumber = $"{prefix}-HK-{i:000}",
                HeadName = $"Chủ hộ {i}",
                HouseNumber = $"P{i}",
                RegisteredAt = now
            };
            household.Residents.Add(new ResidentEntity
            {
                FullName = $"Chủ hộ {i}",
                DateOfBirth = new DateTimeOffset(1980, 1, 1, 0, 0, 0, TimeSpan.Zero),
                Gender = "Nam",
                Relationship = ResidentRelationship.ChuHo
            });
            household.Residents.Add(new ResidentEntity
            {
                FullName = $"Thành viên {i}",
                DateOfBirth = new DateTimeOffset(2000, 1, 1, 0, 0, 0, TimeSpan.Zero),
                Gender = "Nữ",
                Relationship = ResidentRelationship.Con
            });
            db.Households.Add(household);
        }
        await db.SaveChangesAsync();

        var householdIds = await db.Households
            .Where(h => h.Apartment.BuildingId == building.Id)
            .Select(h => h.Id)
            .ToListAsync();

        db.Receivables.AddRange(householdIds.Select(id => new ReceivableEntity
        {
            BillingPeriodItemId = item.Id,
            HouseholdId = id,
            Quantity = 70m,
            Rate = 7_000m,
            Amount = 490_000m
        }));
        db.Payments.AddRange(householdIds.Take(householdIds.Count / 2).Select(id => new PaymentEntity
        {
            BillingPeriodId = period.Id,
            HouseholdId = id,
            Amount = 200_000m,
            PaidAt = now,
            Method = PaymentMethod.TienMat,
            RecordedById = admin.Id,
            RecordedAt = now
        }));
        await db.SaveChangesAsync();

        return period.Id;
    }

    private async Task CleanupAsync(string prefix)
    {
        if (BlueMoonAppFactory.ConnectionString is null) return;

        await using var scope = factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();

        var periodIds = await db.BillingPeriods
            .Where(p => p.Items.Any(i => i.FeeItem.Code.StartsWith(prefix)))
            .Select(p => p.Id)
            .ToListAsync();
        await db.Payments.Where(p => periodIds.Contains(p.BillingPeriodId)).ExecuteDeleteAsync();
        await db.BillingPeriods.Where(p => periodIds.Contains(p.Id)).ExecuteDeleteAsync();
        await db.FeeRates.Where(r => r.FeeItem.Code.StartsWith(prefix)).ExecuteDeleteAsync();
        await db.FeeItems.Where(f => f.Code.StartsWith(prefix)).ExecuteDeleteAsync();
        await db.Apartments.Where(a => a.Code.StartsWith(prefix)).ExecuteDeleteAsync();
        await db.Buildings.Where(b => b.Name.StartsWith(prefix)).ExecuteDeleteAsync();
    }
}

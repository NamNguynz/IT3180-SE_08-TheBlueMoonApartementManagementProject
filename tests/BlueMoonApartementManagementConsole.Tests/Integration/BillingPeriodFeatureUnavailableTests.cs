using System.Net;
using BlueMoonApartementManagementConsole.Models.DTOs;
using BlueMoonApartementManagementConsole.Services;
using BlueMoonApartementManagementConsole.Tests.Integration.Acceptance;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;

namespace BlueMoonApartementManagementConsole.Tests.Integration;

/// <summary>
/// AC-013: khi service báo chức năng chưa khả dụng, API kỳ thu trả 400 FEATURE_UNAVAILABLE (không phải INVALID).
/// Chưa có khoản thu nào thật sự gây ra trạng thái này, nên dùng service giả; đường thật có khi lập kỳ thu có khoản dịch vụ.
/// </summary>
[Collection(SequentialDatabaseCollection.Name)]
public class BillingPeriodFeatureUnavailableTests(BlueMoonAppFactory factory)
    : AcceptanceTestBase(factory), IClassFixture<BlueMoonAppFactory>
{
    [SkippableFact]
    [Trait("PBI", "PBI-039")]
    public async Task Calculate_WhenServiceReportsFeatureUnavailable_Returns400FeatureUnavailable()
    {
        SkipIfNoDatabase();
        await using var app = Factory.WithWebHostBuilder(builder =>
            builder.ConfigureTestServices(services => services.AddScoped<IBillingPeriodService, FeatureUnavailableBillingService>()));
        var client = app.CreateClient(new WebApplicationFactoryClientOptions
        {
            BaseAddress = new Uri("https://localhost"),
            AllowAutoRedirect = false,
            HandleCookies = true
        });
        await UiFlow.LoginOkAsync(client, TestAccounts.AdminUsername, BlueMoonAppFactory.AdminPassword, UserRole.BQT);

        var response = await client.GetAsync("/api/ky-thu/tinh-phi?khoanThu=1&hoGiaDinh=1");

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var (code, message) = await UiFlow.ReadErrorAsync(response);
        Assert.Equal("FEATURE_UNAVAILABLE", code);
        Assert.Equal("Tính năng không khả dụng.", message);
    }

    /// <summary>Service giả: chỉ tính thử, và luôn báo chức năng chưa khả dụng.</summary>
    private sealed class FeatureUnavailableBillingService : IBillingPeriodService
    {
        public Task<FeeItemOperationResult<FeeCalculationResponse>> CalculateAsync(
            int feeItemId, int householdId, DateOnly? date, RateMode mode, CancellationToken ct = default) =>
            Task.FromResult(new FeeItemOperationResult<FeeCalculationResponse>(
                FeeItemStatus.FeatureUnavailable, Message: "Tính năng không khả dụng."));

        public Task<IReadOnlyList<BillingPeriodSummaryResponse>> GetAllAsync(CancellationToken ct = default) =>
            throw new NotSupportedException();

        public Task<BillingPeriodResponse?> GetByIdAsync(int id, CancellationToken ct = default) =>
            throw new NotSupportedException();

        public Task<FeeItemOperationResult<BillingPeriodResponse>> CreateAsync(
            int actorId, string actorName, CreateBillingPeriodRequest request, CancellationToken ct = default) =>
            throw new NotSupportedException();

        public Task<IReadOnlyList<HouseholdOptionResponse>> GetHouseholdOptionsAsync(CancellationToken ct = default) =>
            throw new NotSupportedException();

        public Task<FeeItemOperationResult<BillingPeriodResponse>> SupplementAsync(
            int actorId, string actorName, int id, CancellationToken ct = default) =>
            throw new NotSupportedException();
    }
}

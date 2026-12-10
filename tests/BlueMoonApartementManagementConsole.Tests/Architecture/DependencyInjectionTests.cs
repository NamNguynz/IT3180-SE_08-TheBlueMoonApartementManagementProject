using BlueMoonApartementManagementConsole.BackEnd.Services;
using BlueMoonApartementManagementConsole.Tests.Integration;
using Microsoft.Extensions.DependencyInjection;

namespace BlueMoonApartementManagementConsole.Tests.Architecture;

/// <summary>
/// A6.9: mọi interface service/repository/security phải có implementation và được đăng ký DI.
/// Chạy trên app thật (Program.cs) nên cần PostgreSQL test; thiếu BLUEMOON_TEST_CONNECTION thì skip.
/// </summary>
[Collection(SequentialDatabaseCollection.Name)]
public class DependencyInjectionTests(BlueMoonAppFactory factory) : IClassFixture<BlueMoonAppFactory>
{
    [SkippableFact]
    public void AllServiceAndRepositoryInterfaces_AreRegistered()
    {
        Skip.If(BlueMoonAppFactory.ConnectionString is null, BlueMoonAppFactory.SkipReason);

        var services = factory.Services;
        var isService = services.GetRequiredService<IServiceProviderIsService>();

        var interfaces = typeof(IAuthService).Assembly.GetTypes()
            .Where(t => t.IsInterface && !t.IsGenericTypeDefinition)
            .Where(t => t.Namespace is { } ns
                        && (ns.StartsWith("BlueMoonApartementManagementConsole.BackEnd.Services", StringComparison.Ordinal)
                            || ns.StartsWith("BlueMoonApartementManagementConsole.BackEnd.Repositories", StringComparison.Ordinal)
                            || ns.StartsWith("BlueMoonApartementManagementConsole.BackEnd.Infrastructures.Security", StringComparison.Ordinal)))
            .OrderBy(t => t.FullName, StringComparer.Ordinal)
            .ToList();
        Assert.NotEmpty(interfaces);

        var missing = interfaces
            .Where(t => !isService.IsService(t))
            .Select(t => t.FullName)
            .ToList();
        Assert.True(missing.Count == 0, "Interface chưa đăng ký DI: " + string.Join(", ", missing));
    }
}

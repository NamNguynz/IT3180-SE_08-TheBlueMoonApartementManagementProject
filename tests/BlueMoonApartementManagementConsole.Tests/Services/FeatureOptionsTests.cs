using BlueMoonApartementManagementConsole.Infrastructure.Features;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace BlueMoonApartementManagementConsole.Tests.Services;

/// <summary>
/// Cờ phát hành Features:ServicesV2 (AC-013, G6-9): không cấu hình thì bật, cấu hình false thì tắt.
/// Đăng ký giống Program.cs: AddOptions + Bind từ mục "Features".
/// </summary>
public class FeatureOptionsTests
{
    private static IOptions<FeatureOptions> Resolve(params (string Key, string Value)[] settings)
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(settings.Select(s => new KeyValuePair<string, string?>(s.Key, s.Value)))
            .Build();

        var services = new ServiceCollection();
        services.AddOptions<FeatureOptions>().Bind(configuration.GetSection(FeatureOptions.Section));
        return services.BuildServiceProvider().GetRequiredService<IOptions<FeatureOptions>>();
    }

    [Fact]
    [Trait("PBI", "PBI-039")]
    public void ServicesV2_IsOn_WhenNotConfigured()
    {
        Assert.True(Resolve().Value.ServicesV2);
    }

    [Theory]
    [Trait("PBI", "PBI-039")]
    [InlineData("false", false)]
    [InlineData("False", false)]
    [InlineData("true", true)]
    public void ServicesV2_FollowsConfiguration(string value, bool expected)
    {
        Assert.Equal(expected, Resolve(("Features:ServicesV2", value)).Value.ServicesV2);
    }

    [Fact]
    [Trait("PBI", "PBI-039")]
    public void ServicesV2_WithInvalidValue_Throws_InsteadOfSilentlyTurningOn()
    {
        var options = Resolve(("Features:ServicesV2", "abc"));

        Assert.Throws<InvalidOperationException>(() => options.Value);
    }
}

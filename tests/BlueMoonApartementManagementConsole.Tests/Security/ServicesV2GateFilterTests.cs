using BlueMoonApartementManagementConsole.Infrastructure.Features;
using BlueMoonApartementManagementConsole.Models.DTOs;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Abstractions;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Options;

namespace BlueMoonApartementManagementConsole.Tests.Security;

/// <summary>Cổng phát hành API dịch vụ (AC-013): cờ bật thì cho qua, cờ tắt thì chặn bằng 400 FEATURE_UNAVAILABLE.</summary>
public class ServicesV2GateFilterTests
{
    private static AuthorizationFilterContext Run(bool servicesV2)
    {
        var filter = new ServicesV2GateFilter(Options.Create(new FeatureOptions { ServicesV2 = servicesV2 }));
        var action = new ActionContext(new DefaultHttpContext(), new RouteData(), new ActionDescriptor());
        var context = new AuthorizationFilterContext(action, []);

        filter.OnAuthorization(context);
        return context;
    }

    [Fact]
    [Trait("PBI", "PBI-039")]
    public void FlagOn_LetsTheRequestThrough()
    {
        Assert.Null(Run(servicesV2: true).Result);
    }

    [Fact]
    [Trait("PBI", "PBI-039")]
    public void FlagOff_Returns400_WithFeatureUnavailableCode_AndVietnameseMessage()
    {
        var result = Assert.IsType<BadRequestObjectResult>(Run(servicesV2: false).Result);

        var error = Assert.IsType<ApiError>(result.Value);
        Assert.Equal("FEATURE_UNAVAILABLE", error.Code);
        Assert.Equal("Tính năng không khả dụng.", error.Message);
    }

    [Fact]
    [Trait("PBI", "PBI-039")]
    public void Attribute_UsesTheGateFilter()
    {
        var attribute = new ServicesV2GateAttribute();

        Assert.Equal(typeof(ServicesV2GateFilter), attribute.ImplementationType);
    }
}

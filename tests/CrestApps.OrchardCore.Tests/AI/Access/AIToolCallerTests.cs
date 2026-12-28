using System.Security.Claims;
using CrestApps.Core.Security;
using CrestApps.Core.Services;
using CrestApps.OrchardCore.AI.Access;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;

namespace CrestApps.OrchardCore.Tests.AI.Access;

/// <summary>
/// A phone or SMS channel publishes the customer as a visitor on purpose, even when a staff member's request starts the
/// turn, so the tools see the visitor and never the staff member.
/// </summary>
public sealed class AIToolCallerTests
{
    private static readonly ClaimsPrincipal _staff = new(new ClaimsIdentity([new Claim(ClaimTypes.NameIdentifier, "staff")], "Test"));

    [Fact]
    public async Task Get_TrustsTheVisitorTheChannelPublished_OverTheRequestsUser()
    {
        // Arrange
        await using var services = Services(withAccessor: true);
        var visitor = new ClaimsPrincipal(new ClaimsIdentity());
        services.GetRequiredService<IUserAccessor>().User = visitor;

        // Act and Assert
        Assert.Same(visitor, AIToolCallerPrincipal.Get(services));
        Assert.Null(AIToolCallerPrincipal.GetSignedIn(services));
    }

    [Fact]
    public async Task Get_WithoutAPublishedCaller_IsTheRequestsUser()
    {
        // Arrange
        await using var withAccessor = Services(withAccessor: true);
        await using var withoutAccessor = Services(withAccessor: false);

        // Act and Assert
        Assert.Same(_staff, AIToolCallerPrincipal.GetSignedIn(withAccessor));
        Assert.Same(_staff, AIToolCallerPrincipal.GetSignedIn(withoutAccessor));
    }

    [Fact]
    public async Task Get_WithAnAccessorThatHoldsNobody_IsTheRequestsUser()
    {
        // Arrange: an accessor that, unlike CrestApps.Core's, does not fall back to the request's user.
        var services = new ServiceCollection();
        services.AddSingleton<IHttpContextAccessor>(new HttpContextAccessor { HttpContext = new DefaultHttpContext { User = _staff } });
        services.AddSingleton<IUserAccessor>(new EmptyUserAccessor());
        await using var provider = services.BuildServiceProvider();

        // Act and Assert
        Assert.Same(_staff, AIToolCallerPrincipal.GetSignedIn(provider));
    }

    private static ServiceProvider Services(bool withAccessor)
    {
        var services = new ServiceCollection();
        var httpContextAccessor = new HttpContextAccessor { HttpContext = new DefaultHttpContext { User = _staff } };

        services.AddSingleton<IHttpContextAccessor>(httpContextAccessor);

        if (withAccessor)
        {
            services.AddSingleton<IUserAccessor>(new UserAccessor(httpContextAccessor));
        }

        return services.BuildServiceProvider();
    }

    private sealed class EmptyUserAccessor : IUserAccessor
    {
        public ClaimsPrincipal User { get; set; }
    }
}

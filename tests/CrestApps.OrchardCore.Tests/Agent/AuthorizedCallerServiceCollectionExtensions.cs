using System.Security.Claims;
using CrestApps.Core.Security;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Moq;

namespace CrestApps.OrchardCore.Tests.Agent;

/// <summary>
/// Registers a signed-in caller who holds every permission, for tests of what a tool, or the policy its registration
/// declares, does for a caller who may use it.
/// </summary>
internal static class AuthorizedCallerServiceCollectionExtensions
{
    public static IServiceCollection AddAuthorizedCaller(this IServiceCollection services)
        => services
            .AddSingleton<IHttpContextAccessor>(new HttpContextAccessor { HttpContext = new DefaultHttpContext { User = SignedInUser() } })
            .AddCaller(SignedInUser())
            .AddAllowingAuthorization();

    /// <summary>
    /// Registers who calls the tool, as the chat hub publishes its caller.
    /// </summary>
    public static IServiceCollection AddCaller(this IServiceCollection services, ClaimsPrincipal caller)
        => services.AddSingleton<IUserAccessor>(new FixedUserAccessor { User = caller });

    /// <summary>
    /// Grants every permission to whoever is signed in, for tests that bring their own <see cref="IHttpContextAccessor"/>.
    /// </summary>
    public static IServiceCollection AddAllowingAuthorization(this IServiceCollection services)
    {
        var authorization = new Mock<IAuthorizationService>();
        authorization
            .Setup(service => service.AuthorizeAsync(It.IsAny<ClaimsPrincipal>(), It.IsAny<object>(), It.IsAny<IEnumerable<IAuthorizationRequirement>>()))
            .ReturnsAsync(AuthorizationResult.Success());

        return services.AddSingleton(authorization.Object);
    }

    public static ClaimsPrincipal SignedInUser()
        => new(new ClaimsIdentity([new Claim(ClaimTypes.NameIdentifier, "admin")], "Test"));

    private sealed class FixedUserAccessor : IUserAccessor
    {
        public ClaimsPrincipal User { get; set; }
    }
}

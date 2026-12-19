using System.Security.Claims;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;

namespace CrestApps.OrchardCore.AI.Core.ServiceIdentity;

/// <summary>
/// A simulation runs a profile on what a person types. It runs as the profile's role only when that person may choose
/// the role; otherwise as a visitor, so nobody makes a stronger role act on their own input.
/// </summary>
public static class AIServiceIdentitySimulations
{
    /// <summary>
    /// Keeps a role principal only when the person of the current request may choose its role.
    /// </summary>
    /// <param name="services">The services.</param>
    /// <param name="principal">The principal the profile's identity resolved to; <see langword="null"/> for a visitor.</param>
    /// <returns>The principal to run as; <see langword="null"/> for a visitor.</returns>
    public static async Task<ClaimsPrincipal> KeepIfChoosableAsync(IServiceProvider services, ClaimsPrincipal principal)
    {
        ArgumentNullException.ThrowIfNull(services);

        var roleName = AIServiceIdentityPrincipals.GetGrantingRole(principal);

        if (roleName is null)
        {
            return principal;
        }

        var roles = services.GetService<AIServiceIdentityRoles>();
        var person = services.GetService<IHttpContextAccessor>()?.HttpContext?.User;

        return roles is not null && await roles.CanChooseAsync(person, roleName)
            ? principal
            : null;
    }
}

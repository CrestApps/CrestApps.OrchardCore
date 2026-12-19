using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Security;
using OrchardCore.Security.Services;

namespace CrestApps.OrchardCore.AI.Core.ServiceIdentity;

/// <summary>
/// Grants an AI service identity exactly the permissions of its role, and refuses every other permission. A service
/// identity is authenticated, so without this Orchard Core would also give it what the Authenticated role grants, and a
/// handler that reads role claims could give it more.
/// </summary>
/// <remarks>
/// The role's permissions are read from the role store on each request, so a change to the role applies right away. A
/// role that no longer exists grants nothing.
/// </remarks>
public sealed class AIServiceIdentityPermissionHandler : AuthorizationHandler<PermissionRequirement>
{
    private readonly Dictionary<string, Claim[]> _roleClaims = new(StringComparer.OrdinalIgnoreCase);
    private readonly IServiceProvider _serviceProvider;
    private readonly IPermissionGrantingService _permissionGrantingService;

    /// <summary>
    /// Initializes a new instance of the <see cref="AIServiceIdentityPermissionHandler"/> class.
    /// </summary>
    /// <param name="serviceProvider">The services, which give the role service when the Roles feature is on.</param>
    /// <param name="permissionGrantingService">Decides whether claims grant a permission.</param>
    public AIServiceIdentityPermissionHandler(
        IServiceProvider serviceProvider,
        IPermissionGrantingService permissionGrantingService)
    {
        _serviceProvider = serviceProvider;
        _permissionGrantingService = permissionGrantingService;
    }

    /// <inheritdoc/>
    protected override async Task HandleRequirementAsync(AuthorizationHandlerContext context, PermissionRequirement requirement)
    {
        var role = AIServiceIdentityPrincipals.GetGrantingRole(context.User);

        if (role is null)
        {
            return;
        }

        if (_permissionGrantingService.IsGranted(requirement, await GetRoleClaimsAsync(role)))
        {
            context.Succeed(requirement);

            return;
        }

        // Refused even when another handler, such as the one for the Authenticated role, would grant it.
        context.Fail();
    }

    private async Task<Claim[]> GetRoleClaimsAsync(string role)
    {
        if (_roleClaims.TryGetValue(role, out var claims))
        {
            return claims;
        }

        var roleService = _serviceProvider.GetService<IRoleService>();

        claims = roleService is null
            ? []
            : [.. await roleService.GetRoleClaimsAsync(role)];

        _roleClaims[role] = claims;

        return claims;
    }
}

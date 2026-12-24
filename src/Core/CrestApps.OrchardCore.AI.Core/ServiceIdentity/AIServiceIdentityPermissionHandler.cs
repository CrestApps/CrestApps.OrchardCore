using System.Security.Claims;
using CrestApps.Core.AI.Tooling;
using CrestApps.OrchardCore.AI.Core.ApiKeys;
using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using OrchardCore;
using OrchardCore.Security;
using OrchardCore.Security.Permissions;
using OrchardCore.Security.Services;

namespace CrestApps.OrchardCore.AI.Core.ServiceIdentity;

/// <summary>
/// Grants an AI service identity exactly the permissions of its role, and what visitors may do, and refuses every other
/// permission. A service identity is authenticated, so without this Orchard Core would also give it what the
/// Authenticated role grants, and a handler that reads role claims could give it more. A caller that acts as several
/// roles, such as a server API key, holds what any of them grants.
/// </summary>
/// <remarks>
/// <para>
/// Every permission its role does not grant is refused, even when another handler would grant it, such as one that
/// grants a permission to anyone signed in, or that counts any signed-in principal as a member of the Authenticated role.
/// </para>
/// <para>
/// The one exception is a permission over all records named in <see cref="AIServiceIdentityOptions.RecordPermissions"/>
/// and checked for one record, for a principal that is nothing but service identities acting as roles (see
/// <see cref="AIServiceIdentityPrincipals.CreateRolePrincipal"/>) and the identity of the key that let it in, which grants
/// nothing: it is granted when a role, or the Anonymous role, holds the record's own permission (an agent's
/// <c>AccessAIAgent_{name}</c>, say). A service identity added to any other principal gets no exception.
/// </para>
/// <para>
/// The role's permissions are read from the role store on each request, so a change to the role applies right away. A
/// role that no longer exists grants nothing.
/// </para>
/// </remarks>
public sealed class AIServiceIdentityPermissionHandler : AuthorizationHandler<PermissionRequirement>
{
    private readonly Dictionary<string, Claim[]> _roleClaims = new(StringComparer.OrdinalIgnoreCase);
    private readonly IServiceProvider _serviceProvider;
    private readonly IPermissionGrantingService _permissionGrantingService;
    private readonly AIServiceIdentityOptions _options;

    /// <summary>
    /// Initializes a new instance of the <see cref="AIServiceIdentityPermissionHandler"/> class.
    /// </summary>
    /// <param name="serviceProvider">The services, which give the role service when the Roles feature is on.</param>
    /// <param name="permissionGrantingService">Decides whether claims grant a permission.</param>
    /// <param name="options">The permissions that also have a permission of each record's own.</param>
    public AIServiceIdentityPermissionHandler(
        IServiceProvider serviceProvider,
        IPermissionGrantingService permissionGrantingService,
        IOptions<AIServiceIdentityOptions> options)
    {
        _serviceProvider = serviceProvider;
        _permissionGrantingService = permissionGrantingService;
        _options = options.Value;
    }

    /// <inheritdoc/>
    protected override async Task HandleRequirementAsync(AuthorizationHandlerContext context, PermissionRequirement requirement)
    {
        var roles = AIServiceIdentityPrincipals.GetGrantingRoles(context.User);

        if (roles.Count == 0)
        {
            return;
        }

        if (await IsGrantedByAnyAsync(roles, requirement))
        {
            context.Succeed(requirement);

            return;
        }

        // A permission over all records, checked for one record, is also held by who holds that record's own permission.
        // It is decided here, from the roles alone, and not left to the record's handler: the Authenticated role may hold
        // the permission over all records, which would give the service every record.
        if (context.Resource is not null &&
            _options.RecordPermissions.TryGetValue(requirement.Permission.Name, out var getRecordPermission) &&
            IsOnlyAServiceIdentity(context.User) &&
            getRecordPermission(context.Resource) is { } recordPermission &&
            await IsGrantedByAnyAsync(roles, new PermissionRequirement(recordPermission)))
        {
            context.Succeed(requirement);

            return;
        }

        // A browser key chats with the profiles it names, which the key's own handler grants. That permission covers every
        // profile, so the Authenticated role may hold it, and the refusal below would then keep the key out of its own.
        if (AIApiKeys.BrowserKeyGrants(context.User, requirement.Permission.Name, context.Resource))
        {
            return;
        }

        // Refused even when another handler, such as the one for the Authenticated role, would grant it.
        context.Fail();
    }

    // Service identities, and the identity of an API key or a settings key, which carries no role and no permission.
    private static bool IsOnlyAServiceIdentity(ClaimsPrincipal principal)
        => principal.Identities.All(identity =>
            string.Equals(identity.AuthenticationType, AIServiceIdentity.AuthenticationType, StringComparison.Ordinal) ||
            IsKeyIdentity(identity));

    private static bool IsKeyIdentity(ClaimsIdentity identity)
        => identity.HasClaim(claim => claim.Type is AIApiKeys.KeyClaimType or AIApiKeys.HostKeyClaimType) &&
            !identity.HasClaim(claim => claim.Type == identity.RoleClaimType || claim.Type == ClaimTypes.Role || claim.Type == Permission.ClaimType);

    // What visitors may do, a service identity may do too, as Orchard Core gives a signed-in person.
    private async Task<bool> IsGrantedByAnyAsync(IReadOnlyList<string> roles, PermissionRequirement requirement)
    {
        foreach (var role in roles.Append(OrchardCoreConstants.Roles.Anonymous))
        {
            if (_permissionGrantingService.IsGranted(requirement, await GetRoleClaimsAsync(role)))
            {
                return true;
            }
        }

        return false;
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

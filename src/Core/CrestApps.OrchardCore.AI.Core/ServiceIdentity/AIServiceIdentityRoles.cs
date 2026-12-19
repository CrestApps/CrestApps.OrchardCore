using System.Security.Claims;
using CrestApps.Core.AI.Tooling;
using CrestApps.OrchardCore.AI.Access;
using Microsoft.AspNetCore.Authorization;
using OrchardCore;
using OrchardCore.Security;
using OrchardCore.Security.Permissions;
using OrchardCore.Security.Services;

namespace CrestApps.OrchardCore.AI.Core.ServiceIdentity;

/// <summary>
/// Decides which roles an AI service identity may act as, and who may choose them. The Administrator role and any role
/// that holds the site owner permission or another security-critical permission are never used. Someone may choose a role only when they hold every permission
/// of it themselves, so the setting can't hand out more than its editor has.
/// </summary>
public sealed class AIServiceIdentityRoles
{
    private const string SiteOwnerPermissionName = "SiteOwner";

    // Permissions that are not marked security-critical but run the site: tenants, features, site, e-mail and SMS
    // settings, the OpenID server and client, external sign-in (Google, Microsoft, GitHub, Twitter, Facebook), secrets,
    // remote deployment, exports, HTTPS and reverse proxy settings, and AI API keys. Work
    // nobody watches never acts as a role that holds one. Named here because most live in modules this project can't
    // reference.
    internal static readonly HashSet<string> RefusedPermissionNames = new(StringComparer.Ordinal)
    {
        "ManageTenants",
        "ManageFeatures",
        "ManageSettings",
        "ManageResourceSettings",
        "ManageApplications",
        "ManageScopes",
        "ManageServerSettings",
        "ManageValidationSettings",
        "ManageSecrets",
        "ManageRemoteClients",
        "ManageRemoteInstances",
        "Export",
        "ManageEmailSettings",
        "ManageHttps",
        "ManageReverseProxySettings",
        AIPermissions.ManageAIApiKeys.Name,
        "ManageClientSettings",
        "ManageGoogleAuthentication",
        "ManageMicrosoftAuthentication",
        "ManageGitHubAuthentication",
        "ManageTwitterSignin",
        "ManageFacebookApp",
        "ManageSmsSettings",
    };

    private readonly IRoleService _roleService;
    private readonly IAuthorizationService _authorizationService;
    private readonly IPermissionService _permissionService;

    /// <summary>
    /// Initializes a new instance of the <see cref="AIServiceIdentityRoles"/> class.
    /// </summary>
    /// <param name="roleService">The role service, or <see langword="null"/> when the Roles feature is off.</param>
    /// <param name="authorizationService">The authorization service.</param>
    /// <param name="permissionService">The permission service, which knows what each permission implies.</param>
    public AIServiceIdentityRoles(
        IAuthorizationService authorizationService,
        IRoleService roleService = null,
        IPermissionService permissionService = null)
    {
        _roleService = roleService;
        _authorizationService = authorizationService;
        _permissionService = permissionService;
    }

    /// <summary>
    /// Gets the roles a service identity may act as, whoever chooses.
    /// </summary>
    /// <returns>The names of the roles.</returns>
    public async Task<IReadOnlyList<string>> GetUsableRolesAsync()
    {
        if (_roleService is null)
        {
            return [];
        }

        var names = new List<string>();

        foreach (var role in await _roleService.GetRolesAsync())
        {
            if (await IsUsableAsync(role.RoleName))
            {
                names.Add(role.RoleName);
            }
        }

        return [.. names.Order(StringComparer.OrdinalIgnoreCase)];
    }

    /// <summary>
    /// Gets the roles a person may choose for a service identity.
    /// </summary>
    /// <param name="editor">The person.</param>
    /// <returns>The names of the roles.</returns>
    public async Task<IReadOnlyList<string>> GetChoosableRolesAsync(ClaimsPrincipal editor)
    {
        var names = new List<string>();

        foreach (var role in await GetUsableRolesAsync())
        {
            if (await HoldsEveryPermissionAsync(editor, role))
            {
                names.Add(role);
            }
        }

        return names;
    }

    /// <summary>
    /// Determines whether a person may choose a role for a service identity. Nobody needs anything to choose a visitor.
    /// Work that already runs as a service identity, or an application without a user, never chooses a role: only a
    /// signed-in person does.
    /// </summary>
    /// <param name="editor">The person.</param>
    /// <param name="roleName">The role, or <see langword="null"/> for a visitor.</param>
    /// <returns><see langword="true"/> when the person may choose it.</returns>
    public async Task<bool> CanChooseAsync(ClaimsPrincipal editor, string roleName)
    {
        if (string.IsNullOrWhiteSpace(roleName))
        {
            return true;
        }

        if (AIToolCallerPrincipal.GetCaller(editor).Trust != AIToolCallerTrust.User)
        {
            return false;
        }

        return await IsUsableAsync(roleName) && await HoldsEveryPermissionAsync(editor, roleName);
    }

    /// <summary>
    /// Determines whether a service identity may act as a role: the role exists, it is not the Anonymous role (that is
    /// the visitor), and it is neither the Administrator role nor a role that holds the site owner permission, another
    /// security-critical permission, or one of the permissions that run the site, such as managing tenants, features,
    /// settings, the OpenID server, secrets or AI API keys.
    /// </summary>
    /// <param name="roleName">The role.</param>
    /// <returns><see langword="true"/> when the role may be used.</returns>
    public async Task<bool> IsUsableAsync(string roleName)
    {
        if (_roleService is null ||
            string.IsNullOrWhiteSpace(roleName) ||
            string.Equals(roleName, OrchardCoreConstants.Roles.Anonymous, StringComparison.OrdinalIgnoreCase) ||
            await _roleService.IsAdminRoleAsync(roleName))
        {
            return false;
        }

        var roles = await _roleService.GetRolesAsync();

        if (!roles.Any(role => string.Equals(role.RoleName, roleName, StringComparison.OrdinalIgnoreCase)))
        {
            return false;
        }

        var claims = await _roleService.GetRoleClaimsAsync(roleName);
        var known = await GetKnownPermissionsAsync();

        // A role that may change who has access, or that holds any other security-critical permission, is as strong
        // as an administrator for work nobody watches.
        return !claims.Any(claim => claim.Type == Permission.ClaimType &&
            (string.Equals(claim.Value, SiteOwnerPermissionName, StringComparison.Ordinal) ||
            RefusedPermissionNames.Contains(claim.Value ?? string.Empty) ||
            known.TryGetValue(claim.Value ?? string.Empty, out var permission) && permission.IsSecurityCritical));
    }

    private async Task<bool> HoldsEveryPermissionAsync(ClaimsPrincipal editor, string roleName)
    {
        if (editor?.Identity?.IsAuthenticated != true)
        {
            return false;
        }

        var known = await GetKnownPermissionsAsync();

        foreach (var claim in await _roleService.GetRoleClaimsAsync(roleName))
        {
            if (claim.Type != Permission.ClaimType || string.IsNullOrEmpty(claim.Value))
            {
                continue;
            }

            var permission = known.TryGetValue(claim.Value, out var found) ? found : new Permission(claim.Value);

            if (!await _authorizationService.AuthorizeAsync(editor, permission))
            {
                return false;
            }
        }

        return true;
    }

    private async Task<Dictionary<string, Permission>> GetKnownPermissionsAsync()
        => _permissionService is null
            ? new Dictionary<string, Permission>(StringComparer.Ordinal)
            : (await _permissionService.GetPermissionsAsync())
                .GroupBy(permission => permission.Name, StringComparer.Ordinal)
                .ToDictionary(group => group.Key, group => group.First(), StringComparer.Ordinal);
}

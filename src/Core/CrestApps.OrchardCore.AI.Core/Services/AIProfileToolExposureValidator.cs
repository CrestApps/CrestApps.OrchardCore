using System.Security.Claims;
using CrestApps.Core.AI.Models;
using CrestApps.OrchardCore.AI.Core.ApiKeys;
using CrestApps.OrchardCore.AI.Core.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Options;
using OrchardCore;
using OrchardCore.Security.Permissions;
using OrchardCore.Security.Services;

namespace CrestApps.OrchardCore.AI.Core.Services;

/// <summary>
/// Finds the tools of a profile that someone who can use the profile may not use (SEC-A3). A tool with a registered
/// permission (<see cref="AIToolPermissionOptions"/>) refuses a caller without it, and refuses every caller who isn't
/// signed in, so a profile that visitors who aren't signed in (the Anonymous role, or a browser key that names the
/// profile), or a role without the permission, can use would offer them a tool that only says no; worse, it shows that
/// an administrator meant those people to have it. Such a profile doesn't save until the tool, the role's access or the
/// role's permissions change. Every place that saves a profile asks this validator: the profile editor, the profiles
/// API, the AI profile recipe steps, the profile wizard and builder, and restoring a version.
/// </summary>
public sealed class AIProfileToolExposureValidator
{
    private const string AuthenticationType = "AIProfileToolExposure";

    private readonly IAuthorizationService _authorizationService;
    private readonly AIToolPermissionOptions _toolPermissions;
    private readonly IdentityOptions _identityOptions;
    private readonly IRoleService _roleService;
    private readonly IAIApiKeyStore _apiKeyStore;

    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="AIProfileToolExposureValidator"/> class.
    /// </summary>
    /// <param name="authorizationService">The authorization service.</param>
    /// <param name="toolPermissions">The permission each tool needs.</param>
    /// <param name="identityOptions">The identity options, for the role claim type.</param>
    /// <param name="stringLocalizer">The string localizer for the messages.</param>
    /// <param name="roleService">The role service, when the Roles feature is on.</param>
    /// <param name="apiKeyStore">The API keys, when the API Keys feature is on.</param>
    public AIProfileToolExposureValidator(
        IAuthorizationService authorizationService,
        IOptions<AIToolPermissionOptions> toolPermissions,
        IOptions<IdentityOptions> identityOptions,
        IStringLocalizer<AIProfileToolExposureValidator> stringLocalizer,
        IRoleService roleService = null,
        IAIApiKeyStore apiKeyStore = null)
    {
        _authorizationService = authorizationService;
        _toolPermissions = toolPermissions.Value;
        _identityOptions = identityOptions.Value;
        S = stringLocalizer;
        _roleService = roleService;
        _apiKeyStore = apiKeyStore;
    }

    /// <summary>
    /// Gets the tools of the profile, during a conversation and after it, that someone who can use it may not use.
    /// </summary>
    /// <param name="profile">The profile, as it will be saved.</param>
    /// <returns>Each role or browser key that can use the profile and a tool it may not use; empty when there are none.</returns>
    public Task<IReadOnlyList<AIToolExposureIssue>> ValidateAsync(AIProfile profile)
    {
        ArgumentNullException.ThrowIfNull(profile);

        return ValidateAsync(profile, AIProfileToolNames.All(profile));
    }

    /// <summary>
    /// Gets the given tools of the profile that someone who can use it may not use.
    /// </summary>
    /// <param name="profile">The profile, as it will be saved.</param>
    /// <param name="toolNames">The tools the profile runs with its callers.</param>
    /// <returns>Each role or browser key that can use the profile and a tool it may not use; empty when there are none.</returns>
    public async Task<IReadOnlyList<AIToolExposureIssue>> ValidateAsync(AIProfile profile, IEnumerable<string> toolNames)
    {
        ArgumentNullException.ThrowIfNull(profile);

        var guarded = GetGuardedTools(toolNames);

        if (guarded.Length == 0)
        {
            return [];
        }

        var issues = new List<AIToolExposureIssue>();

        foreach (var role in await GetRoleNamesAsync())
        {
            var principal = await CreatePrincipalAsync(role);

            if (principal is null || !await _authorizationService.AuthorizeAsync(principal, AIPermissions.QueryAnyAIProfile, profile))
            {
                continue;
            }

            foreach (var (name, permission) in guarded)
            {
                if (!await _authorizationService.AuthorizeAsync(principal, permission))
                {
                    issues.Add(new AIToolExposureIssue(role, name, permission.Name));
                }
            }
        }

        // A browser key lets anyone on its web sites chat with the profiles it names, and a tool treats its callers as
        // not signed in, so every guarded tool refuses them whatever the permission.
        foreach (var key in await GetBrowserKeysAsync(profile))
        {
            issues.AddRange(guarded.Select(tool => new AIToolExposureIssue(OrchardCoreConstants.Roles.Anonymous, tool.Name, tool.Permission.Name, key)));
        }

        return issues;
    }

    /// <summary>
    /// Gets the tools of the profile that refuse a caller who isn't signed in: those with a registered permission.
    /// </summary>
    /// <param name="profile">The profile.</param>
    /// <returns>The tool names; empty when every tool is open to anyone.</returns>
    public IReadOnlyList<string> GetToolsThatNeedASignedInCaller(AIProfile profile)
    {
        ArgumentNullException.ThrowIfNull(profile);

        return GetGuardedTools(AIProfileToolNames.All(profile)).Select(tool => tool.Name).ToArray();
    }

    /// <summary>
    /// Gets the message that explains an issue to the person saving the profile.
    /// </summary>
    /// <param name="issue">The issue.</param>
    /// <returns>The localized message.</returns>
    public LocalizedString Describe(AIToolExposureIssue issue)
    {
        ArgumentNullException.ThrowIfNull(issue);

        if (!string.IsNullOrEmpty(issue.BrowserKey))
        {
            return S["The '{0}' browser key can chat with this profile, and people who chat through a browser key aren't signed in, so the profile can't have the '{1}' tool, which needs a signed-in caller with the '{2}' permission.", issue.BrowserKey, issue.ToolName, issue.Permission];
        }

        return string.Equals(issue.Role, OrchardCoreConstants.Roles.Anonymous, StringComparison.OrdinalIgnoreCase)
            ? S["Visitors who aren't signed in can use this profile, so it can't have the '{0}' tool, which needs a signed-in caller with the '{1}' permission.", issue.ToolName, issue.Permission]
            : S["The '{0}' role can use this profile but doesn't have the '{1}' permission the '{2}' tool needs. Remove the tool, grant the role the permission, or stop the role from using the profile.", issue.Role, issue.Permission, issue.ToolName];
    }

    /// <summary>
    /// Gets the messages for every tool of the profile, during a conversation and after it, that someone who can use it
    /// may not use.
    /// </summary>
    /// <param name="profile">The profile, as it will be saved.</param>
    /// <returns>The localized messages; empty when the profile may be saved.</returns>
    public async Task<IReadOnlyList<string>> GetErrorsAsync(AIProfile profile)
        => (await ValidateAsync(profile)).Select(issue => Describe(issue).Value).Distinct(StringComparer.Ordinal).ToArray();

    private (string Name, Permission Permission)[] GetGuardedTools(IEnumerable<string> toolNames)
        => (toolNames ?? [])
            .Where(name => !string.IsNullOrWhiteSpace(name))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .Select(name => (Name: name, Permission: _toolPermissions.GetPermission(name)))
            .Where(tool => tool.Permission is not null)
            .ToArray();

    // The enabled browser keys that name the profile. An expired key is counted too: extending its expiry needs no
    // profile save, so it would reach the profile again with the tool.
    private async Task<IEnumerable<string>> GetBrowserKeysAsync(AIProfile profile)
    {
        if (_apiKeyStore is null || string.IsNullOrEmpty(profile.ItemId))
        {
            return [];
        }

        return (await _apiKeyStore.GetAllAsync())
            .Where(key => key.Kind == AIApiKeyKind.Browser && key.Enabled && key.AllowedProfileIds?.Contains(profile.ItemId, StringComparer.Ordinal) == true)
            .Select(key => key.Name ?? key.Prefix)
            .ToArray();
    }

    // Visitors who aren't signed in are checked whether or not the Roles feature lists the Anonymous role.
    private async Task<IEnumerable<string>> GetRoleNamesAsync()
    {
        var names = new List<string> { OrchardCoreConstants.Roles.Anonymous };

        if (_roleService is not null)
        {
            names.AddRange((await _roleService.GetRolesAsync())
                .Select(role => role.RoleName)
                .Where(name => !string.IsNullOrEmpty(name) && !string.Equals(name, OrchardCoreConstants.Roles.Anonymous, StringComparison.OrdinalIgnoreCase)));
        }

        return names;
    }

    // A person who holds only the role: what Orchard Core signs them in with. Administrators may use every tool.
    private async Task<ClaimsPrincipal> CreatePrincipalAsync(string role)
    {
        if (string.Equals(role, OrchardCoreConstants.Roles.Anonymous, StringComparison.OrdinalIgnoreCase))
        {
            return new ClaimsPrincipal(new ClaimsIdentity());
        }

        if (string.Equals(role, OrchardCoreConstants.Roles.Authenticated, StringComparison.OrdinalIgnoreCase))
        {
            return new ClaimsPrincipal(new ClaimsIdentity(AuthenticationType));
        }

        if (await _roleService.IsAdminRoleAsync(role))
        {
            return null;
        }

        var claims = new List<Claim> { new(_identityOptions.ClaimsIdentity.RoleClaimType, role) };
        claims.AddRange(await _roleService.GetRoleClaimsAsync(role));

        return new ClaimsPrincipal(new ClaimsIdentity(claims, AuthenticationType));
    }
}

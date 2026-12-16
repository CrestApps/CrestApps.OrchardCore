using System.Security.Claims;
using CrestApps.Core.AI.Models;
using CrestApps.Core.AI.Profiles;
using CrestApps.OrchardCore.AI.Core.Services;
using Microsoft.AspNetCore.Authorization;
using OrchardCore.Security.Permissions;
using OrchardCore.Security.Services;

namespace CrestApps.OrchardCore.AI.Core.ApiKeys;

/// <summary>
/// What a person may let an API key reach: a key acts with its roles, or chats with its profiles, for everyone who has
/// it, so nobody sets one up, or turns one back on, for more than they could grant themselves. The key's editor and the
/// key tool of the AI agent share these rules.
/// </summary>
public static class AIApiKeyGrantRules
{
    // Orchard Core's permission to manage roles; holding it means a person may give any role.
    private static readonly Permission _manageRoles = new("ManageRoles");

    /// <summary>
    /// Whether a change lets a key reach again everything it is set up for: it is turned back on, or it expires later than
    /// before or never. Whoever makes such a change must be able to grant all of it, not only what they add.
    /// </summary>
    /// <param name="wasEnabled">Whether the key was enabled before the change.</param>
    /// <param name="previousExpiresUtc">When the key expired before the change, or <see langword="null"/> for never.</param>
    /// <param name="changed">The key after the change.</param>
    /// <returns><see langword="true"/> when the change reopens the key.</returns>
    public static bool Reopens(bool wasEnabled, DateTime? previousExpiresUtc, AIApiKey changed)
    {
        ArgumentNullException.ThrowIfNull(changed);

        return (changed.Enabled && !wasEnabled) ||
            (previousExpiresUtc is { } previous && (changed.ExpiresUtc is null || changed.ExpiresUtc > previous));
    }

    /// <summary>
    /// Gets the roles a person may not give a key: they may give only roles they hold, unless they may manage roles.
    /// </summary>
    /// <param name="roleService">Lists the site's roles.</param>
    /// <param name="authorizationService">The authorization service.</param>
    /// <param name="user">The person.</param>
    /// <param name="roles">The key's roles.</param>
    /// <param name="keptRoles">The roles the key already had, which are not checked; empty to check every role.</param>
    /// <returns>The refused roles.</returns>
    public static async Task<IReadOnlyList<string>> GetRefusedRolesAsync(
        IRoleService roleService,
        IAuthorizationService authorizationService,
        ClaimsPrincipal user,
        IEnumerable<string> roles,
        IEnumerable<string> keptRoles)
    {
        ArgumentNullException.ThrowIfNull(roleService);
        ArgumentNullException.ThrowIfNull(authorizationService);

        return AIApiKeyRoleRules.GetRefusedRoles(
            roles,
            keptRoles,
            await roleService.GetRoleNamesAsync(),
            role => user?.IsInRole(role) == true,
            user is not null && await authorizationService.AuthorizeAsync(user, _manageRoles));
    }

    /// <summary>
    /// Gets the roles of a key that no longer exist on the site. <see cref="GetRefusedRolesAsync"/> refuses them for
    /// everyone, so they are told apart: no one can grant them, and they have to be taken off the key.
    /// </summary>
    /// <param name="roleService">Lists the site's roles.</param>
    /// <param name="roles">The key's roles.</param>
    /// <returns>The roles that don't exist.</returns>
    public static async Task<IReadOnlyList<string>> GetMissingRolesAsync(IRoleService roleService, IEnumerable<string> roles)
    {
        ArgumentNullException.ThrowIfNull(roleService);

        var available = (await roleService.GetRoleNamesAsync()).ToHashSet(StringComparer.OrdinalIgnoreCase);

        return (roles ?? []).Where(role => !string.IsNullOrWhiteSpace(role) && !available.Contains(role)).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
    }

    /// <summary>
    /// Gets the profiles a person may not let a browser key chat with: those they may not chat with themselves, by the same
    /// check the completion endpoint makes, and those that do not exist.
    /// </summary>
    /// <param name="profileManager">Finds the profiles.</param>
    /// <param name="authorizationService">The authorization service.</param>
    /// <param name="user">The person.</param>
    /// <param name="profileIds">The profiles to check.</param>
    /// <returns>The names of the refused profiles.</returns>
    public static async Task<IReadOnlyList<string>> GetRefusedProfilesAsync(
        IAIProfileManager profileManager,
        IAuthorizationService authorizationService,
        ClaimsPrincipal user,
        IEnumerable<string> profileIds)
    {
        ArgumentNullException.ThrowIfNull(profileManager);
        ArgumentNullException.ThrowIfNull(authorizationService);

        var refused = new List<string>();

        foreach (var profileId in profileIds ?? [])
        {
            var profile = await profileManager.FindByIdAsync(profileId);

            if (profile is null || user is null || !await authorizationService.AuthorizeAsync(user, AIPermissions.QueryAnyAIProfile, profile))
            {
                refused.Add(GetTitle(profile, profileId));
            }
        }

        return refused;
    }

    /// <summary>
    /// Gets the profiles that have tools a caller who isn't signed in may not use, with those tools. A browser key can't
    /// chat with them, since the people who chat through it aren't signed in.
    /// </summary>
    /// <param name="profileManager">Finds the profiles.</param>
    /// <param name="exposureValidator">Finds the tools of a profile that refuse callers who aren't signed in.</param>
    /// <param name="profileIds">The profiles to check.</param>
    /// <returns>The names of the profiles and their tools.</returns>
    public static async Task<IReadOnlyList<(string ProfileName, IReadOnlyList<string> Tools)>> GetProfilesWithSignedInToolsAsync(
        IAIProfileManager profileManager,
        AIProfileToolExposureValidator exposureValidator,
        IEnumerable<string> profileIds)
    {
        ArgumentNullException.ThrowIfNull(profileManager);
        ArgumentNullException.ThrowIfNull(exposureValidator);

        var found = new List<(string ProfileName, IReadOnlyList<string> Tools)>();

        foreach (var profileId in profileIds ?? [])
        {
            if (await profileManager.FindByIdAsync(profileId) is { } profile &&
                exposureValidator.GetToolsThatNeedASignedInCaller(profile) is { Count: > 0 } tools)
            {
                found.Add((GetTitle(profile, profileId), tools));
            }
        }

        return found;
    }

    private static string GetTitle(AIProfile profile, string profileId)
        => profile?.DisplayText ?? profile?.Name ?? profileId;
}

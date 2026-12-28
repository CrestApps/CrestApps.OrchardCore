using System.Security.Claims;
using CrestApps.Core.AI.Profiles;
using Microsoft.AspNetCore.Authorization;

namespace CrestApps.OrchardCore.AI.Core.ApiKeys;

/// <summary>
/// Keeps someone from opening an AI profile they may not query themselves to the public through a browser key. A profile
/// that is on a key already was put there by someone with more access: whoever edits the key keeps it as it is, but may not
/// add a web site, enable the key again or make it last longer.
/// </summary>
public static class AIApiKeyProfileLock
{
    /// <summary>
    /// Gets the profiles of a key that the editor may not query. A profile that was deleted can't be chatted with, so it is
    /// not one of them.
    /// </summary>
    /// <param name="authorizationService">Decides which profiles a person may query, as the chat does.</param>
    /// <param name="profileManager">Finds the profiles.</param>
    /// <param name="editor">The person who changes the key.</param>
    /// <param name="profileIds">The IDs of the profiles that are saved on the key.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The IDs of the profiles; empty when the editor may query them all.</returns>
    public static async Task<IReadOnlyList<string>> GetLockedProfileIdsAsync(
        IAuthorizationService authorizationService,
        IAIProfileManager profileManager,
        ClaimsPrincipal editor,
        IEnumerable<string> profileIds,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(authorizationService);
        ArgumentNullException.ThrowIfNull(profileManager);

        var user = editor ?? new ClaimsPrincipal(new ClaimsIdentity());
        var locked = new List<string>();

        foreach (var profileId in (profileIds ?? []).Where(id => !string.IsNullOrEmpty(id)).Distinct(StringComparer.Ordinal))
        {
            var profile = await profileManager.FindByIdAsync(profileId, cancellationToken);

            if (profile is not null && !await authorizationService.AuthorizeAsync(user, AIPermissions.QueryAnyAIProfile, profile))
            {
                locked.Add(profileId);
            }
        }

        return locked;
    }

    /// <summary>
    /// Gets the fields whose new value opens the profiles of a browser key to more people, or for longer, than now.
    /// </summary>
    /// <param name="key">The key as saved.</param>
    /// <param name="enabled">Whether it is to be enabled.</param>
    /// <param name="expiresUtc">When it is to expire, in UTC, or <see langword="null"/> for never.</param>
    /// <param name="allowedOrigins">The web sites it is to be used from.</param>
    /// <returns>The names of the fields of <see cref="AIApiKeyValues"/>.</returns>
    public static IReadOnlyList<string> GetWidenedFields(AIApiKey key, bool enabled, DateTime? expiresUtc, IEnumerable<string> allowedOrigins)
    {
        ArgumentNullException.ThrowIfNull(key);

        var fields = AIApiKeyRoleLock.GetWidenedFields(key, enabled, expiresUtc, scopes: null).ToList();

        if (Normalize(allowedOrigins).Except(Normalize(key.AllowedOrigins), StringComparer.OrdinalIgnoreCase).Any())
        {
            fields.Add(nameof(AIApiKeyValues.AllowedOrigins));
        }

        return fields;
    }

    // As the validator saves them.
    private static IEnumerable<string> Normalize(IEnumerable<string> origins)
        => (origins ?? [])
            .Where(origin => !string.IsNullOrWhiteSpace(origin))
            .Select(origin => origin.Trim().TrimEnd('/'));
}

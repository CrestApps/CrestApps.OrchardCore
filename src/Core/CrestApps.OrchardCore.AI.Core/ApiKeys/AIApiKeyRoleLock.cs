using System.Security.Claims;
using CrestApps.OrchardCore.AI.Core.ServiceIdentity;

namespace CrestApps.OrchardCore.AI.Core.ApiKeys;

/// <summary>
/// Keeps someone from giving a server key more reach when it acts as a role they may not choose. Such a key was set up by
/// someone with more access: whoever edits it may restrict it, but may not add an area, enable it again or make it last
/// longer, because its secret would then do what they may not do themselves.
/// </summary>
public static class AIApiKeyRoleLock
{
    /// <summary>
    /// Gets the roles of a key that the editor may not choose.
    /// </summary>
    /// <param name="roles">Decides which roles a person may choose.</param>
    /// <param name="editor">The person who changes the key.</param>
    /// <param name="keyRoles">The saved roles that stay on the key.</param>
    /// <returns>The names of the roles; empty when the editor may choose them all.</returns>
    public static async Task<IReadOnlyList<string>> GetLockedRolesAsync(AIServiceIdentityRoles roles, ClaimsPrincipal editor, IEnumerable<string> keyRoles)
    {
        ArgumentNullException.ThrowIfNull(roles);

        var locked = new List<string>();

        foreach (var role in (keyRoles ?? []).Where(role => !string.IsNullOrEmpty(role)).Distinct(StringComparer.OrdinalIgnoreCase))
        {
            if (!await roles.CanChooseAsync(editor, role))
            {
                locked.Add(role);
            }
        }

        return locked;
    }

    /// <summary>
    /// Gets the fields whose new value lets a key do more than it does now.
    /// </summary>
    /// <param name="key">The key as saved.</param>
    /// <param name="enabled">Whether it is to be enabled.</param>
    /// <param name="expiresUtc">When it is to expire, in UTC, or <see langword="null"/> for never.</param>
    /// <param name="scopes">The areas it is to call.</param>
    /// <returns>The names of the fields of <see cref="AIApiKeyValues"/>.</returns>
    public static IReadOnlyList<string> GetWidenedFields(AIApiKey key, bool enabled, DateTime? expiresUtc, IEnumerable<string> scopes)
    {
        ArgumentNullException.ThrowIfNull(key);

        var fields = new List<string>();

        if (enabled && !key.Enabled)
        {
            fields.Add(nameof(AIApiKeyValues.Enabled));
        }

        if (key.ExpiresUtc is { } current && (expiresUtc is not { } next || next > current))
        {
            fields.Add(nameof(AIApiKeyValues.ExpiresUtc));
        }

        if ((scopes ?? []).Except(key.Scopes ?? [], StringComparer.Ordinal).Any(scope => !string.IsNullOrEmpty(scope)))
        {
            fields.Add(nameof(AIApiKeyValues.Scopes));
        }

        return fields;
    }
}

using CrestApps.OrchardCore.TenantHierarchy.Models;

namespace CrestApps.OrchardCore.TenantHierarchy;

/// <summary>
/// Reads the name of an Orchard Core feature profile against the profiles that exist.
/// </summary>
public static class FeatureProfileNames
{
    /// <summary>
    /// Returns the profile someone means, by its identifier or its name, or <see langword="null"/> when there is no such profile
    /// or more than one. Orchard Core allows every feature for an identifier it can't find, and splits the setting at commas, so
    /// nothing but the exact identifier of a profile that exists may be written to the settings of a tenant.
    /// </summary>
    /// <param name="value">The identifier or name someone gave.</param>
    /// <param name="known">The profiles that exist.</param>
    public static TenantFeatureProfile Resolve(string value, IEnumerable<TenantFeatureProfile> known)
    {
        value = value?.Trim();

        if (string.IsNullOrEmpty(value) || known is null)
        {
            return null;
        }

        // A profile whose identifier Orchard Core would read differently than it is written can't be used at all.
        var usable = known
            .Where(profile => !string.IsNullOrEmpty(profile.Id) && !profile.Id.Contains(',') && string.Equals(profile.Id, profile.Id.Trim(), StringComparison.Ordinal))
            .ToArray();

        return usable.FirstOrDefault(profile => string.Equals(profile.Id, value, StringComparison.Ordinal))
            ?? FindOnly(usable, profile => profile.Id, value)
            ?? FindOnly(usable, profile => profile.Name, value);
    }

    private static TenantFeatureProfile FindOnly(TenantFeatureProfile[] profiles, Func<TenantFeatureProfile, string> getText, string value)
    {
        var matches = profiles.Where(profile => string.Equals(getText(profile), value, StringComparison.OrdinalIgnoreCase)).Take(2).ToArray();

        return matches.Length == 1 ? matches[0] : null;
    }
}

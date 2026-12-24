using CrestApps.OrchardCore.AI.Core.AccessChanges;

namespace CrestApps.OrchardCore.AI.Core.ApiKeys;

/// <summary>
/// The settings of an AI API key that decide what it may do, compared by <see cref="AIToolAccessChangeRecorder"/>.
/// </summary>
public static class AIApiKeyAccessSettings
{
    /// <summary>
    /// The type of record, as recorded.
    /// </summary>
    public const string ResourceType = nameof(AIApiKey);

    /// <summary>
    /// Gets a key's settings by name.
    /// </summary>
    /// <param name="key">The key.</param>
    /// <returns>The settings.</returns>
    public static IReadOnlyDictionary<string, AIToolAccessSnapshot> Get(AIApiKey key)
    {
        ArgumentNullException.ThrowIfNull(key);

        var settings = new Dictionary<string, AIToolAccessSnapshot>(StringComparer.Ordinal);

        AIToolAccessSnapshots.Add(settings, "kind", AIToolAccessSnapshots.ForValue(key.Kind.ToString(), (_, _) => false));
        AIToolAccessSnapshots.Add(settings, "enabled", AIToolAccessSnapshots.ForValue(key.Enabled ? "true" : "false", (_, after) => after == AIToolAccessChangeRecorder.ToJson("true")));
        AIToolAccessSnapshots.Add(settings, "expires", AIToolAccessSnapshots.ForExpiry(key.ExpiresUtc));
        AIToolAccessSnapshots.Add(settings, "roles", AIToolAccessSnapshots.ForEntries(Sorted(key.Roles)));
        AIToolAccessSnapshots.Add(settings, "scopes", AIToolAccessSnapshots.ForEntries(Sorted(key.Scopes)));
        AIToolAccessSnapshots.Add(settings, "origins", AIToolAccessSnapshots.ForEntries(Sorted(key.AllowedOrigins)));
        AIToolAccessSnapshots.Add(settings, "profiles", AIToolAccessSnapshots.ForEntries(Sorted(key.AllowedProfileIds)));

        return settings;
    }

    private static List<string> Sorted(IEnumerable<string> values)
        => values?.Where(value => !string.IsNullOrEmpty(value)).Order(StringComparer.Ordinal).ToList() ?? [];
}

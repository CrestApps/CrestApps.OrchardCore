using OrchardCore.Localization;

namespace CrestApps.OrchardCore.Rates.Services;

/// <summary>
/// The scope kinds rate cards can have, by kind (<c>AddRateScope</c>), and the order the resolver walks them in.
/// </summary>
public sealed class RateScopeOptions
{
    /// <summary>
    /// Gets the scope kinds and their names.
    /// </summary>
    public IDictionary<string, LocalizationSource> Scopes { get; } = new Dictionary<string, LocalizationSource>(StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// Gets the walk order of each scope kind: lower is more specific and is walked first. The default card comes after
    /// every scope.
    /// </summary>
    public IDictionary<string, int> Orders { get; } = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// Gets the registered scope kinds in the order the resolver walks them, the most specific first (then by name).
    /// </summary>
    /// <returns>The scope kinds, without the default.</returns>
    public IReadOnlyList<string> GetWalk()
        => [.. Scopes.Keys
            .Where(kind => !string.Equals(kind, RatesConstants.ScopeKinds.Default, StringComparison.OrdinalIgnoreCase))
            .OrderBy(kind => Orders.TryGetValue(kind, out var order) ? order : RateScopeOrders.Default)
            .ThenBy(kind => kind, StringComparer.OrdinalIgnoreCase)];
}

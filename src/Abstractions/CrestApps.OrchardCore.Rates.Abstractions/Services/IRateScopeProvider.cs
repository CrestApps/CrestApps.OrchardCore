using CrestApps.OrchardCore.Records;
using OrchardCore.Localization;

namespace CrestApps.OrchardCore.Rates.Services;

/// <summary>
/// Finds and names the records of a rate card scope, for the card editor and lists. Rates provides the party scope; a
/// module that owns agreements or projects registers its scope with <c>AddRateScope</c> and a provider for it.
/// </summary>
public interface IRateScopeProvider
{
    /// <summary>
    /// Gets the scope kind the provider serves, such as <see cref="RatesConstants.ScopeKinds.Party"/>.
    /// </summary>
    string ScopeKind { get; }

    /// <summary>
    /// Searches the records a card of the scope can apply to.
    /// </summary>
    /// <param name="text">What the person typed, or <see langword="null"/> for the first records.</param>
    /// <param name="count">The most records to return.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The records with their names.</returns>
    Task<IReadOnlyList<RateScopeChoice>> SearchAsync(string text, int count, CancellationToken cancellationToken = default);

    /// <summary>
    /// Gets the name of a record of the scope.
    /// </summary>
    /// <param name="scope">The record.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The name, or <see langword="null"/> when the record isn't found.</returns>
    Task<string> GetDisplayTextAsync(RecordRef scope, CancellationToken cancellationToken = default);
}

/// <summary>
/// A record a rate card can apply to.
/// </summary>
/// <param name="Scope">The record.</param>
/// <param name="DisplayText">Its name.</param>
public sealed record RateScopeChoice(RecordRef Scope, string DisplayText);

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

/// <summary>
/// The walk orders of the scopes Rates and the modules that own agreements and projects register; a module's own scope
/// picks a number between them.
/// </summary>
public static class RateScopeOrders
{
    /// <summary>A project: the most specific.</summary>
    public const int Project = 100;

    /// <summary>An agreement.</summary>
    public const int Agreement = 200;

    /// <summary>A party, such as an account.</summary>
    public const int Party = 300;

    /// <summary>A scope registered without an order: after the party, before the default card.</summary>
    public const int Default = 500;
}

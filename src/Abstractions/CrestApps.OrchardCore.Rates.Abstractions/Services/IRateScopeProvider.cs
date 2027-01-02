using CrestApps.OrchardCore.Records;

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

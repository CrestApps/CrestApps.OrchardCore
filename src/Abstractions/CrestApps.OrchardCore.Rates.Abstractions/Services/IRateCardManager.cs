using CrestApps.Core.Services;
using CrestApps.OrchardCore.Rates.Models;
using CrestApps.OrchardCore.Records;

namespace CrestApps.OrchardCore.Rates.Services;

/// <summary>
/// Manages rate cards: saving runs the rate card handlers, which check the scope, the dates and the lines, and keep
/// active cards of one scope and currency from overlapping.
/// </summary>
public interface IRateCardManager : ICatalogManager<RateCard>
{
    /// <summary>
    /// Makes a draft card active, after checking it overlaps no active card of its scope and currency.
    /// </summary>
    /// <param name="card">The card.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>Why the card can't be activated, empty when it was.</returns>
    Task<IReadOnlyList<string>> ActivateAsync(RateCard card, CancellationToken cancellationToken = default);

    /// <summary>
    /// Retires an active card: it prices nothing from then on.
    /// </summary>
    /// <param name="card">The card.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>Why the card can't be retired, empty when it was.</returns>
    Task<IReadOnlyList<string>> RetireAsync(RateCard card, CancellationToken cancellationToken = default);

    /// <summary>
    /// Creates a draft copy of a card, with its scope, currency, dates and lines.
    /// </summary>
    /// <param name="card">The card to copy.</param>
    /// <param name="name">The copy's name; empty keeps the card's.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The saved copy.</returns>
    Task<RateCard> CopyAsync(RateCard card, string name, CancellationToken cancellationToken = default);

    /// <summary>
    /// Gets what uses a card (<see cref="IRateUsage"/>).
    /// </summary>
    /// <param name="card">The card.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>What uses the card, empty when nothing does.</returns>
    Task<IReadOnlyList<string>> GetUsagesAsync(RateCard card, CancellationToken cancellationToken = default);

    /// <summary>
    /// Deletes a card that is not active and that nothing uses.
    /// </summary>
    /// <param name="card">The card.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>Why the card was kept, empty when it was deleted.</returns>
    Task<IReadOnlyList<string>> TryDeleteAsync(RateCard card, CancellationToken cancellationToken = default);

    /// <summary>
    /// Lists the cards of some scopes that are active on a day, whatever their currency.
    /// </summary>
    /// <param name="scopes">The scopes: a kind and its record, an empty record for the default scope.</param>
    /// <param name="date">The work's local date.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The cards.</returns>
    Task<IReadOnlyList<RateCard>> ListInForceAsync(IEnumerable<(string ScopeKind, RecordRef Scope)> scopes, DateOnly date, CancellationToken cancellationToken = default);

    /// <summary>
    /// Lists the cards of a scope, newest first, whatever their status.
    /// </summary>
    /// <param name="scopeKind">The kind of scope.</param>
    /// <param name="scope">The record of the scope.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The cards.</returns>
    Task<IReadOnlyList<RateCard>> ListByScopeAsync(string scopeKind, RecordRef scope, CancellationToken cancellationToken = default);
}

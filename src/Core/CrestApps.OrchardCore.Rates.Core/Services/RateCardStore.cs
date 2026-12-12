using CrestApps.OrchardCore.Rates.Core.Indexes;
using CrestApps.OrchardCore.Rates.Models;
using CrestApps.OrchardCore.Records;
using CrestApps.OrchardCore.YesSql.Core.Services;
using YesSql;
using YesSql.Services;

namespace CrestApps.OrchardCore.Rates.Core.Services;

/// <summary>
/// Keeps rate cards in the Rates collection.
/// </summary>
public sealed class RateCardStore : DocumentCatalog<RateCard, RateCardIndex>
{
    private static readonly string _active = nameof(RateCardStatus.Active);

    /// <summary>
    /// Initializes a new instance of the <see cref="RateCardStore"/> class.
    /// </summary>
    /// <param name="session">The session.</param>
    public RateCardStore(ISession session)
        : base(session)
    {
        CollectionName = RatesConstants.CollectionName;
    }

    /// <summary>
    /// Lists the active cards of some scopes in force on a day.
    /// </summary>
    /// <param name="scopeKeys">The scope keys (<see cref="RateCardScopes.Key"/>).</param>
    /// <param name="date">The day.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The cards.</returns>
    public async Task<IReadOnlyList<RateCard>> ListInForceAsync(IReadOnlyCollection<string> scopeKeys, DateOnly date, CancellationToken cancellationToken = default)
    {
        if (scopeKeys.Count == 0)
        {
            return [];
        }

        var day = date.ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc);
        var cards = await Session.Query<RateCard, RateCardIndex>(
                index => index.Status == _active
                    && index.ScopeKey.IsIn(scopeKeys)
                    && index.EffectiveFrom <= day
                    && (index.EffectiveTo == null || index.EffectiveTo >= day),
                collection: CollectionName)
            .ListAsync(cancellationToken);

        return await LoadedAsync(cards);
    }

    /// <summary>
    /// Lists the cards of a scope, whatever their status.
    /// </summary>
    /// <param name="scopeKey">The scope key.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The cards, the latest start first.</returns>
    public async Task<IReadOnlyList<RateCard>> ListByScopeAsync(string scopeKey, CancellationToken cancellationToken = default)
    {
        var cards = await Session.Query<RateCard, RateCardIndex>(index => index.ScopeKey == scopeKey, collection: CollectionName)
            .OrderByDescending(index => index.EffectiveFrom)
            .ListAsync(cancellationToken);

        return await LoadedAsync(cards);
    }

    /// <summary>
    /// Lists the cards with a line for a work role, whatever their status.
    /// </summary>
    /// <param name="workRoleId">The work role.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The cards.</returns>
    public async Task<IReadOnlyList<RateCard>> ListUsingWorkRoleAsync(string workRoleId, CancellationToken cancellationToken = default)
    {
        const int pageSize = 200;
        var matching = new List<RateCard>();

        for (var page = 0; ; page++)
        {
            var cards = (await Session.Query<RateCard, RateCardIndex>(collection: CollectionName)
                .OrderBy(index => index.Id)
                .Skip(page * pageSize)
                .Take(pageSize)
                .ListAsync(cancellationToken)).ToList();

            matching.AddRange(cards.Where(card => card.Lines?.Any(line => string.Equals(line.WorkRoleId, workRoleId, StringComparison.Ordinal)) == true));

            if (cards.Count < pageSize)
            {
                break;
            }
        }

        return await LoadedAsync(matching);
    }

    /// <summary>
    /// Finds the active cards of a scope and currency other than one, whose dates overlap a period.
    /// </summary>
    /// <param name="card">The card being checked.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The cards it would overlap.</returns>
    public async Task<IReadOnlyList<RateCard>> ListOverlappingAsync(RateCard card, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(card);

        var key = RateCardScopes.Key(card.ScopeKind, card.Scope);
        var from = card.EffectiveFrom.ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc);
        var to = (card.EffectiveTo ?? DateOnly.MaxValue).ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc);
        var id = card.ItemId ?? string.Empty;
        var currency = card.Currency;

        var cards = await Session.Query<RateCard, RateCardIndex>(
                index => index.Status == _active
                    && index.ScopeKey == key
                    && index.Currency == currency
                    && index.ItemId != id
                    && index.EffectiveFrom <= to
                    && (index.EffectiveTo == null || index.EffectiveTo >= from),
                collection: CollectionName)
            .ListAsync(cancellationToken);

        return await LoadedAsync(cards);
    }
}

/// <summary>
/// The one-value form of a card's scope, kept in the index.
/// </summary>
public static class RateCardScopes
{
    /// <summary>
    /// Gets the key of a scope: its kind and record, such as <c>Party:Account:4k...</c>, or <c>Default:</c>.
    /// </summary>
    /// <param name="scopeKind">The scope kind.</param>
    /// <param name="scope">The record of the scope.</param>
    /// <returns>The key.</returns>
    public static string Key(string scopeKind, RecordRef scope)
    {
        var kind = string.IsNullOrEmpty(scopeKind) ? RatesConstants.ScopeKinds.Default : scopeKind;

        if (string.Equals(kind, RatesConstants.ScopeKinds.Default, StringComparison.OrdinalIgnoreCase))
        {
            return RatesConstants.ScopeKinds.Default + ":";
        }

        return scope.IsEmpty ? kind + ":" : $"{kind}:{scope.Kind}:{scope.Id}";
    }
}

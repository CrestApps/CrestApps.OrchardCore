using CrestApps.OrchardCore.Currencies;
using CrestApps.OrchardCore.Rates.Models;
using CrestApps.OrchardCore.Rates.Services;
using CrestApps.OrchardCore.Records;

namespace CrestApps.OrchardCore.Rates.Core.Services;

/// <summary>
/// Finds the bill rate of a piece of work among rate cards, by the rules of plan M05 (rules 1 to 6):
/// <list type="number">
/// <item>The entry's own rate beats every card; a stage that isn't billed bills zero, even then.</item>
/// <item>The scopes are walked in their registered order (project, agreement, party, then any scope a module added with
/// <c>AddRateScope</c>), then default; each is represented by its one card in force on the work date (the requested currency's, else the one whose currency sorts first; with none requested, the first preferred currency's). The first card that prices the work
/// decides: a card that prices nothing is skipped.</item>
/// <item>In that card: the role and stage line, a stage multiplier, the role line, a stage line, the default rate.</item>
/// <item>A multiplier scales the role's rate: the role line, else the default rate, of the deciding card or the first
/// card below it that has one. Multipliers never stack.</item>
/// <item>The amount is converted to the requested currency at the rate of the work date and rounded once.</item>
/// </list>
/// It reads no store: the caller passes the candidate cards (it filters them again) and the exchange rates.
/// </summary>
public static class RateCalculator
{
    /// <summary>
    /// Looks up what one unit of a currency was worth in another on a day, or <see langword="null"/> when unknown.
    /// </summary>
    /// <param name="from">The currency of the amount.</param>
    /// <param name="to">The currency wanted.</param>
    /// <param name="date">The work date.</param>
    /// <returns>The rate.</returns>
    public delegate ValueTask<decimal?> ExchangeRateLookup(string from, string to, DateOnly date);

    /// <summary>
    /// Calculates the bill rate.
    /// </summary>
    /// <param name="request">The work. Its <see cref="RateRequest.Date"/> must be set.</param>
    /// <param name="billable">Whether the stage is billed.</param>
    /// <param name="cards">The candidate cards, whatever their status, scope or dates.</param>
    /// <param name="exchange">The exchange rates.</param>
    /// <param name="scopeKinds">The scope kinds to walk, most specific first (<see cref="RateScopeOptions.GetWalk"/>);
    /// <see langword="null"/> for project, agreement and party.</param>
    /// <returns>The result, without cost.</returns>
    public static async ValueTask<RateResolution> CalculateAsync(RateRequest request, bool billable, IEnumerable<RateCard> cards, ExchangeRateLookup exchange, IReadOnlyList<string> scopeKinds = null)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(cards);
        ArgumentNullException.ThrowIfNull(exchange);

        var date = request.Date ?? throw new ArgumentException("The work date is required.", nameof(request));
        var requested = string.IsNullOrWhiteSpace(request.Currency) ? null : request.Currency.Trim().ToUpperInvariant();
        var result = new RateResolution { WorkDate = date, Billable = billable };

        if (request.EntryOverride is { } entry)
        {
            result.SourceKind = RatesConstants.SourceKinds.Override;
            var overrideCurrency = entry.Currency?.Trim().ToUpperInvariant();

            if (!billable)
            {
                return Zero(result, requested ?? overrideCurrency);
            }

            return await ConvertAsync(result, entry.Amount, overrideCurrency, requested ?? overrideCurrency, date, exchange);
        }

        var inForce = cards.Where(card => card is not null && card.IsInForceOn(date)).ToList();
        var walk = Walk(request, scopeKinds);

        for (var index = 0; index < walk.Count; index++)
        {
            var pick = Pick(inForce, walk[index], requested, request.PreferredCurrencies);

            if (pick.Error is not null)
            {
                return Fail(result, pick.Error);
            }

            if (pick.Card is not { } card || Match(card, request.WorkRoleId, request.TimeStageId) is not { } match)
            {
                continue;
            }

            result.SourceKind = RatesConstants.SourceKinds.RateCard;
            result.SourceCardId = card.ItemId;

            decimal amount;
            string currency;

            if (match.Kind == RateLineKind.Multiplier)
            {
                result.Multiplier = match.Value;
                var found = false;
                amount = 0;
                currency = card.Currency;

                for (var below = index; below < walk.Count; below++)
                {
                    var basePick = below == index ? pick : Pick(inForce, walk[below], requested, request.PreferredCurrencies);

                    if (basePick.Error is not null)
                    {
                        return billable ? Fail(result, basePick.Error) : Zero(result, requested ?? card.Currency);
                    }

                    if (basePick.Card is { } baseCard && RoleRate(baseCard, request.WorkRoleId) is { } roleRate)
                    {
                        result.BaseCardId = baseCard.ItemId;
                        amount = roleRate * match.Value;
                        currency = baseCard.Currency;
                        found = true;

                        break;
                    }
                }

                if (!billable)
                {
                    return Zero(result, requested ?? card.Currency);
                }

                if (!found)
                {
                    return Fail(result, RatesConstants.Errors.NoRate);
                }
            }
            else
            {
                if (!billable)
                {
                    return Zero(result, requested ?? card.Currency);
                }

                amount = match.Value;
                currency = card.Currency;
            }

            return await ConvertAsync(result, amount, currency, requested ?? currency, date, exchange);
        }

        if (!billable && requested is not null)
        {
            return Zero(result, requested);
        }

        return Fail(result, RatesConstants.Errors.NoRate);
    }

    /// <summary>
    /// The scope kinds walked when the caller names none: project, agreement, party.
    /// </summary>
    public static IReadOnlyList<string> DefaultScopeKinds { get; } =
    [
        RatesConstants.ScopeKinds.Project,
        RatesConstants.ScopeKinds.Agreement,
        RatesConstants.ScopeKinds.Party,
    ];

    /// <summary>
    /// Lists the scopes of a request in the order they are walked: each scope kind the request has a record of, most
    /// specific first, then the default.
    /// </summary>
    /// <param name="request">The request.</param>
    /// <param name="scopeKinds">The scope kinds in walk order (<see cref="RateScopeOptions.GetWalk"/>), or
    /// <see langword="null"/> for <see cref="DefaultScopeKinds"/>.</param>
    /// <returns>The scope keys (<see cref="RateCardScopes.Key"/>).</returns>
    public static IReadOnlyList<string> Walk(RateRequest request, IReadOnlyList<string> scopeKinds = null)
    {
        ArgumentNullException.ThrowIfNull(request);

        var walk = new List<string>();

        foreach (var kind in scopeKinds ?? DefaultScopeKinds)
        {
            if (request.ScopeOf(kind) is { IsEmpty: false } scope)
            {
                walk.Add(RateCardScopes.Key(kind, scope));
            }
        }

        walk.Add(RateCardScopes.Key(RatesConstants.ScopeKinds.Default, default));

        return walk;
    }

    private static (RateCard Card, string Error) Pick(List<RateCard> cards, string scopeKey, string requested, IEnumerable<string> preferred)
    {
        var ofScope = cards.Where(card => string.Equals(RateCardScopes.Key(card.ScopeKind, card.Scope), scopeKey, StringComparison.Ordinal)).ToList();

        if (ofScope.Count == 0)
        {
            return (null, null);
        }

        if (requested is not null)
        {
            var inRequested = ofScope.Where(card => string.Equals(card.Currency, requested, StringComparison.OrdinalIgnoreCase))
                .OrderBy(card => card.ItemId, StringComparer.Ordinal)
                .FirstOrDefault();

            return (inRequested ?? ofScope.OrderBy(card => card.Currency, StringComparer.Ordinal).ThenBy(card => card.ItemId, StringComparer.Ordinal).First(), null);
        }

        if (ofScope.Select(card => card.Currency).Distinct(StringComparer.OrdinalIgnoreCase).Skip(1).Any())
        {
            foreach (var currency in preferred.Where(currency => !string.IsNullOrWhiteSpace(currency)))
            {
                var inPreferred = ofScope.Where(card => string.Equals(card.Currency, currency.Trim(), StringComparison.OrdinalIgnoreCase))
                    .OrderBy(card => card.ItemId, StringComparer.Ordinal)
                    .FirstOrDefault();

                if (inPreferred is not null)
                {
                    return (inPreferred, null);
                }
            }

            return (null, RatesConstants.Errors.CurrencyRequired);
        }

        return (ofScope.OrderBy(card => card.ItemId, StringComparer.Ordinal).First(), null);
    }

    private static RateLine Match(RateCard card, string roleId, string stageId)
    {
        var lines = card.Lines ?? [];

        if (roleId is not null && stageId is not null
            && lines.FirstOrDefault(line => Same(line.WorkRoleId, roleId) && Same(line.TimeStageId, stageId)) is { } roleAndStage)
        {
            return roleAndStage;
        }

        if (stageId is not null
            && lines.FirstOrDefault(line => line.WorkRoleId is null && Same(line.TimeStageId, stageId) && line.Kind == RateLineKind.Multiplier) is { } stageMultiplier)
        {
            return stageMultiplier;
        }

        if (roleId is not null
            && lines.FirstOrDefault(line => Same(line.WorkRoleId, roleId) && line.TimeStageId is null && line.Kind == RateLineKind.Fixed) is { } roleOnly)
        {
            return roleOnly;
        }

        if (stageId is not null
            && lines.FirstOrDefault(line => line.WorkRoleId is null && Same(line.TimeStageId, stageId) && line.Kind == RateLineKind.Fixed) is { } stageOnly)
        {
            return stageOnly;
        }

        return card.DefaultRate is { } defaultRate
            ? new RateLine { Kind = RateLineKind.Fixed, Value = defaultRate }
            : null;
    }

    private static decimal? RoleRate(RateCard card, string roleId)
    {
        if (roleId is not null
            && (card.Lines ?? []).FirstOrDefault(line => Same(line.WorkRoleId, roleId) && line.TimeStageId is null && line.Kind == RateLineKind.Fixed) is { } roleLine)
        {
            return roleLine.Value;
        }

        return card.DefaultRate;
    }

    private static async ValueTask<RateResolution> ConvertAsync(RateResolution result, decimal amount, string currency, string target, DateOnly date, ExchangeRateLookup exchange)
    {
        if (!string.Equals(currency, target, StringComparison.OrdinalIgnoreCase))
        {
            if (await exchange(currency, target, date) is not { } rate)
            {
                return Fail(result, RatesConstants.Errors.NoExchangeRate);
            }

            result.Unconverted = new RateAmount(amount, currency);
            result.ExchangeRate = rate;
            amount *= rate;
        }

        result.BillRate = new RateAmount(CurrencyScale.Round(amount, target), target);

        return result;
    }

    private static RateResolution Zero(RateResolution result, string currency)
    {
        result.BillRate = new RateAmount(CurrencyScale.Round(0m, currency), currency);

        return result;
    }

    private static RateResolution Fail(RateResolution result, string error)
    {
        result.Error = error;
        result.BillRate = null;

        return result;
    }

    private static bool Same(string left, string right)
        => left is not null && string.Equals(left, right, StringComparison.Ordinal);
}

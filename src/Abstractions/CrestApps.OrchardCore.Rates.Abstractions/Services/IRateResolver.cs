using CrestApps.OrchardCore.Records;

namespace CrestApps.OrchardCore.Rates.Services;

/// <summary>
/// Finds the bill rate of an hour of work, and the cost of the person's hour: the entry's own rate, else the first
/// active card in force on the work date in the walk project, agreement, party, default that prices the work's role
/// and stage, converted to the requested currency on the work date.
/// </summary>
public interface IRateResolver
{
    /// <summary>
    /// Resolves the rates of a piece of work. The cost is in the result whatever the caller may see: strip it with
    /// <see cref="RateResolution.WithoutCost"/> before it reaches anyone without <c>ViewCostRates</c>.
    /// </summary>
    /// <param name="request">The work.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The rates, or why there is none.</returns>
    Task<RateResolution> ResolveAsync(RateRequest request, CancellationToken cancellationToken = default);
}

/// <summary>
/// A piece of work to price.
/// </summary>
public sealed class RateRequest
{
    /// <summary>
    /// Gets or sets the local date of the work. When empty, the local date of <see cref="WorkStartUtc"/> is used.
    /// </summary>
    public DateOnly? Date { get; set; }

    /// <summary>
    /// Gets or sets when the work started, used for its date when <see cref="Date"/> is empty.
    /// </summary>
    public DateTime? WorkStartUtc { get; set; }

    /// <summary>
    /// Gets or sets the time zone the work's date is counted in; empty for the site's.
    /// </summary>
    public string TimeZoneId { get; set; }

    /// <summary>
    /// Gets or sets the work role, or <see langword="null"/> for none.
    /// </summary>
    public string WorkRoleId { get; set; }

    /// <summary>
    /// Gets or sets the Time Tracker stage, or <see langword="null"/> for none.
    /// </summary>
    public string TimeStageId { get; set; }

    /// <summary>
    /// Gets or sets whether the stage is billed; empty to read it from the stage's categories (a stage is billed when it
    /// counts toward the Billable category, or when no Billable category exists).
    /// </summary>
    public bool? StageBillable { get; set; }

    /// <summary>
    /// Gets or sets the party the work is for, such as an account.
    /// </summary>
    public RecordRef Party { get; set; }

    /// <summary>
    /// Gets or sets the agreement the work is under.
    /// </summary>
    public RecordRef Agreement { get; set; }

    /// <summary>
    /// Gets or sets the project the work is for.
    /// </summary>
    public RecordRef Project { get; set; }

    /// <summary>
    /// Gets the records of the other scopes the work is in, by scope kind, for a scope a module registered with
    /// <c>AddRateScope</c>; the project, agreement and party have their own properties.
    /// </summary>
    public IDictionary<string, RecordRef> Scopes { get; } = new Dictionary<string, RecordRef>(StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// Gets the record of a scope kind the work is in.
    /// </summary>
    /// <param name="scopeKind">The scope kind.</param>
    /// <returns>The record, or an empty reference.</returns>
    public RecordRef ScopeOf(string scopeKind)
        => scopeKind switch
        {
            _ when string.Equals(scopeKind, RatesConstants.ScopeKinds.Project, StringComparison.OrdinalIgnoreCase) => Project,
            _ when string.Equals(scopeKind, RatesConstants.ScopeKinds.Agreement, StringComparison.OrdinalIgnoreCase) => Agreement,
            _ when string.Equals(scopeKind, RatesConstants.ScopeKinds.Party, StringComparison.OrdinalIgnoreCase) => Party,
            _ => scopeKind is not null && Scopes.TryGetValue(scopeKind, out var scope) ? scope : default,
        };

    /// <summary>
    /// Gets or sets the currency to answer in; empty for the deciding card's.
    /// </summary>
    public string Currency { get; set; }

    /// <summary>
    /// Gets the currencies that decide between the cards of one scope when no <see cref="Currency"/> is asked for and the
    /// scope has cards in several, the first that has a card wins. The rate isn't converted to them, so a customer's own
    /// card still answers in its currency.
    /// </summary>
    public IList<string> PreferredCurrencies { get; } = [];

    /// <summary>
    /// Gets or sets a rate typed on the entry, which beats every card.
    /// </summary>
    public RateAmount EntryOverride { get; set; }

    /// <summary>
    /// Gets or sets the staff member whose cost of an hour is looked up, or <see langword="null"/> for no cost.
    /// </summary>
    public string StaffMemberId { get; set; }
}

/// <summary>
/// An amount in a currency.
/// </summary>
/// <param name="Amount">The amount.</param>
/// <param name="Currency">The three-letter currency code.</param>
public sealed record RateAmount(decimal Amount, string Currency);

/// <summary>
/// The rates of a piece of work, or why there is none.
/// </summary>
public sealed class RateResolution
{
    /// <summary>
    /// Gets or sets why no rate was found: one of <see cref="RatesConstants.Errors"/>, or <see langword="null"/>.
    /// </summary>
    public string Error { get; set; }

    /// <summary>
    /// Gets whether a bill rate was found.
    /// </summary>
    public bool Succeeded => Error is null;

    /// <summary>
    /// Gets or sets the local date the work was priced on.
    /// </summary>
    public DateOnly WorkDate { get; set; }

    /// <summary>
    /// Gets or sets whether the stage is billed. A stage that isn't bills zero.
    /// </summary>
    public bool Billable { get; set; } = true;

    /// <summary>
    /// Gets or sets the bill rate of an hour, rounded once to the currency's precision.
    /// </summary>
    public RateAmount BillRate { get; set; }

    /// <summary>
    /// Gets or sets what decided the rate: one of <see cref="RatesConstants.SourceKinds"/>.
    /// </summary>
    public string SourceKind { get; set; } = RatesConstants.SourceKinds.None;

    /// <summary>
    /// Gets or sets the card whose line or default rate decided, or <see langword="null"/>.
    /// </summary>
    public string SourceCardId { get; set; }

    /// <summary>
    /// Gets or sets the card a multiplier's role rate came from, when a multiplier decided.
    /// </summary>
    public string BaseCardId { get; set; }

    /// <summary>
    /// Gets or sets the multiplier applied, when one decided.
    /// </summary>
    public decimal? Multiplier { get; set; }

    /// <summary>
    /// Gets or sets the rate before conversion, in the card's or override's currency, when it was converted.
    /// </summary>
    public RateAmount Unconverted { get; set; }

    /// <summary>
    /// Gets or sets the exchange rate used, when the rate was converted.
    /// </summary>
    public decimal? ExchangeRate { get; set; }

    /// <summary>
    /// Gets or sets the cost of the person's hour, in the bill rate's currency when it could be converted, else in the
    /// pay's own. Only for callers with <c>ViewCostRates</c>.
    /// </summary>
    public RateAmount CostRate { get; set; }

    /// <summary>
    /// Returns the result without the cost, for callers without <c>ViewCostRates</c>.
    /// </summary>
    /// <returns>A copy without <see cref="CostRate"/>.</returns>
    public RateResolution WithoutCost()
    {
        var copy = (RateResolution)MemberwiseClone();

        copy.CostRate = null;

        return copy;
    }
}

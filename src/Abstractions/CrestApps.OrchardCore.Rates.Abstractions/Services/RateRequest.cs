using CrestApps.OrchardCore.Records;

namespace CrestApps.OrchardCore.Rates.Services;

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

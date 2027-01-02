using CrestApps.Core.Models;
using CrestApps.OrchardCore.Models;
using CrestApps.OrchardCore.Records;

namespace CrestApps.OrchardCore.Rates.Models;

/// <summary>
/// The rates of a scope (everyone, a party, an agreement or a project) in one currency for a period: lines keyed by
/// work role and Time Tracker stage, and a default rate for the work no line prices. A card goes from
/// <see cref="RateCardStatus.Draft"/> to <see cref="RateCardStatus.Active"/> to <see cref="RateCardStatus.Retired"/>;
/// active cards of one scope and currency never overlap in dates.
/// </summary>
public sealed class RateCard : CatalogItem, IAuditedModel
{
    /// <summary>
    /// Gets or sets the name shown to people, such as "Standard rates 2027".
    /// </summary>
    public string Name { get; set; }

    /// <summary>
    /// Gets or sets notes about the card.
    /// </summary>
    public string Description { get; set; }

    /// <summary>
    /// Gets or sets the three-letter currency code every amount of the card is in.
    /// </summary>
    public string Currency { get; set; }

    /// <summary>
    /// Gets or sets the kind of scope the card applies to, one of <see cref="RatesConstants.ScopeKinds"/> or a kind a
    /// module registers with <c>AddRateScope</c>.
    /// </summary>
    public string ScopeKind { get; set; } = RatesConstants.ScopeKinds.Default;

    /// <summary>
    /// Gets or sets the record of the scope: empty for the default card; for a party scope, the party (such as
    /// <c>Account:4k...</c>); for an agreement or a project scope, that record.
    /// </summary>
    public RecordRef Scope { get; set; }

    /// <summary>
    /// Gets or sets the first day the card is in force, in the work's local date.
    /// </summary>
    public DateOnly EffectiveFrom { get; set; }

    /// <summary>
    /// Gets or sets the last day the card is in force, or <see langword="null"/> while it runs until retired.
    /// </summary>
    public DateOnly? EffectiveTo { get; set; }

    /// <summary>
    /// Gets or sets the hourly rate of work no line prices, or <see langword="null"/> for none.
    /// </summary>
    public decimal? DefaultRate { get; set; }

    /// <summary>
    /// Gets or sets where the card stands.
    /// </summary>
    public RateCardStatus Status { get; set; }

    /// <summary>
    /// Gets or sets the lines: at most one per work role and stage.
    /// </summary>
    public IList<RateLine> Lines { get; set; } = [];

    /// <inheritdoc/>
    public DateTime CreatedUtc { get; set; }

    /// <inheritdoc/>
    public DateTime? ModifiedUtc { get; set; }

    /// <inheritdoc/>
    public string OwnerId { get; set; }

    /// <inheritdoc/>
    public string Author { get; set; }

    /// <summary>
    /// Gets whether the card is in force on a day: active, and the day within its dates.
    /// </summary>
    /// <param name="date">The work's local date.</param>
    /// <returns>Whether it applies.</returns>
    public bool IsInForceOn(DateOnly date)
        => Status == RateCardStatus.Active && EffectiveFrom <= date && (EffectiveTo is null || date <= EffectiveTo);
}

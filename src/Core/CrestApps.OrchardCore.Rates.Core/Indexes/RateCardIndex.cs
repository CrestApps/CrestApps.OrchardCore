using CrestApps.Core.Data.YesSql;
using CrestApps.Core.Data.YesSql.Indexes;
using CrestApps.OrchardCore.Rates.Core.Services;
using CrestApps.OrchardCore.Rates.Models;
using YesSql.Indexes;

namespace CrestApps.OrchardCore.Rates.Core.Indexes;

/// <summary>
/// Maps a rate card to its scope, currency, dates and status, for the resolver, the overlap rule and the list.
/// </summary>
public sealed class RateCardIndex : CatalogItemIndex, INameAwareIndex
{
    /// <summary>
    /// Gets or sets the name.
    /// </summary>
    public string Name { get; set; }

    /// <summary>
    /// Gets or sets the scope kind.
    /// </summary>
    public string ScopeKind { get; set; }

    /// <summary>
    /// Gets or sets the scope kind and record in one value (<see cref="RateCardScopes.Key"/>), such as
    /// <c>Party:Account:4k...</c> or <c>Default:</c>.
    /// </summary>
    public string ScopeKey { get; set; }

    /// <summary>
    /// Gets or sets the currency.
    /// </summary>
    public string Currency { get; set; }

    /// <summary>
    /// Gets or sets the first day, at midnight UTC.
    /// </summary>
    public DateTime EffectiveFrom { get; set; }

    /// <summary>
    /// Gets or sets the last day, at midnight UTC, or <see langword="null"/> when open.
    /// </summary>
    public DateTime? EffectiveTo { get; set; }

    /// <summary>
    /// Gets or sets the status.
    /// </summary>
    public string Status { get; set; }
}

/// <summary>
/// Maps <see cref="RateCard"/> to <see cref="RateCardIndex"/>.
/// </summary>
public sealed class RateCardIndexProvider : IndexProvider<RateCard>
{
    /// <summary>
    /// Initializes a new instance of the <see cref="RateCardIndexProvider"/> class.
    /// </summary>
    public RateCardIndexProvider()
    {
        CollectionName = RatesConstants.CollectionName;
    }

    /// <inheritdoc/>
    public override void Describe(DescribeContext<RateCard> context)
        => context.For<RateCardIndex>()
            .ExclusiveToDocumentType()
            .SingleRecordPerDocument()
            .Map(card => new RateCardIndex
            {
                ItemId = card.ItemId,
                Name = card.Name?.Length > 255 ? card.Name[..255] : card.Name,
                ScopeKind = card.ScopeKind,
                ScopeKey = RateCardScopes.Key(card.ScopeKind, card.Scope),
                Currency = card.Currency,
                EffectiveFrom = card.EffectiveFrom.ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc),
                EffectiveTo = card.EffectiveTo?.ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc),
                Status = card.Status.ToString(),
            });
}

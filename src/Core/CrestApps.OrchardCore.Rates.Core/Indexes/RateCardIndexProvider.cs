using CrestApps.OrchardCore.Rates.Core.Services;
using CrestApps.OrchardCore.Rates.Models;
using YesSql.Indexes;

namespace CrestApps.OrchardCore.Rates.Core.Indexes;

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

using CrestApps.OrchardCore.Rates.Services;
using CrestApps.OrchardCore.Records;
using Microsoft.Extensions.Localization;

namespace CrestApps.OrchardCore.Rates.Core.Services;

/// <summary>
/// Tells which rate cards price a work role, so a role on a card isn't deleted.
/// </summary>
internal sealed class RateCardWorkRoleUsage : IRateUsage
{
    private readonly RateCardStore _store;

    internal readonly IStringLocalizer S;

    public RateCardWorkRoleUsage(RateCardStore store, IStringLocalizer<RateCardWorkRoleUsage> stringLocalizer)
    {
        _store = store;
        S = stringLocalizer;
    }

    public async Task<IReadOnlyList<string>> GetUsagesAsync(RecordRef record, CancellationToken cancellationToken = default)
    {
        if (!string.Equals(record.Kind, RatesConstants.RecordKinds.WorkRole, StringComparison.Ordinal) || string.IsNullOrEmpty(record.Id))
        {
            return [];
        }

        var cards = await _store.ListUsingWorkRoleAsync(record.Id, cancellationToken);

        return cards.Select(card => S["the rate card {0}", card.Name].Value).ToList();
    }
}

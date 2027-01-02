using CrestApps.OrchardCore.Expenses.Core.Indexes;
using CrestApps.OrchardCore.Expenses.Models;
using CrestApps.OrchardCore.YesSql.Core.Services;
using YesSql;

namespace CrestApps.OrchardCore.Expenses.Core.Services;

/// <summary>
/// Keeps mileage rates in the Expenses collection.
/// </summary>
public sealed class MileageRateStore : DocumentCatalog<MileageRate, MileageRateIndex>
{
    /// <summary>
    /// Initializes a new instance of the <see cref="MileageRateStore"/> class.
    /// </summary>
    /// <param name="session">The session.</param>
    public MileageRateStore(ISession session)
        : base(session)
    {
        CollectionName = ExpensesConstants.CollectionName;
    }

    /// <summary>
    /// Finds the rate in effect on a day: the latest one that starts on or before it.
    /// </summary>
    /// <param name="date">The day.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The rate, or <see langword="null"/>.</returns>
    public async Task<MileageRate> FindEffectiveAsync(DateOnly date, CancellationToken cancellationToken = default)
    {
        var day = date.ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc);
        var rate = await Session.Query<MileageRate, MileageRateIndex>(index => index.EffectiveFrom <= day, collection: CollectionName)
            .OrderByDescending(index => index.EffectiveFrom)
            .FirstOrDefaultAsync(cancellationToken);

        return rate is null ? null : await LoadedAsync(rate);
    }
}

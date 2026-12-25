using CrestApps.OrchardCore.Records;

namespace CrestApps.OrchardCore.Rates.Services;

/// <summary>
/// Tells what uses a work role or a rate card, so one in use isn't deleted. Rates registers its own (cards that price
/// a role, staff members whose default it is); a module that keeps a role or a card on its records registers one with
/// <c>AddRateUsage</c>.
/// </summary>
public interface IRateUsage
{
    /// <summary>
    /// Gets what uses a record, as short descriptions shown to the person deleting it, such as "2 rate cards".
    /// </summary>
    /// <param name="record">The record: its kind is one of <see cref="RatesConstants.RecordKinds"/>.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The usages, empty when nothing uses it.</returns>
    Task<IReadOnlyList<string>> GetUsagesAsync(RecordRef record, CancellationToken cancellationToken = default);
}

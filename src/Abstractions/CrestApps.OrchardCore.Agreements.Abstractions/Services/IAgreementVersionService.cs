using CrestApps.OrchardCore.Agreements.Models;

namespace CrestApps.OrchardCore.Agreements.Services;

/// <summary>
/// Follows an agreement through its renewals. A record, such as a ticket or a work order, keeps the agreement it was
/// given; once that agreement was renewed, work done after its end is done under the renewal.
/// </summary>
public interface IAgreementVersionService
{
    /// <summary>
    /// Finds the version of an agreement that work at a time counts against: the agreement itself, or, for a day after
    /// its end, the renewal that runs then.
    /// </summary>
    /// <param name="agreementId">The agreement a record names.</param>
    /// <param name="utc">When the work was done, in UTC.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>The version, or <see langword="null"/> when the agreement doesn't exist.</returns>
    Task<Agreement> FindVersionAtAsync(string agreementId, DateTime utc, CancellationToken cancellationToken = default);

    /// <summary>
    /// Lists the ids a usage provider reads for an agreement in a range: its own, and those of the versions it renewed,
    /// whose records from its first day on are done under it.
    /// </summary>
    /// <param name="agreement">The agreement.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>The ids, the agreement's own first.</returns>
    Task<IReadOnlyList<string>> ListIdsAsync(Agreement agreement, CancellationToken cancellationToken = default);
}

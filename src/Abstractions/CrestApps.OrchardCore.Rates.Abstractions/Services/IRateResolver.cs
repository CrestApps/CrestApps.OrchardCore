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

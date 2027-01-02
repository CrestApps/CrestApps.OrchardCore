namespace CrestApps.OrchardCore.TimeTracker.Services;

/// <summary>
/// Gives the work a person did, such as the ticket replies they wrote, the calls they took or the visits on their
/// calendar, so their day's time can be suggested from it. A source returns that person's own activity only.
/// </summary>
public interface ITimeActivitySource
{
    /// <summary>
    /// Lists a person's activity that started in a period.
    /// </summary>
    /// <param name="userId">The person.</param>
    /// <param name="fromUtc">The start of the period, in UTC.</param>
    /// <param name="toUtc">The end of the period, in UTC (excluded).</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>The activity.</returns>
    Task<IReadOnlyList<TimeActivity>> ListAsync(string userId, DateTime fromUtc, DateTime toUtc, CancellationToken cancellationToken = default);
}

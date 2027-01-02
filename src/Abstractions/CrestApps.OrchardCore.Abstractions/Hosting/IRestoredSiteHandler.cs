namespace CrestApps.OrchardCore.Hosting;

/// <summary>
/// Catches up with what happened outside a site since the moment it was restored to, such as payments a gateway took.
/// It runs after a person agreed that the site works by itself again and before it does.
/// </summary>
public interface IRestoredSiteHandler
{
    /// <summary>
    /// Catches up. When it throws, the site's automatic work stays on hold, and a person can try again. So it can run more
    /// than once for the same moment.
    /// </summary>
    /// <param name="restorePointUtc">The UTC moment the site's data shows.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    /// <returns>A task that ends when it caught up.</returns>
    Task CatchUpAsync(DateTime restorePointUtc, CancellationToken cancellationToken = default);
}

using CrestApps.OrchardCore.SiteLimits.Models;

namespace CrestApps.OrchardCore.SiteLimits.Services;

/// <summary>
/// Says whether the plan of this site has room for more. A site without a plan has no limits.
/// </summary>
public interface ISiteLimitService
{
    /// <summary>
    /// Asks for room before something that is counted is added. What is granted is held until the work of the request or task is
    /// saved, so two requests can't both take the last one. Ask for several at once with <paramref name="amount"/>, or add each one
    /// before you ask for the next.
    /// </summary>
    /// <param name="kind">The kind of limit.</param>
    /// <param name="amount">How much is added. With zero, it says whether anything is left, and holds nothing.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    Task<SiteLimitCheck> CheckAsync(string kind, long amount = 1, CancellationToken cancellationToken = default);

    /// <summary>
    /// Returns what the site uses of one kind of limit.
    /// </summary>
    /// <param name="kind">The kind of limit.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    Task<SiteUsage> GetAsync(string kind, CancellationToken cancellationToken = default);

    /// <summary>
    /// Returns what the site uses of every kind that is limited or counted.
    /// </summary>
    /// <param name="cancellationToken">The cancellation token.</param>
    Task<IReadOnlyList<SiteUsage>> MeasureAllAsync(CancellationToken cancellationToken = default);
}

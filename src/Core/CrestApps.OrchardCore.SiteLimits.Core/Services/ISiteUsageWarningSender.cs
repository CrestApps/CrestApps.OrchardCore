using CrestApps.OrchardCore.SiteLimits.Models;
using CrestApps.OrchardCore.SiteLimits.Services;

namespace CrestApps.OrchardCore.SiteLimits.Core.Services;

/// <summary>
/// Tells somebody that a limit is near or reached.
/// </summary>
public interface ISiteUsageWarningSender
{
    /// <summary>
    /// Sends the warning.
    /// </summary>
    /// <param name="usage">What is used.</param>
    /// <param name="meter">The meter that counted it.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    Task SendAsync(SiteUsage usage, ISiteUsageMeter meter, CancellationToken cancellationToken = default);
}

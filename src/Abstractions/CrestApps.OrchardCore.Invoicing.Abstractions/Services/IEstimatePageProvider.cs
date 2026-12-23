using CrestApps.OrchardCore.Invoicing.Models;

namespace CrestApps.OrchardCore.Invoicing.Services;

/// <summary>
/// Gives the page an estimate's customer reads and answers it on, when another module has one, such as the page a proposal
/// is signed on. The estimate's own page redirects there, so every link sent keeps working.
/// </summary>
public interface IEstimatePageProvider
{
    /// <summary>
    /// Gets the local URL of the page.
    /// </summary>
    /// <param name="estimate">The estimate.</param>
    /// <param name="token">The token of its link, already checked.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    /// <returns>The URL, or <see langword="null"/> to stay on the estimate's own page.</returns>
    Task<string> GetPageUrlAsync(Estimate estimate, string token, CancellationToken cancellationToken = default);
}

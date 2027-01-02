using CrestApps.OrchardCore.Subscriptions.Core.Models;

namespace CrestApps.OrchardCore.Subscriptions.Core.Services;

/// <summary>
/// Holds the address of a site from the moment its payment begins until its provisioning job has it, so two buyers who chose the
/// same address at the same time are not both charged.
/// </summary>
public interface ISoldSiteAddressHoldService
{
    /// <summary>
    /// Holds the addresses of a purchase, in place of what the same checkout held before.
    /// </summary>
    /// <param name="sessionId">The id of the checkout session.</param>
    /// <param name="ownerId">The id of the buyer's account, if they have one.</param>
    /// <param name="request">What the buyer asks for.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>
    /// <see langword="true"/> when they are held, <see langword="false"/> when somebody else is paying for one of them, and
    /// <see langword="null"/> when that could not be found out in time.
    /// </returns>
    Task<bool?> TryHoldAsync(string sessionId, string ownerId, TenantPurchaseRequest request, CancellationToken cancellationToken = default);
}

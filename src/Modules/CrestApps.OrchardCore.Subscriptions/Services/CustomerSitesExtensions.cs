using CrestApps.OrchardCore.Subscriptions.Models;

namespace CrestApps.OrchardCore.Subscriptions.Services;

/// <summary>
/// The sites a customer bought, as their My Sites page (<c>MySitesController</c>) and <c>listMySites</c> list them.
/// </summary>
public static class CustomerSitesExtensions
{
    /// <summary>
    /// Lists the sites a customer bought, newest first.
    /// </summary>
    /// <param name="store">The provisioning job store.</param>
    /// <param name="ownerId">The customer's user id.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The sites; none for an empty user id.</returns>
    public static async Task<IReadOnlyList<CustomerSite>> ListCustomerSitesAsync(this ITenantProvisioningJobStore store, string ownerId, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(store);

        if (string.IsNullOrEmpty(ownerId))
        {
            return [];
        }

        return [.. (await store.GetByOwnerAsync(ownerId, cancellationToken))
            .OrderByDescending(job => job.CreatedUtc)
            .Select(job => new CustomerSite(job))];
    }
}

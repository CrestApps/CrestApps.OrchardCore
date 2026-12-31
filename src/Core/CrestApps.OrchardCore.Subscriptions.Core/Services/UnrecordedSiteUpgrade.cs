using CrestApps.OrchardCore.Subscriptions.Core.Indexes;
using CrestApps.OrchardCore.Subscriptions.Models;
using CrestApps.OrchardCore.Subscriptions.Services;
using YesSql;
using ISession = YesSql.ISession;

namespace CrestApps.OrchardCore.Subscriptions.Core.Services;

/// <summary>
/// Repairs what preview builds of 3.0.0 left behind: a site that was created and runs, whose job could not be saved and was
/// abandoned because the site's own name was in use. The customer paid and didn't get the site, and billing couldn't
/// suspend it.
/// </summary>
public static class UnrecordedSiteUpgrade
{
    /// <summary>
    /// Queues the abandoned jobs whose subscription names their site as created by them, so the next sweep records the
    /// site. A job without that is left to a person, since nothing shows who finished the site. The jobs that are still
    /// tried need nothing: their next attempt does the same.
    /// </summary>
    /// <param name="session">The session the abandoned jobs are read with.</param>
    /// <param name="jobStore">The provisioning jobs.</param>
    /// <param name="followUp">The service that knows what a job's subscription says of its site.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>How many jobs were queued.</returns>
    public static async Task<int> QueueAbandonedAsync(ISession session, ITenantProvisioningJobStore jobStore, TenantProvisioningFollowUp followUp, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(session);
        ArgumentNullException.ThrowIfNull(jobStore);
        ArgumentNullException.ThrowIfNull(followUp);

        var abandoned = await session
            .Query<TenantProvisioningJob, TenantProvisioningJobIndex>(
                index => index.Status == TenantProvisioningStatus.Abandoned,
                collection: SubscriptionConstants.TenantProvisioningCollectionName)
            .ListAsync(cancellationToken);

        var queued = 0;

        foreach (var job in abandoned.ToArray())
        {
            if (!await followUp.HasEntitlementAsync(job, cancellationToken))
            {
                continue;
            }

            job.Status = TenantProvisioningStatus.Pending;
            job.NextAttemptUtc = null;
            await jobStore.UpdateAsync(job, cancellationToken);

            queued++;
        }

        return queued;
    }
}

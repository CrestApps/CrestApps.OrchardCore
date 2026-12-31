using CrestApps.OrchardCore.Subscriptions.Core.Indexes;
using CrestApps.OrchardCore.Subscriptions.Models;
using CrestApps.OrchardCore.Subscriptions.Services;
using YesSql;
using ISession = YesSql.ISession;

namespace CrestApps.OrchardCore.Subscriptions.Core.Services;

/// <summary>
/// Finds the sites that run although their job was abandoned. Preview builds of 3.0.0 created a site, could not save its
/// job, and gave the job up because the site's own name was in use: the customer paid and didn't get the site, and billing
/// couldn't suspend it.
/// </summary>
public static class UnrecordedSites
{
    /// <summary>
    /// Queues the abandoned jobs whose own setup finished a site that runs, so their next attempt records it. A job whose
    /// site is not provably its own, or was disabled, is left to a person. The jobs that are still tried need nothing: their
    /// next attempt does the same.
    /// </summary>
    /// <param name="session">The session the abandoned jobs are read with. It is committed.</param>
    /// <param name="jobStore">The provisioning jobs.</param>
    /// <param name="followUp">The service that tells whose a site is.</param>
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
            if (await followUp.InspectSiteAsync(job, cancellationToken) != SoldSiteState.CreatedByJob)
            {
                continue;
            }

            job.Status = TenantProvisioningStatus.Pending;
            job.AttemptCount = 0;
            job.NextAttemptUtc = null;
            await jobStore.UpdateAsync(job, cancellationToken);

            queued++;
        }

        await session.SaveChangesAsync(cancellationToken);

        return queued;
    }
}

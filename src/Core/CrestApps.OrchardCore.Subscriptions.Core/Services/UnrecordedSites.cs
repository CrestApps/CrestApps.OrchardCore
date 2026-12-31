using CrestApps.OrchardCore.Subscriptions.Core.Indexes;
using CrestApps.OrchardCore.Subscriptions.Models;
using CrestApps.OrchardCore.Subscriptions.Services;
using YesSql;
using YesSql.Services;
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
    /// The error of a job whose site was created, but could not be saved together with its subscription.
    /// </summary>
    internal const string Error = "The site was created, but it could not be recorded with its subscription. The log has the error. Once the job is abandoned, use 'Mark as created'.";

    /// <summary>
    /// The error of a job whose site was created, and disabled before it was recorded.
    /// </summary>
    /// <param name="tenantName">The name of the site's tenant.</param>
    internal static string GetDisabledError(string tenantName)
        => $"The site '{tenantName}' was created, but it is disabled. Check the site under Tenants. If it is meant to run, enable it there, and the job records it.";

    // How many abandoned jobs are read at once.
    private const int BatchSize = 50;

    /// <summary>
    /// Queues the abandoned jobs whose own setup finished a site that runs, so their next attempt records it. A job whose
    /// site is not provably its own, was disabled, or could not be recorded after every try, is left to a person. The jobs
    /// that are still tried need nothing: their next attempt does the same.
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

        var queued = 0;
        var lastId = 0L;

        while (true)
        {
            var after = lastId;
            var rows = (await session
                .QueryIndex<TenantProvisioningJobIndex>(
                    index => index.Status == TenantProvisioningStatus.Abandoned && index.Id > after,
                    collection: SubscriptionConstants.TenantProvisioningCollectionName)
                .OrderBy(index => index.Id)
                .Take(BatchSize)
                .ListAsync(cancellationToken))
                .ToArray();

            if (rows.Length == 0)
            {
                return queued;
            }

            var jobIds = rows.Select(row => row.ItemId).ToArray();
            var jobs = await session
                .Query<TenantProvisioningJob, TenantProvisioningJobIndex>(
                    index => index.ItemId.IsIn(jobIds),
                    collection: SubscriptionConstants.TenantProvisioningCollectionName)
                .ListAsync(cancellationToken);

            foreach (var job in jobs.ToArray())
            {
                // A site that could not be recorded had its tries, and staff were told. Queued again, it would fail and tell
                // them again for as long as it lasts. One whose subscription has ended is theirs to judge until that is
                // restored: when they switch it on, it must not be suspended behind their back.
                // Staff can have closed a job since its row was read.
                if (job.Status != TenantProvisioningStatus.Abandoned ||
                    job.LastError == Error ||
                    (IsForStaff(job) && !await followUp.IsSiteToRunAsync(job, cancellationToken)) ||
                    await followUp.InspectSiteAsync(job, cancellationToken) != SoldSiteState.CreatedByJob)
                {
                    continue;
                }

                job.Status = TenantProvisioningStatus.Pending;
                job.AttemptCount = 0;
                job.NextAttemptUtc = null;
                await jobStore.UpdateAsync(job, cancellationToken);

                queued++;
            }

            // Committed with every batch, which also lets the session forget the jobs it read.
            await session.SaveChangesAsync(cancellationToken);
            lastId = rows[^1].Id;
        }
    }

    // Whether staff were asked to look at a site that was off, or that nothing proved: when they switch it on, they decided.
    private static bool IsForStaff(TenantProvisioningJob job)
        => job.LastError == TenantProvisioningPaymentRelease.EndedSubscriptionOfSiteError || job.LastError == GetDisabledError(job.TenantName);
}

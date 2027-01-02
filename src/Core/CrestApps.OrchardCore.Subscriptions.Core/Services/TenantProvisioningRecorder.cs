using CrestApps.OrchardCore.Subscriptions.Core.Telemetry;
using CrestApps.OrchardCore.Subscriptions.Models;
using CrestApps.OrchardCore.Subscriptions.Services;
using CrestApps.OrchardCore.TenantHierarchy.Models;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using OrchardCore.Environment.Shell;
using OrchardCore.Environment.Shell.Scope;
using OrchardCore.Modules;
using ISession = YesSql.ISession;

namespace CrestApps.OrchardCore.Subscriptions.Core.Services;

/// <summary>
/// The durable side of an attempt to create a sold site: it takes the job, saves what came of the attempt, and tells
/// workflows of it.
/// </summary>
/// <remarks>
/// Kept apart from <see cref="TenantProvisioningService"/>, which creates the site. Each step runs in a unit of work of its
/// own, so nothing the setup of the site did to the caller's session can lose the record of a site somebody paid for.
/// </remarks>
internal sealed class TenantProvisioningRecorder
{
    // Enough attempts to ride out a restart, a migration, and a transient database problem, but not so many
    // that a genuinely broken recipe is retried for days while the customer waits.
    public const int MaxAttempts = 5;

    // How long a job blocked by a leftover tenant waits between checks, without counting them as attempts.
    private static readonly TimeSpan _leftoverRecheck = TimeSpan.FromHours(1);

    // When the sweep raises the workflow event of a finished job, if the process stopped before the attempt did.
    private static readonly TimeSpan _eventRecheck = TimeSpan.FromMinutes(5);

    // How often a recorded site that is suspended is looked at, to tell its owner once it is on.
    private static readonly TimeSpan _suspendedRecheck = TimeSpan.FromHours(1);

    private readonly ITenantProvisioningJobStore _jobStore;
    private readonly TenantProvisioningFollowUp _followUp;
    private readonly ISession _session;
    private readonly IShellHost _shellHost;
    private readonly IClock _clock;
    private readonly ILogger _logger;

    /// <summary>
    /// Initializes a new instance of the <see cref="TenantProvisioningRecorder"/> class.
    /// </summary>
    /// <param name="jobStore">The durable provisioning job store, used outside a shell scope.</param>
    /// <param name="followUp">What follows an attempt, used outside a shell scope.</param>
    /// <param name="session">The caller's session, which is committed before a job is taken.</param>
    /// <param name="shellHost">The shell host, which holds the tenant under the site's name.</param>
    /// <param name="clock">The clock.</param>
    /// <param name="logger">The logger.</param>
    public TenantProvisioningRecorder(
        ITenantProvisioningJobStore jobStore,
        TenantProvisioningFollowUp followUp,
        ISession session,
        IShellHost shellHost,
        IClock clock,
        ILogger logger)
    {
        _jobStore = jobStore;
        _followUp = followUp;
        _session = session;
        _shellHost = shellHost;
        _clock = clock;
        _logger = logger;
    }

    // Whether workflows are still to be told of a finished job, or of one that waits for a person. A finished job isn't attempted
    // any more, so its next time is theirs. One that waits is checked again, so it says itself whether they were told.
    private static bool IsEventOwed(TenantProvisioningJob job)
        => job is { IsTerminal: true, NextAttemptUtc: not null } or { IsWaitingForPerson: true, IsWaitAnnounced: false };

    /// <summary>
    /// Tells workflows of an outcome that is already saved. A workflow that fails on the database takes neither that outcome
    /// nor the next job of the sweep with it, also when the error only shows as the unit of work closes.
    /// </summary>
    /// <param name="job">The finished job, or the one that waits for a person.</param>
    public async Task RaiseAsync(TenantProvisioningJob job)
    {
        try
        {
            await InOwnScopeAsync((_, followUp, _) => followUp.RaiseAsync(job, job.LastError));
        }
        catch (Exception exception)
        {
            _logger.LogError(exception, "What the workflows did with the outcome of the provisioning job '{JobId}' could not be saved. The outcome itself is.", job.ItemId);
        }

        try
        {
            // Noted apart from what the workflows did, and never canceled: they were told.
            await InOwnScopeAsync(async (jobStore, _, session) =>
            {
                var told = await jobStore.FindByIdAsync(job.ItemId, CancellationToken.None);

                if (told is { IsTerminal: false, WaitingForPersonSinceUtc: not null, IsWaitAnnounced: false })
                {
                    // Its next time stays: it is checked again then. Staff may have queued it while their workflows ran.
                    told.IsWaitAnnounced = true;
                }
                else if (IsEventOwed(told))
                {
                    told.NextAttemptUtc = null;
                }
                else
                {
                    return;
                }

                await jobStore.UpdateAsync(told, CancellationToken.None);
                await session.SaveChangesAsync(CancellationToken.None);
            });
        }
        catch (Exception exception)
        {
            _logger.LogError(exception, "The provisioning job '{JobId}' could not be saved after its workflow event was raised. The event is raised again.", job.ItemId);
        }
    }

    /// <summary>
    /// Takes the job for one attempt. It is saved in a unit of work of its own: the caller's session can have been cancelled
    /// by an error of an earlier job of the sweep, after which it saves nothing and doesn't say so.
    /// </summary>
    /// <param name="jobId">The job's id.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    public async Task<ProvisioningClaim> ClaimAsync(string jobId, CancellationToken cancellationToken)
    {
        // What the caller changed, such as a retry that reset the job, is saved first.
        await _session.SaveChangesAsync(cancellationToken);

        ProvisioningClaim claim = null;

        await InOwnScopeAsync(async (jobStore, followUp, session) =>
        {
            // Re-read inside the lock: the holder may have just finished this very job.
            var job = await jobStore.FindByIdAsync(jobId, cancellationToken);

            // A job waiting for its payment is built once the payment arrives (TenantProvisioningPaymentReceivedHandler moves it
            // to Pending), never because somebody ran it.
            if (job is null || job.IsTerminal || job.Status == TenantProvisioningStatus.AwaitingPayment)
            {
                var announcement = IsEventOwed(job) ? await followUp.GetAnnouncementAsync(job, cancellationToken) : (SiteAnnouncement?)null;

                claim = new ProvisioningClaim(job, SubscriptionsTelemetry.ProvisioningSkipped, announcement == SiteAnnouncement.Now);

                if (announcement is not null)
                {
                    // The process stopped before it raised the event of this job, or the site was suspended. The job stays due
                    // until the event was raised, in case the process stops once more.
                    job.NextAttemptUtc = announcement switch
                    {
                        SiteAnnouncement.Now => _clock.UtcNow + _eventRecheck,
                        SiteAnnouncement.Later => _clock.UtcNow + _suspendedRecheck,
                        _ => null,
                    };
                    await jobStore.UpdateAsync(job, cancellationToken);
                    await session.SaveChangesAsync(cancellationToken);
                }

                return;
            }

            // A site exists for as long as its subscription. One built after its subscription ended runs with nothing left to
            // suspend it, since the transition that ended the subscription found no site. The job's own site that is already
            // there is not given up: it is recorded, which suspends it.
            var site = TenantProvisioningPaymentRelease.HaveEnded(await followUp.FindSubscriptionsAsync(job, cancellationToken), _clock.UtcNow)
                ? await followUp.InspectSiteAsync(job, cancellationToken)
                : (SoldSiteState?)null;

            if (site == SoldSiteState.NotSetUp)
            {
                var isMadeByHand = await followUp.IsMadeByHandAsync(job, cancellationToken);
                var isGivenUp = await followUp.GiveUpEndedAsync(job, isMadeByHand, cancellationToken);

                // It is looked at again when the refund could not be recorded. Otherwise staff are only told of a site that may run
                // on with nobody paying for it.
                job.NextAttemptUtc = !isGivenUp
                    ? _clock.UtcNow + _leftoverRecheck
                    : isMadeByHand ? _clock.UtcNow + _eventRecheck : null;
                claim = new ProvisioningClaim(job, isGivenUp ? SubscriptionsTelemetry.ProvisioningAbandoned : SubscriptionsTelemetry.ProvisioningSkipped, isGivenUp && IsEventOwed(job));
            }
            else if (site is not (null or SoldSiteState.CreatedByJob))
            {
                TenantProvisioningPaymentRelease.MarkSubscriptionEnded(job, _clock.UtcNow, siteExists: true);

                // Staff are told of a site that may run on with nobody paying for it.
                job.NextAttemptUtc = site == SoldSiteState.Unproven ? _clock.UtcNow + _eventRecheck : null;
                claim = new ProvisioningClaim(job, SubscriptionsTelemetry.ProvisioningAbandoned, IsEventOwed(job));
            }
            else
            {
                job.Status = TenantProvisioningStatus.Running;
                job.AttemptCount++;

                // The next attempt is scheduled before the work starts, so a process that dies mid-setup still leaves
                // a job that becomes due again rather than one stuck in Running forever.
                job.NextAttemptUtc = _clock.UtcNow.Add(GetBackOff(job.AttemptCount));
                claim = new ProvisioningClaim(job, Refusal: null, IsEventOwed: false);
            }

            await jobStore.UpdateAsync(job, cancellationToken);

            // Committed now rather than at the end of the scope. Setting up a tenant takes long enough that the
            // process can die in the middle of it, and a claim that only existed in memory would leave the job
            // looking never-attempted, to be picked up again and again by every node.
            await session.SaveChangesAsync(cancellationToken);
        });

        return claim;
    }

    /// <summary>
    /// Saves what came of the attempt, before anybody is told of it, in a unit of work of its own too. The attempt used to be
    /// saved with the session that claimed the job: the claim's commit made it forget the job, a query during the setup made
    /// it track another copy, and saving the first one threw once the site already existed. It can't be canceled: the site
    /// exists by now, and a store that shuts down has to know it.
    /// </summary>
    /// <param name="result">What came of the setup.</param>
    public async Task<ProvisioningOutcome> RecordAsync(ProvisioningResult result)
    {
        var tried = new SaveState();

        try
        {
            return await SaveOutcomeAgainAsync(result, tried);
        }
        catch (Exception exception) when (tried.IsCreated)
        {
            _logger.LogError(exception, "The tenant for the provisioning job '{JobId}' was created but it could not be recorded with its subscription entitlement.", result.JobId);
        }

        // The site is never closed as created without its subscription, which could then not suspend it. The job says why it
        // is still open, and the next attempt finds the site and links it.
        return await SaveOutcomeAgainAsync(result with { Failure = UnrecordedSites.Error, Next = ProvisioningNext.SiteExists, IsUnrecorded = true }, tried);
    }

    // Saves the outcome, and once more when that fails: a conflict, such as a payment that renews the subscription at the same
    // moment, is gone then, and an outcome that was saved before the error is recognized.
    private async Task<ProvisioningOutcome> SaveOutcomeAgainAsync(ProvisioningResult result, SaveState tried)
    {
        try
        {
            return await SaveOutcomeAsync(result, tried);
        }
        catch (Exception exception)
        {
            _logger.LogError(exception, "The outcome of attempt {Attempt} for the provisioning job '{JobId}' could not be saved. Saving it is tried again.", result.Attempt, result.JobId);
        }

        return await SaveOutcomeAsync(result, tried);
    }

    private async Task<ProvisioningOutcome> SaveOutcomeAsync(ProvisioningResult result, SaveState tried)
    {
        ProvisioningOutcome outcome = null;

        await InOwnScopeAsync(async (jobStore, followUp, session) =>
        {
            var job = await jobStore.FindByIdAsync(result.JobId, CancellationToken.None)
                ?? throw new InvalidOperationException($"The provisioning job '{result.JobId}' no longer exists.");
            var isOwn = job.AttemptCount == result.Attempt;

            // The first try was saved, and only what followed it failed.
            if (isOwn && job.IsTerminal && job.Status == tried.Status)
            {
                outcome = new ProvisioningOutcome(job, tried.Failure, IsRecorded: true, await IsToldNowAsync(job, followUp));

                return;
            }

            // Orchard starts the new site once it is saved as finished, and an error there fails a setup whose site exists. Billing
            // can have suspended that site during an earlier try, so what was found then still counts.
            tried.IsCreated = tried.IsCreated ||
                result.Failure is null ||
                await followUp.InspectSiteAsync(job, CancellationToken.None) == SoldSiteState.CreatedByJob;

            var failure = tried.IsCreated && !result.IsUnrecorded ? null : result.Failure;

            // The setup can outlive this attempt's lock, and another attempt have the job, or have closed it. A site that
            // exists is recorded all the same; a failure is recorded only on a job that is still this attempt's.
            if (job.Status == TenantProvisioningStatus.Succeeded || (failure is not null && (job.IsTerminal || !isOwn)))
            {
                if (failure is not null)
                {
                    _logger.LogError(
                        "Attempt {Attempt} for the provisioning job '{JobId}' failed, and is not recorded because another attempt has the job: {Error}",
                        result.Attempt, result.JobId, failure);
                }

                outcome = new ProvisioningOutcome(job, failure, IsRecorded: false, IsEventOwed: false);

                return;
            }

            job.FeatureProfile = result.FeatureProfile;

            if (failure is null)
            {
                Complete(job, await followUp.FindChildAsync(job, CancellationToken.None), _clock.UtcNow);
            }
            else
            {
                Fail(job, failure, result, _clock.UtcNow);
            }

            // Saved with the outcome that workflows are to be told of it, so a process that stops before they were still tells
            // them.
            if (job.IsTerminal && await followUp.GetAnnouncementAsync(job, CancellationToken.None) != SiteAnnouncement.Never)
            {
                job.NextAttemptUtc = _clock.UtcNow + _eventRecheck;
            }

            await jobStore.UpdateAsync(job, CancellationToken.None);

            tried.Status = job.Status;
            tried.Failure = failure;

            if (failure is null)
            {
                var asked = await followUp.GrantEntitlementAsync(job, CancellationToken.None);

                if (asked is not null && !await followUp.IsSiteStoredAsync(job, asked.Value, byBilling: true))
                {
                    // Nothing else would suspend the site, or switch it on again, once the job is closed. The job stays open and
                    // is tried again.
                    throw new InvalidOperationException($"The site of the provisioning job '{result.JobId}' could not be set to {asked}, as its subscription asks.");
                }
            }

            await session.SaveChangesAsync(CancellationToken.None);

            // A handler told of the subscription can fail on the database, which is logged and cancels this session.
            job = await jobStore.FindByIdAsync(result.JobId, CancellationToken.None);

            if (job?.Status != tried.Status)
            {
                throw new InvalidOperationException($"The provisioning job '{result.JobId}' was not saved.");
            }

            outcome = new ProvisioningOutcome(job, failure, IsRecorded: true, await IsToldNowAsync(job, followUp));
        });

        return outcome;
    }

    private static async Task<bool> IsToldNowAsync(TenantProvisioningJob job, TenantProvisioningFollowUp followUp)
        => IsEventOwed(job) && await followUp.GetAnnouncementAsync(job, CancellationToken.None) == SiteAnnouncement.Now;

    // In a child of the current shell scope, as in production, or with this service's own session outside a shell.
    private Task InOwnScopeAsync(Func<ITenantProvisioningJobStore, TenantProvisioningFollowUp, ISession, Task> work)
        => ShellScope.Current is null
            ? work(_jobStore, _followUp, _session)
            : ShellScope.UsingChildScopeAsync(scope => work(
                scope.ServiceProvider.GetRequiredService<ITenantProvisioningJobStore>(),
                scope.ServiceProvider.GetRequiredService<TenantProvisioningFollowUp>(),
                scope.ServiceProvider.GetRequiredService<ISession>()));

    private void Complete(TenantProvisioningJob job, ChildTenantInfo child, DateTime now)
    {
        job.Status = TenantProvisioningStatus.Succeeded;
        job.CompletedUtc = now;
        job.NextAttemptUtc = null;
        job.LastError = null;
        job.EndWait();

        if (child is null)
        {
            job.SiteUrl = BuildSiteUrl(job, _shellHost.TryGetSettings(job.TenantName, out var tenant) ? tenant : null);
        }
        else
        {
            // The buyer chose an address. The hierarchy gave the tenant its name.
            job.RequestedName = job.SiteName;
            job.TenantName = child.Entry.TenantName;
            job.SiteUrl = child.Address;
        }

        // The password was only needed to create the administrator. Keeping it afterwards means holding
        // a customer's secret for the life of the record for no reason.
        job.ProtectedAdminPassword = null;
    }

    // Records why the attempt failed, and what becomes of the job.
    private void Fail(TenantProvisioningJob job, string failure, ProvisioningResult result, DateTime now)
    {
        // Logged here, not only recorded on the job. A setup that reports its failure as a message
        // rather than an exception would otherwise leave nothing in the log at all, and the job keeps
        // only the newest message — so the first attempt's reason, which is usually the real one, was
        // overwritten by whatever the retry happened to hit.
        _logger.LogError(
            "Attempt {Attempt} to provision the tenant '{TenantName}' for job '{JobId}' failed: {Error}",
            job.AttemptCount, job.TenantName, job.ItemId, failure);

        if (result.IsUnrecorded && !string.Equals(job.LastError, UnrecordedSites.Error, StringComparison.Ordinal))
        {
            // The site exists, so from now on the attempts are tries to record it, however many it took to create it.
            job.AttemptCount = 1;
        }

        job.LastError = failure;

        if (result.Next is ProvisioningNext.WaitForPerson or ProvisioningNext.KeepWaiting ||
            (result.Next == ProvisioningNext.Retry && (IsBlockedByLeftover(job) || LacksFeatureProfile(job))))
        {
            // A tenant of the same name that this job didn't create is a person's to remove, and nothing a retry can
            // fix. The check isn't counted as an attempt, so the job is never abandoned for it and keeps the password,
            // and "remove it under Tenants, then retry" still works; it is checked again every hour meanwhile. A plan that
            // names no feature profile, or one that doesn't exist, is a person's to fix the same way, and so is every other
            // rule a site bought before the rule existed breaks: the customer paid, and nothing was tried yet.
            job.AttemptCount = Math.Max(0, job.AttemptCount - 1);
            job.NextAttemptUtc = now + _leftoverRecheck;
            job.Status = TenantProvisioningStatus.Failed;

            if (result.Next == ProvisioningNext.WaitForPerson)
            {
                if (job.IsWaitRetried && !string.Equals(job.WaitReason, failure, StringComparison.Ordinal))
                {
                    // Staff corrected what they were told of, and something else is in the way now. A wait always has its reason: both
                    // begin here.
                    job.EndWait();
                }

                job.WaitReason ??= failure;
                job.LastRefusal = failure;
                job.IsWaitRetried = false;

                // Since the first refusal, so staff are told once and see how long the customer has been waiting. An attempt
                // that ended in an error doesn't start the wait: nothing was refused yet, and staff would be told of the error.
                job.WaitingForPersonSinceUtc ??= now;
            }

            return;
        }

        job.EndWait();

        if (job.AttemptCount >= MaxAttempts)
        {
            // The customer has paid, so this is not a failure the site can shrug off. It is escalated to
            // a state a person has to resolve, and the secret is dropped rather than retained.
            job.Status = TenantProvisioningStatus.Abandoned;
            job.NextAttemptUtc = null;
            job.ProtectedAdminPassword = null;
        }
        else
        {
            job.Status = TenantProvisioningStatus.Failed;
        }
    }

    // A child tenant needs no feature profile: what could reach other sites is blocked in every one.
    private bool LacksFeatureProfile(TenantProvisioningJob job)
        => string.IsNullOrWhiteSpace(job.FeatureProfile) && _followUp.Children is not { IsAvailable: true };

    // Whether the job's site name is held by an uninitialized tenant this job didn't create: the leftover of another
    // purchase, or of one made before jobs were recorded on the tenant.
    private bool IsBlockedByLeftover(TenantProvisioningJob job)
        => _shellHost.TryGetSettings(job.TenantName, out var existing) &&
            existing.IsUninitialized() &&
            !string.Equals(existing[SubscriptionConstants.ProvisioningJobSetting], job.ItemId, StringComparison.Ordinal);

    private static TimeSpan GetBackOff(int attemptCount)
        => attemptCount switch
        {
            <= 1 => TimeSpan.FromMinutes(2),
            2 => TimeSpan.FromMinutes(10),
            3 => TimeSpan.FromMinutes(30),
            _ => TimeSpan.FromHours(2),
        };

    /// <summary>
    /// Returns the address of a site its job created: its own domain, or its prefix on the store's address. It is the address
    /// the site has now, since staff can have changed the one it was bought with before the job is closed.
    /// </summary>
    /// <param name="job">The provisioning job.</param>
    /// <param name="tenant">The tenant under the site's name, or <see langword="null"/> when there is none. Only one that is
    /// set up and names the job counts.</param>
    public static string BuildSiteUrl(TenantProvisioningJob job, ShellSettings tenant)
    {
        var isOwn = tenant?.IsUninitialized() == false &&
            string.Equals(tenant[SubscriptionConstants.ProvisioningJobSetting], job.ItemId, StringComparison.Ordinal);
        var hosts = isOwn ? tenant.RequestUrlHosts : job.Domains;
        var prefix = isOwn ? tenant.RequestUrlPrefix : job.Prefix;

        if (hosts is { Length: > 0 })
        {
            // A host such as '*.example.com' is no address to open.
            var host = hosts.FirstOrDefault(candidate => !candidate.Contains('*', StringComparison.Ordinal));

            return host is null ? null : $"https://{host}/{prefix}".TrimEnd('/');
        }

        return string.IsNullOrEmpty(prefix) ? null : "/" + prefix;
    }

    // What an earlier try to save the same outcome came to.
    private sealed class SaveState
    {
        public TenantProvisioningStatus? Status { get; set; }

        public string Failure { get; set; }

        // The site exists, also when its setup reported an error.
        public bool IsCreated { get; set; }
    }
}

/// <summary>
/// What becomes of a job after an attempt that failed.
/// </summary>
internal enum ProvisioningNext
{
    // The setup ran and failed, or the name was taken: another attempt may work, up to the last one.
    Retry,

    // The site was refused before anything was set up, for the plan, the recipe or the onboarding rules. Only a person can
    // change that, so the job waits without counting its attempts.
    WaitForPerson,

    // The site was refused before, and checking it again failed. The job goes on waiting for the reason it has.
    KeepWaiting,

    // The site exists. A person can change what keeps it from being recorded, or a later attempt can record it. The
    // attempts are counted, also without a feature profile, so the job reaches the state a person can close it in.
    SiteExists,
}

/// <summary>
/// The job taken for an attempt, or why it was not: the outcome to report, and whether workflows are to be told of it.
/// </summary>
internal sealed record ProvisioningClaim(TenantProvisioningJob Job, string Refusal, bool IsEventOwed);

/// <summary>
/// What came of the setup of one attempt: no failure when the site was created.
/// </summary>
internal sealed record ProvisioningResult(string JobId, int Attempt, string FeatureProfile, string Failure, ProvisioningNext Next)
{
    // The site was created, but could not be recorded.
    public bool IsUnrecorded { get; init; }
}

/// <summary>
/// The job as it is saved, why the attempt failed, whether this attempt is what the job records, and whether workflows are to
/// be told of it now.
/// </summary>
internal sealed record ProvisioningOutcome(TenantProvisioningJob Job, string Failure, bool IsRecorded, bool IsEventOwed);

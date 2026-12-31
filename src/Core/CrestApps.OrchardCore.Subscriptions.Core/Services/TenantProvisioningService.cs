using System.Diagnostics;
using System.Security.Cryptography;
using CrestApps.OrchardCore.Core.Security;
using CrestApps.OrchardCore.Diagnostics;
using CrestApps.OrchardCore.Subscriptions.Core.Models;
using CrestApps.OrchardCore.Subscriptions.Core.Telemetry;
using CrestApps.OrchardCore.Subscriptions.Models;
using CrestApps.OrchardCore.Subscriptions.Services;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using OrchardCore.Abstractions.Setup;
using OrchardCore.Environment.Shell;
using OrchardCore.Environment.Shell.Scope;
using OrchardCore.Locking.Distributed;
using OrchardCore.Modules;
using OrchardCore.Settings;
using OrchardCore.Setup.Services;
using ISession = YesSql.ISession;

namespace CrestApps.OrchardCore.Subscriptions.Core.Services;

/// <summary>
/// Creates the sites customers have paid for, one durable job at a time.
/// </summary>
/// <remarks>
/// Provisioning is separated from the checkout on purpose. It is slow, it touches a database, and it fails
/// for reasons that have nothing to do with the buyer. Running it inline means a slow recipe, a brief
/// outage, or a deployment restarting the process leaves somebody who paid with no site and nothing to
/// retry.
///
/// So the work here is arranged around one rule: never lose a paid-for site. The job is claimed under a
/// lock so two nodes cannot build the same tenant twice, every failure is recorded on the job with a
/// growing back-off, and after enough failures the job is marked abandoned rather than retried forever —
/// because at that point the honest answer is that a person needs to look at it, not that the site will
/// eventually appear.
/// </remarks>
public sealed class TenantProvisioningService : ITenantProvisioningService
{
    // Enough attempts to ride out a restart, a migration, and a transient database problem, but not so many
    // that a genuinely broken recipe is retried for days while the customer waits.
    private const int MaxAttempts = 5;

    // How long a job blocked by a leftover tenant waits between checks, without counting them as attempts.
    private static readonly TimeSpan _leftoverRecheck = TimeSpan.FromHours(1);

    private static readonly TimeSpan _lockTimeout = TimeSpan.FromSeconds(5);
    private static readonly TimeSpan _lockExpiration = TimeSpan.FromMinutes(15);

    private readonly ITenantProvisioningJobStore _jobStore;
    private readonly ISiteService _siteService;
    private readonly IShellHost _shellHost;
    private readonly IShellSettingsManager _shellSettingsManager;
    private readonly ISetupService _setupService;
    private readonly IDataProtectionProvider _dataProtectionProvider;
    private readonly IDistributedLock _distributedLock;
    private readonly IServiceProvider _serviceProvider;
    private readonly ISession _session;
    private readonly IClock _clock;
    private readonly ILogger _logger;
    private readonly ITenantPurchaseRulesProvider _rulesProvider;
    private readonly TenantProvisioningFollowUp _followUp;

    /// <summary>
    /// Initializes a new instance of the <see cref="TenantProvisioningService"/> class.
    /// </summary>
    /// <param name="jobStore">The durable provisioning job store.</param>
    /// <param name="siteService">The site service used to read the operator's onboarding settings.</param>
    /// <param name="shellHost">The shell host.</param>
    /// <param name="shellSettingsManager">The manager used to create tenant shell settings.</param>
    /// <param name="setupService">The setup service that initializes the new tenant.</param>
    /// <param name="dataProtectionProvider">The provider used to unprotect the administrator password and the onboarding connection string.</param>
    /// <param name="distributedLock">The lock that keeps two nodes from building the same tenant.</param>
    /// <param name="serviceProvider">The service provider the onboarding connection string is read with, from its secret or the settings.</param>
    /// <param name="session">The database session.</param>
    /// <param name="clock">The clock.</param>
    /// <param name="logger">The logger.</param>
    /// <param name="rulesProvider">The rules a sold site is held to, checked again before it is set up.</param>
    /// <param name="followUp">What follows an attempt: the subscription's entitlement to the site and the workflow events.</param>
    public TenantProvisioningService(
        ITenantProvisioningJobStore jobStore,
        ISiteService siteService,
        IShellHost shellHost,
        IShellSettingsManager shellSettingsManager,
        ISetupService setupService,
        IDataProtectionProvider dataProtectionProvider,
        IDistributedLock distributedLock,
        IServiceProvider serviceProvider,
        ISession session,
        IClock clock,
        ILogger<TenantProvisioningService> logger,
        ITenantPurchaseRulesProvider rulesProvider,
        TenantProvisioningFollowUp followUp)
    {
        _rulesProvider = rulesProvider;
        _followUp = followUp;
        _jobStore = jobStore;
        _siteService = siteService;
        _shellHost = shellHost;
        _shellSettingsManager = shellSettingsManager;
        _setupService = setupService;
        _dataProtectionProvider = dataProtectionProvider;
        _distributedLock = distributedLock;
        _serviceProvider = serviceProvider;
        _session = session;
        _clock = clock;
        _logger = logger;
    }

    /// <inheritdoc/>
    public async Task<TenantProvisioningStatus> ProvisionAsync(string jobId, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrEmpty(jobId);

        using var telemetry = SubscriptionsTelemetry.StartProvisioning(jobId);
        using var logScope = _logger.BeginScope(new Dictionary<string, object> { ["ProvisioningJobId"] = jobId });

        var (locker, locked) = await _distributedLock.TryAcquireLockAsync("TENANT_PROVISIONING_" + jobId, _lockTimeout, _lockExpiration);

        if (!locked)
        {
            telemetry.SetOutcome(SubscriptionsTelemetry.ProvisioningBusy);

            // Another node holds this job. Reporting it as still running is honest and leaves the sweep to
            // pick it up later if that node dies.
            return TenantProvisioningStatus.Running;
        }

        await using var _ = locker;

        var claim = await ClaimAsync(jobId, cancellationToken);

        if (claim.Refusal is not null)
        {
            telemetry.SetOutcome(claim.Refusal);

            return claim.Job?.Status ?? TenantProvisioningStatus.Abandoned;
        }

        var job = claim.Job;

        telemetry.AddMetricTag(SubscriptionsTelemetry.AttemptTag, Math.Clamp(job.AttemptCount, 1, MaxAttempts));

        string failure;
        var next = AfterFailure.Retry;

        try
        {
            (failure, next) = await SetupAsync(job, cancellationToken);
        }
        catch (OperationCanceledException exception)
        {
            telemetry.Fail(exception);

            // Preserve cancellation semantics; the job stays claimable and is retried.
            throw;
        }
        catch (Exception exception)
        {
            telemetry.Fail(exception);
            _logger.LogError(exception, "Failed to provision the tenant '{TenantName}' for job '{JobId}'.", job.TenantName, job.ItemId);

            failure = exception.Message;
        }

        var outcome = await RecordAsync(new AttemptResult(jobId, job.AttemptCount, job.FeatureProfile, failure, next), cancellationToken);

        if (outcome.Failure is null)
        {
            telemetry.SetOutcome(SubscriptionsTelemetry.ProvisioningSucceeded);
            SubscriptionsLog.TenantProvisioned(_logger, jobId, job.AttemptCount, telemetry.Elapsed.TotalSeconds);
        }
        else
        {
            telemetry.Activity?.SetStatus(ActivityStatusCode.Error, "The site could not be created.");
            telemetry.SetOutcome(outcome.Job.Status == TenantProvisioningStatus.Abandoned
                ? SubscriptionsTelemetry.ProvisioningAbandoned
                : SubscriptionsTelemetry.ProvisioningFailed);
        }

        // Nobody is told that a site is ready once its subscription has ended: it was only recorded to be suspended.
        if (outcome.IsRecorded && !(outcome.Failure is null && outcome.SubscriptionEnded))
        {
            await RaiseAsync(outcome);
        }

        return outcome.Job.Status;
    }

    // Tells workflows of an outcome that is already saved. A workflow that fails on the database takes neither that outcome nor
    // the next job of the sweep with it, also when the error only shows as the unit of work closes.
    private async Task RaiseAsync(RecordedOutcome outcome)
    {
        try
        {
            await InOwnScopeAsync((_, followUp, _) => followUp.RaiseAsync(outcome.Job, outcome.Failure));
        }
        catch (Exception exception)
        {
            _logger.LogError(exception, "What the workflows did with the outcome of the provisioning job '{JobId}' could not be saved. The outcome itself is.", outcome.Job.ItemId);
        }
    }

    // Takes the job for one attempt. It is saved in a unit of work of its own: the caller's session can have been cancelled by
    // an error of an earlier job of the sweep, after which it saves nothing and doesn't say so.
    private async Task<Claim> ClaimAsync(string jobId, CancellationToken cancellationToken)
    {
        // What the caller changed, such as a retry that reset the job, is saved first.
        await _session.SaveChangesAsync(cancellationToken);

        Claim claim = null;

        await InOwnScopeAsync(async (jobStore, followUp, session) =>
        {
            // Re-read inside the lock: the holder may have just finished this very job.
            var job = await jobStore.FindByIdAsync(jobId, cancellationToken);

            // A job waiting for its payment is built once the payment arrives (TenantProvisioningPaymentReceivedHandler moves it
            // to Pending), never because somebody ran it.
            if (job is null || job.IsTerminal || job.Status == TenantProvisioningStatus.AwaitingPayment)
            {
                claim = new Claim(job, SubscriptionsTelemetry.ProvisioningSkipped);

                return;
            }

            // A site exists for as long as its subscription. One built after its subscription ended runs with nothing left to
            // suspend it, since the transition that ended the subscription found no site. A site that is already there is not
            // given up as never created: it is recorded, which suspends it.
            var subscriptionEnded = TenantProvisioningPaymentRelease.HaveEnded(await followUp.FindSubscriptionsAsync(job, cancellationToken), _clock.UtcNow);

            if (subscriptionEnded && await followUp.InspectSiteAsync(job, cancellationToken) == SoldSiteState.NotSetUp)
            {
                TenantProvisioningPaymentRelease.MarkSubscriptionEnded(job, _clock.UtcNow);
                claim = new Claim(job, SubscriptionsTelemetry.ProvisioningAbandoned);
            }
            else
            {
                job.Status = TenantProvisioningStatus.Running;
                job.AttemptCount++;

                // The next attempt is scheduled before the work starts, so a process that dies mid-setup still leaves
                // a job that becomes due again rather than one stuck in Running forever.
                job.NextAttemptUtc = _clock.UtcNow.Add(GetBackOff(job.AttemptCount));
                claim = new Claim(job, Refusal: null);
            }

            await jobStore.UpdateAsync(job, cancellationToken);

            // Committed now rather than at the end of the scope. Setting up a tenant takes long enough that the
            // process can die in the middle of it, and a claim that only existed in memory would leave the job
            // looking never-attempted, to be picked up again and again by every node.
            await session.SaveChangesAsync(cancellationToken);
        });

        return claim;
    }

    // Saves what came of the attempt, before anybody is told of it, in a unit of work of its own too. The attempt used to be
    // saved with the session that claimed the job: the claim's commit made it forget the job, a query during the setup made
    // it track another copy, and saving the first one threw once the site already existed.
    private async Task<RecordedOutcome> RecordAsync(AttemptResult result, CancellationToken cancellationToken)
    {
        var tried = new SaveState();

        try
        {
            return await SaveOutcomeAsync(result, tried, cancellationToken);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            _logger.LogError(exception, "The outcome of attempt {Attempt} for the provisioning job '{JobId}' could not be saved. Saving it is tried again.", result.Attempt, result.JobId);
        }

        try
        {
            // A conflict, such as a payment that renews the subscription at the same moment, is gone now.
            return await SaveOutcomeAsync(result, tried, cancellationToken);
        }
        catch (Exception exception) when (tried.IsCreated && exception is not OperationCanceledException)
        {
            _logger.LogError(exception, "The tenant for the provisioning job '{JobId}' was created but it could not be recorded with its subscription entitlement.", result.JobId);
        }

        // The site is never closed as created without its subscription, which could then not suspend it. The job says why it
        // is still open, and the next attempt finds the site and links it.
        return await SaveOutcomeAsync(result with { Failure = UnrecordedSites.Error, Next = AfterFailure.SiteExists, IsUnrecorded = true }, tried, cancellationToken);
    }

    private async Task<RecordedOutcome> SaveOutcomeAsync(AttemptResult result, SaveState tried, CancellationToken cancellationToken)
    {
        RecordedOutcome outcome = null;

        await InOwnScopeAsync(async (jobStore, followUp, session) =>
        {
            var job = await jobStore.FindByIdAsync(result.JobId, cancellationToken)
                ?? throw new InvalidOperationException($"The provisioning job '{result.JobId}' no longer exists.");
            var isOwn = job.AttemptCount == result.Attempt;

            // The first try was saved, and only what followed it failed.
            if (isOwn && job.IsTerminal && job.Status == tried.Status)
            {
                outcome = new RecordedOutcome(job, tried.Failure, tried.SubscriptionEnded, IsRecorded: true);

                return;
            }

            // Orchard starts the new site once it is saved as finished, and an error there fails a setup whose site exists.
            var failure = result.Failure is not null &&
                !result.IsUnrecorded &&
                await followUp.InspectSiteAsync(job, cancellationToken) == SoldSiteState.CreatedByJob
                    ? null
                    : result.Failure;

            tried.IsCreated |= failure is null;

            // The setup can outlive this attempt's lock, and another attempt have the job, or have closed it. A site that
            // exists is recorded all the same; a failure is recorded only on a job that is still this attempt's.
            if (job.Status == TenantProvisioningStatus.Succeeded || (failure is not null && (job.IsTerminal || !isOwn)))
            {
                outcome = new RecordedOutcome(job, failure, SubscriptionEnded: false, IsRecorded: false);

                return;
            }

            job.FeatureProfile = result.FeatureProfile;

            // What billing left the site in when it suspended it during an earlier try, which was not saved. It tells billing's
            // disable from a person's, and billing switches a site on again only while the job names that version.
            job.SuspendedTenantVersionId = tried.SuspendedTenantVersionId ?? job.SuspendedTenantVersionId;

            if (failure is null)
            {
                Complete(job, _clock.UtcNow);
            }
            else
            {
                Fail(job, failure, result, _clock.UtcNow);
            }

            await jobStore.UpdateAsync(job, cancellationToken);

            tried.Status = job.Status;
            tried.Failure = failure;

            if (failure is null)
            {
                await followUp.GrantEntitlementAsync(job, cancellationToken);
                tried.SuspendedTenantVersionId = job.SuspendedTenantVersionId;

                // Read now, not when the job was claimed: a payment or an expiry can have changed it during the setup.
                tried.SubscriptionEnded = TenantProvisioningPaymentRelease.HaveEnded(await followUp.FindSubscriptionsAsync(job, cancellationToken), _clock.UtcNow);
            }

            await session.SaveChangesAsync(cancellationToken);

            // A handler told of the subscription can fail on the database, which is logged and cancels this session.
            job = await jobStore.FindByIdAsync(result.JobId, cancellationToken);

            if (job?.Status != tried.Status)
            {
                throw new InvalidOperationException($"The provisioning job '{result.JobId}' was not saved.");
            }

            outcome = new RecordedOutcome(job, failure, tried.SubscriptionEnded, IsRecorded: true);
        });

        return outcome;
    }

    // In a child of the current shell scope, as in production, or with this service's own session outside a shell.
    private Task InOwnScopeAsync(Func<ITenantProvisioningJobStore, TenantProvisioningFollowUp, ISession, Task> work)
        => ShellScope.Current is null
            ? work(_jobStore, _followUp, _session)
            : ShellScope.UsingChildScopeAsync(scope => work(
                scope.ServiceProvider.GetRequiredService<ITenantProvisioningJobStore>(),
                scope.ServiceProvider.GetRequiredService<TenantProvisioningFollowUp>(),
                scope.ServiceProvider.GetRequiredService<ISession>()));

    private static void Complete(TenantProvisioningJob job, DateTime now)
    {
        job.Status = TenantProvisioningStatus.Succeeded;
        job.CompletedUtc = now;
        job.NextAttemptUtc = null;
        job.LastError = null;
        job.SiteUrl = BuildSiteUrl(job);

        // The password was only needed to create the administrator. Keeping it afterwards means holding
        // a customer's secret for the life of the record for no reason.
        job.ProtectedAdminPassword = null;
    }

    // Records why the attempt failed, and what becomes of the job.
    private void Fail(TenantProvisioningJob job, string failure, AttemptResult result, DateTime now)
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

        if (result.Next == AfterFailure.WaitForPerson ||
            (result.Next == AfterFailure.Retry && (IsBlockedByLeftover(job) || string.IsNullOrWhiteSpace(job.FeatureProfile))))
        {
            // A tenant of the same name that this job didn't create is a person's to remove, and nothing a retry can
            // fix. The check isn't counted as an attempt, so the job is never abandoned for it and keeps the password,
            // and "remove it under Tenants, then retry" still works; it is checked again every hour meanwhile. A plan that
            // names no feature profile, or one that doesn't exist, is a person's to fix the same way, and so is every other
            // rule a site bought before the rule existed breaks: the customer paid, and nothing was tried yet.
            job.AttemptCount = Math.Max(0, job.AttemptCount - 1);
            job.NextAttemptUtc = now + _leftoverRecheck;
            job.Status = TenantProvisioningStatus.Failed;
        }
        else if (job.AttemptCount >= MaxAttempts)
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

    // Whether the job's site name is held by an uninitialized tenant this job didn't create: the leftover of another
    // purchase, or of one made before jobs were recorded on the tenant.
    private bool IsBlockedByLeftover(TenantProvisioningJob job)
        => _shellHost.TryGetSettings(job.TenantName, out var existing) &&
            existing.IsUninitialized() &&
            !string.Equals(existing[SubscriptionConstants.ProvisioningJobSetting], job.ItemId, StringComparison.Ordinal);

    // Returns why the site was not created, or a null error when it was, and what becomes of the job then.
    private async Task<(string Error, AfterFailure Next)> SetupAsync(TenantProvisioningJob job, CancellationToken cancellationToken)
    {
        switch (await _followUp.InspectSiteAsync(job, cancellationToken))
        {
            case SoldSiteState.CreatedByJob:
                return (null, AfterFailure.Retry);

            case SoldSiteState.Disabled:
                return ($"The site '{job.TenantName}' was created, but it is disabled. Check the site under Tenants. If it is meant to run, enable it there, and the job records it.", AfterFailure.SiteExists);

            case SoldSiteState.Unproven:
                return ($"The site '{job.TenantName}' is set up, but nothing shows that this job finished it. Check the site under Tenants. If it is this customer's site, use 'Mark as created' once the job is abandoned. If it isn't, remove it, then retry, or create the site by hand once the job is abandoned.", AfterFailure.SiteExists);
        }

        // A name taken between checkout and provisioning is the one collision that survives the pre-payment
        // check. It cannot be resolved automatically without renaming the customer's site behind their back.
        //
        // An *uninitialized* shell of the same name is a different thing entirely: it is what a failed setup
        // leaves behind in this process, since setup registers the tenant before it creates anything. Reading
        // that as "taken" made every retry fail for a reason invented by the previous attempt, so a job that
        // failed once could never succeed and burned its attempts until it was abandoned — with the customer
        // already charged. Only a tenant this job saved is its own residue: one another buyer's job saved, or one saved
        // before jobs were recorded on the tenant, is somebody else's, and taking it over would hand this buyer its tenant id.
        if (_shellHost.TryGetSettings(job.TenantName, out var existing) &&
            (!existing.IsUninitialized() || !string.Equals(existing[SubscriptionConstants.ProvisioningJobSetting], job.ItemId, StringComparison.Ordinal)))
        {
            // A leftover waits for a person too, which the caller tells from the tenant itself.
            return (existing.IsUninitialized()
                ? $"The site name '{job.TenantName}' is already in use by a tenant this job didn't create. If it is left over from another purchase, remove it under Tenants, then retry."
                : $"The site name '{job.TenantName}' is already in use.", AfterFailure.Retry);
        }

        // A sold site without a feature profile lets its buyer enable any feature the host has, including the ones
        // that reach the host itself, so it is never created. One whose checkout recorded none, because it was bought before
        // plans had to name one, takes the profile its plan has been given since, read again on every attempt.
        var profileNamedSince = await _rulesProvider.GetFeatureProfileNamedSinceAsync(job.CheckoutSessionId, cancellationToken);
        var requestedProfile = profileNamedSince ?? job.FeatureProfile;

        if (string.IsNullOrWhiteSpace(requestedProfile))
        {
            return ("The site has no feature profile, so it was not created. Choose a feature profile on the plan's tenant onboarding and publish it, then retry.", AfterFailure.WaitForPerson);
        }

        var recipes = await _setupService.GetSetupRecipesAsync();

        if (!recipes.Any())
        {
            return ("No setup recipes are available.", AfterFailure.WaitForPerson);
        }

        // The plan's recipe or nothing: falling back to another recipe would build a site the operator never offered.
        var recipe = recipes.FirstOrDefault(candidate => string.Equals(candidate.Name, job.RecipeName, StringComparison.Ordinal));

        if (recipe is null)
        {
            return ($"The setup recipe '{job.RecipeName}' is not available, so the site was not created.", AfterFailure.WaitForPerson);
        }

        // The recipe is compared with the one the plan named when it was bought, never with the job's own: a job
        // recorded before the rule with a recipe the buyer chose, which exists on the host, must not be built with it.
        var planRecipe = await _rulesProvider.GetPlanRecipeNameAsync(job.CheckoutSessionId, cancellationToken);

        if (string.IsNullOrEmpty(planRecipe))
        {
            return ("The recipe the plan named can't be found on the checkout this site was bought with, so the site was not created.", AfterFailure.WaitForPerson);
        }

        // Checked again here, so a purchase recorded before a rule existed can't create a site on a reserved prefix,
        // the operator's own host, another recipe, or a feature profile that no longer exists.
        var rules = await _rulesProvider.GetRulesAsync(planRecipe, cancellationToken);
        var errors = await _rulesProvider.ValidateAsync(
            new TenantPurchaseRequest
            {
                TenantName = job.TenantName,
                Prefix = job.Prefix,
                Domains = job.Domains ?? [],
                RecipeName = job.RecipeName,
                FeatureProfile = requestedProfile,
                OwnerId = job.OwnerId,
            },
            rules,
            _shellHost.GetAllSettings() ?? [],
            ignoreTenant: job.TenantName,
            cancellationToken: cancellationToken);

        if (errors.Count > 0)
        {
            return ("The site's address is not allowed by the store's onboarding rules (" +
                string.Join(", ", errors.Select(error => $"{error.Field}: {error.Code}")) +
                "), so it was not created. Correct the job, or the onboarding settings, then retry.", AfterFailure.WaitForPerson);
        }

        var featureProfile = await ResolvePlanFeatureProfileAsync(job, profileNamedSince, rules, cancellationToken);

        if (featureProfile is null)
        {
            return ("The site's feature profile isn't the one its plan named, or the plan's can't be read from the checkout, so the site was not created.", AfterFailure.WaitForPerson);
        }

        // Recorded only now that it is known to exist: a job without one waits for a person and is never abandoned.
        job.FeatureProfile = requestedProfile;

        var adminPassword = UnprotectAdminPassword(job);

        var onboarding = await _siteService.GetSettingsAsync<SubscriptionOnboardingSettings>();

        using var shellSettings = await CreateShellSettingsAsync(job, onboarding, existing, featureProfile);

        // Saved before setup runs, with its prefix or host, a secret and the plan's recipe. Orchard's setup reloads the
        // tenant from storage when it fails, and a tenant that was never saved reloads with no prefix and no host: it then
        // answered for the store's own root URL with the setup wizard, and with no secret the wizard asked for no token.
        await _shellHost.UpdateShellSettingsAsync(shellSettings);

        // Setup marks the settings it is given as initializing, which is what keeps an early request to the new site from
        // building a shell for it. The shell host reloads the tenant when it is saved, so the copy built here is not the one
        // it holds; setup runs on the registered one, as the tenant hierarchy's does.
        var registered = _shellHost.TryGetSettings(job.TenantName, out var held) ? held : shellSettings;

        var setupContext = new SetupContext
        {
            ShellSettings = registered,
            EnabledFeatures = [],
            Errors = new Dictionary<string, string>(),
            Recipe = recipe,
            Properties = new Dictionary<string, object>
            {
                { SetupConstants.SiteName, string.IsNullOrEmpty(job.TenantTitle) ? job.TenantName : job.TenantTitle },
                { SetupConstants.AdminUsername, job.AdminUsername },
                { SetupConstants.AdminEmail, job.AdminEmail },
                { SetupConstants.AdminPassword, adminPassword },
                { SetupConstants.SiteTimeZone, _clock.GetSystemTimeZone() },
                { SetupConstants.DatabaseProvider, shellSettings["DatabaseProvider"] },
                { SetupConstants.DatabaseConnectionString, shellSettings["ConnectionString"] },
                { SetupConstants.DatabaseTablePrefix, shellSettings["TablePrefix"] },
                { SetupConstants.DatabaseSchema, shellSettings["Schema"] },
            },
        };

        // Proves later that this setup finished the site, and not a person with the setup wizard, who leaves the job's id on
        // the tenant too. It is set in memory only: Orchard saves these settings once the site is complete, and reloads the
        // tenant from storage when the setup fails.
        registered[SubscriptionConstants.SetUpByJobSetting] = job.ItemId;

        await _setupService.SetupAsync(setupContext);

        return (setupContext.Errors.Count == 0
            ? null
            : string.Join("; ", setupContext.Errors.Select(error => $"{error.Key}: {error.Value}")), AfterFailure.Retry);
    }

    // The profile the tenant gets is the plan's, read from the checkout as the recipe is, never the job's alone; and it is
    // written as the catalog's own key, which is how Orchard Core finds it. Null when the job's and the plan's differ.
    private async Task<string> ResolvePlanFeatureProfileAsync(TenantProvisioningJob job, string profileNamedSince, TenantPurchaseRules rules, CancellationToken cancellationToken)
    {
        var planProfile = TenantPurchaseValidator.ResolveFeatureProfile(
            profileNamedSince ?? await _rulesProvider.GetPlanFeatureProfileAsync(job.CheckoutSessionId, cancellationToken),
            rules.KnownFeatureProfiles);
        var jobProfile = TenantPurchaseValidator.ResolveFeatureProfile(profileNamedSince ?? job.FeatureProfile, rules.KnownFeatureProfiles);

        return planProfile is not null && string.Equals(planProfile, jobProfile, StringComparison.Ordinal) ? planProfile : null;
    }

    private async Task<ShellSettings> CreateShellSettingsAsync(TenantProvisioningJob job, SubscriptionOnboardingSettings onboarding, ShellSettings leftOver, string featureProfile)
    {
        var settings = _shellSettingsManager
            .CreateDefaultSettings()
            .AsUninitialized()
            .AsDisposable();

        settings.Name = job.TenantName;
        settings.RequestUrlPrefix = job.Prefix;
        settings.RequestUrlHost = job.Domains is { Length: > 0 } ? string.Join(',', job.Domains) : null;

        // A retry keeps the identity of the tenant the previous attempt of this job saved; the job is recorded on the tenant,
        // so no other job takes it over.
        // The id is kept in the tenant's own settings, not its configuration, which the indexer writes; Orchard fills it from
        // the first version id it is given, so the leftover's id is given first and the shell host's new version follows.
        if (!string.IsNullOrEmpty(leftOver?.TenantId))
        {
            settings.VersionId = leftOver.TenantId;
        }

        settings[SubscriptionConstants.ProvisioningJobSetting] = job.ItemId;

        // Orchard's setup wizard asks for a token signed with this secret, so the tenant left behind by a failed setup can
        // only be finished by the host, and the recipe is the plan's.
        settings["Secret"] = Guid.NewGuid().ToString();
        settings["RecipeName"] = job.RecipeName;

        settings["FeatureProfile"] = featureProfile;

        // Setup refuses outright without a database provider, and the host's defaults do not necessarily
        // carry one, so the operator's onboarding settings decide it — falling back to the provider that
        // needs nothing configured. Without this a site could be sold and paid for but never created.
        if (string.IsNullOrEmpty(settings["DatabaseProvider"]))
        {
            settings["DatabaseProvider"] = onboarding.GetDatabaseProviderOrDefault();

            var connectionString = new StoredSecret(onboarding.ProtectedConnectionString, onboarding.ConnectionStringSecretName);

            if (connectionString.IsSet)
            {
                settings["ConnectionString"] = await ReadConnectionStringAsync(connectionString);
            }

            if (!string.IsNullOrWhiteSpace(onboarding.Schema))
            {
                settings["Schema"] = onboarding.Schema.Trim();
            }
        }

        // Sites that share one database need to be kept apart, and nobody is around to invent a prefix for
        // a self-service purchase. A file-per-site provider needs none, and giving it one only makes the
        // table names odd.
        if (string.IsNullOrEmpty(settings["TablePrefix"]) &&
            !string.Equals(settings["DatabaseProvider"], "Sqlite", StringComparison.OrdinalIgnoreCase))
        {
            // The purchase validator refuses a name whose derived prefix another site already uses, so the prefix is
            // unique across the installation.
            settings["TablePrefix"] = TenantPurchaseValidator.BuildTablePrefix(job.TenantName);
        }

        return settings;
    }

    // The password reaches the job data-protected. A failure to unprotect it (a rotated key ring, for
    // example) must stop provisioning: creating the site with the protected value produces an administrator
    // who can never sign in, which is worse than not creating it at all.
    private string UnprotectAdminPassword(TenantProvisioningJob job)
    {
        if (string.IsNullOrEmpty(job.ProtectedAdminPassword))
        {
            throw new InvalidOperationException("The provisioning job did not capture an administrator password.");
        }

        try
        {
            return _dataProtectionProvider.UnprotectSetting(SubscriptionConstants.ProtectorPurposes.TenantOnboardingStep, job.ProtectedAdminPassword);
        }
        catch (CryptographicException exception)
        {
            throw new InvalidOperationException("The administrator password could not be unprotected. The site was not created.", exception);
        }
    }

    private async Task<string> ReadConnectionStringAsync(StoredSecret connectionString)
    {
        try
        {
            return await _serviceProvider.ReadRequiredSecretAsync(SubscriptionConstants.ProtectorPurposes.OnboardingConnectionString, connectionString, _logger);
        }
        catch (CryptographicException exception)
        {
            throw new InvalidOperationException("The connection string for new sites could not be read. Enter it again, or choose its secret again, under the tenant onboarding settings. The site was not created.", exception);
        }
    }

    private static TimeSpan GetBackOff(int attemptCount)
        => attemptCount switch
        {
            <= 1 => TimeSpan.FromMinutes(2),
            2 => TimeSpan.FromMinutes(10),
            3 => TimeSpan.FromMinutes(30),
            _ => TimeSpan.FromHours(2),
        };

    private static string BuildSiteUrl(TenantProvisioningJob job)
    {
        if (job.Domains is { Length: > 0 })
        {
            return $"https://{job.Domains[0]}/{job.Prefix}".TrimEnd('/');
        }

        return string.IsNullOrEmpty(job.Prefix) ? null : "/" + job.Prefix;
    }

    // What becomes of a job after an attempt that failed.
    private enum AfterFailure
    {
        // The setup ran and failed, or the name was taken: another attempt may work, up to the last one.
        Retry,

        // The site was refused before anything was set up, for the plan, the recipe or the onboarding rules. Only a person can
        // change that, so the job waits without counting its attempts.
        WaitForPerson,

        // The site exists. A person can change what keeps it from being recorded, or a later attempt can record it. The
        // attempts are counted, also without a feature profile, so the job reaches the state a person can close it in.
        SiteExists,
    }

    // The job taken for an attempt, or why it was not: the outcome to report.
    private sealed record Claim(TenantProvisioningJob Job, string Refusal);

    // What came of the setup of one attempt: no failure when the site was created.
    private sealed record AttemptResult(string JobId, int Attempt, string FeatureProfile, string Failure, AfterFailure Next)
    {
        // The site was created, but could not be recorded.
        public bool IsUnrecorded { get; init; }
    }

    // What an earlier try to save the same outcome came to.
    private sealed class SaveState
    {
        public TenantProvisioningStatus? Status { get; set; }

        public string Failure { get; set; }

        // The site exists, also when its setup reported an error.
        public bool IsCreated { get; set; }

        public bool SubscriptionEnded { get; set; }

        public string SuspendedTenantVersionId { get; set; }
    }

    // The job as it is saved, why the attempt failed, whether the subscription of a created site has ended, and whether this
    // attempt is what the job records.
    private sealed record RecordedOutcome(TenantProvisioningJob Job, string Failure, bool SubscriptionEnded, bool IsRecorded);
}

using System.Diagnostics;
using System.Security.Cryptography;
using CrestApps.OrchardCore.Core.Security;
using CrestApps.OrchardCore.Diagnostics;
using CrestApps.OrchardCore.Subscriptions.Core.Models;
using CrestApps.OrchardCore.Subscriptions.Core.Telemetry;
using CrestApps.OrchardCore.Subscriptions.Models;
using CrestApps.OrchardCore.Subscriptions.Services;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.Extensions.Logging;
using OrchardCore.Abstractions.Setup;
using OrchardCore.Environment.Shell;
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
    private static readonly TimeSpan _lockTimeout = TimeSpan.FromSeconds(5);
    private static readonly TimeSpan _lockExpiration = TimeSpan.FromMinutes(15);

    private readonly ISiteService _siteService;
    private readonly IShellHost _shellHost;
    private readonly IShellSettingsManager _shellSettingsManager;
    private readonly ISetupService _setupService;
    private readonly IDataProtectionProvider _dataProtectionProvider;
    private readonly IDistributedLock _distributedLock;
    private readonly IServiceProvider _serviceProvider;
    private readonly IClock _clock;
    private readonly ILogger _logger;
    private readonly ITenantPurchaseRulesProvider _rulesProvider;
    private readonly TenantProvisioningFollowUp _followUp;
    private readonly TenantProvisioningRecorder _recorder;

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
        _siteService = siteService;
        _shellHost = shellHost;
        _shellSettingsManager = shellSettingsManager;
        _setupService = setupService;
        _dataProtectionProvider = dataProtectionProvider;
        _distributedLock = distributedLock;
        _serviceProvider = serviceProvider;
        _clock = clock;
        _logger = logger;
        _recorder = new TenantProvisioningRecorder(jobStore, followUp, session, shellHost, clock, logger);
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

        var claim = await _recorder.ClaimAsync(jobId, cancellationToken);

        if (claim.Refusal is not null)
        {
            telemetry.SetOutcome(claim.Refusal);

            if (claim.IsEventOwed)
            {
                await _recorder.RaiseAsync(claim.Job);
            }

            return claim.Job?.Status ?? TenantProvisioningStatus.Abandoned;
        }

        var job = claim.Job;

        telemetry.AddMetricTag(SubscriptionsTelemetry.AttemptTag, Math.Clamp(job.AttemptCount, 1, TenantProvisioningRecorder.MaxAttempts));

        string failure;
        var next = ProvisioningNext.Retry;

        try
        {
            (failure, next) = await SetupAsync(job, cancellationToken);
        }
        catch (OperationCanceledException exception) when (cancellationToken.IsCancellationRequested)
        {
            telemetry.Fail(exception);

            // Preserve cancellation semantics; the job stays claimable and is retried. A timeout of something the setup
            // called is no such cancellation: it is recorded like any other error, and the site can exist by then.
            throw;
        }
        catch (Exception exception)
        {
            telemetry.Fail(exception);
            _logger.LogError(exception, "Failed to provision the tenant '{TenantName}' for job '{JobId}'.", job.TenantName, job.ItemId);

            // The log has an error nobody expected. The job tells staff, the assistant and workflows where to find it.
            failure = exception is SiteSetupException ? exception.Message : $"An unexpected error stopped the setup. The log has it, with the job's id '{jobId}'.";

            if (IsWaiting(job))
            {
                // The rules could not be read, such as when the database didn't answer. The site was refused before, so it goes on
                // waiting for a person, who still sees what to correct. It can be corrected by now, so they are told of the error too.
                failure = $"This site was refused before: {job.LastRefusal} Checking it again failed. The log has that error, with the job's id '{jobId}'.";
                next = ProvisioningNext.KeepWaiting;
            }
        }

        var outcome = await _recorder.RecordAsync(new ProvisioningResult(jobId, job.AttemptCount, job.FeatureProfile, failure, next));

        if (outcome.Failure is null)
        {
            telemetry.SetOutcome(SubscriptionsTelemetry.ProvisioningSucceeded);
            SubscriptionsLog.TenantProvisioned(_logger, jobId, job.AttemptCount, telemetry.Elapsed.TotalSeconds);

            // An earlier attempt left the site, or this one's setup reported an error although it finished it.
            if (outcome.IsRecorded && (next == ProvisioningNext.SiteExists || failure is not null))
            {
                SubscriptionsLog.TenantRecovered(_logger, jobId, job.TenantName, _followUp.DescribeProof(outcome.Job));
            }
        }
        else
        {
            telemetry.Activity?.SetStatus(ActivityStatusCode.Error, "The site could not be created.");
            telemetry.SetOutcome(outcome.Job.Status == TenantProvisioningStatus.Abandoned
                ? SubscriptionsTelemetry.ProvisioningAbandoned
                : SubscriptionsTelemetry.ProvisioningFailed);
        }

        if (outcome.IsEventOwed)
        {
            await _recorder.RaiseAsync(outcome.Job);
        }

        return outcome.Job.Status;
    }

    // Returns why the site was not created, or a null error when it was, and what becomes of the job then.
    private async Task<(string Error, ProvisioningNext Next)> SetupAsync(TenantProvisioningJob job, CancellationToken cancellationToken)
    {
        if (_followUp.Children is { CanSell: false })
        {
            return ("This site can't create sites: only the Default tenant and a parent tenant can. Make it a parent tenant under 'Tenant hierarchy' in the Default tenant, then retry.", ProvisioningNext.WaitForPerson);
        }

        switch (await _followUp.InspectSiteAsync(job, cancellationToken))
        {
            case SoldSiteState.CreatedByJob:
                return (null, ProvisioningNext.SiteExists);

            case SoldSiteState.Disabled:
                return (UnrecordedSites.GetDisabledError(job.TenantName), IsWaiting(job) ? ProvisioningNext.WaitForPerson : ProvisioningNext.SiteExists);

            case SoldSiteState.Unproven:
                return SiteUnproven(job);
        }

        return _followUp.Children is { IsAvailable: true } children
            ? await SetupChildAsync(children, job, cancellationToken)
            : await SetupTenantAsync(job, cancellationToken);
    }

    // The Default tenant sets up an ordinary tenant itself.
    private async Task<(string Error, ProvisioningNext Next)> SetupTenantAsync(TenantProvisioningJob job, CancellationToken cancellationToken)
    {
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
            return NameTaken(job, existing);
        }

        // A sold site without a feature profile lets its buyer enable any feature the host has, including the ones
        // that reach the host itself, so it is never created. One whose checkout recorded none, because it was bought before
        // plans had to name one, takes the profile its plan has been given since, read again on every attempt.
        var profileNamedSince = await _rulesProvider.GetFeatureProfileNamedSinceAsync(job.CheckoutSessionId, cancellationToken);
        var requestedProfile = profileNamedSince ?? job.FeatureProfile;

        if (string.IsNullOrWhiteSpace(requestedProfile))
        {
            return ("The site has no feature profile, so it was not created. Choose a feature profile on the plan's tenant onboarding and publish it, then retry.", ProvisioningNext.WaitForPerson);
        }

        var recipes = await _setupService.GetSetupRecipesAsync();

        if (!recipes.Any())
        {
            return ("No setup recipes are available.", ProvisioningNext.WaitForPerson);
        }

        // The plan's recipe or nothing: falling back to another recipe would build a site the operator never offered.
        var recipe = recipes.FirstOrDefault(candidate => string.Equals(candidate.Name, job.RecipeName, StringComparison.Ordinal));

        if (recipe is null)
        {
            return ($"The setup recipe '{job.RecipeName}' is not available, so the site was not created.", ProvisioningNext.WaitForPerson);
        }

        // The recipe is compared with the one the plan named when it was bought, never with the job's own: a job
        // recorded before the rule with a recipe the buyer chose, which exists on the host, must not be built with it.
        var planRecipe = await _rulesProvider.GetPlanRecipeNameAsync(job.CheckoutSessionId, cancellationToken);

        if (string.IsNullOrEmpty(planRecipe))
        {
            return ("The recipe the plan named can't be found on the checkout this site was bought with, so the site was not created.", ProvisioningNext.WaitForPerson);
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
                "), so it was not created. Correct the job, or the onboarding settings, then retry.", ProvisioningNext.WaitForPerson);
        }

        var featureProfile = await ResolvePlanFeatureProfileAsync(job, profileNamedSince, rules, cancellationToken);

        if (featureProfile is null)
        {
            return ("The site's feature profile isn't the one its plan named, or the plan's can't be read from the checkout, so the site was not created.", ProvisioningNext.WaitForPerson);
        }

        // Every rule allows the site, so whatever fails from here on isn't a refusal.
        job.EndWait();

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
            : string.Join("; ", setupContext.Errors.Select(error => $"{error.Key}: {error.Value}")), ProvisioningNext.Retry);
    }

    // A parent tenant sells child tenants. The hierarchy holds them to the parent's policy, so the rules of the Default tenant for
    // names, prefixes and hosts don't apply, and it finds the child tenant an earlier attempt began.
    private async Task<(string Error, ProvisioningNext Next)> SetupChildAsync(SoldChildTenants children, TenantProvisioningJob job, CancellationToken cancellationToken)
    {
        var planRecipe = await _rulesProvider.GetPlanRecipeNameAsync(job.CheckoutSessionId, cancellationToken);

        if (string.IsNullOrEmpty(planRecipe) || !string.Equals(planRecipe, job.RecipeName, StringComparison.Ordinal))
        {
            return ("The setup recipe isn't the one the plan named when this site was bought, so the site was not created.", ProvisioningNext.WaitForPerson);
        }

        var plan = await _rulesProvider.GetSoldPlanAsync(job.CheckoutSessionId, cancellationToken);
        job.FeatureProfile = plan?.FeatureProfile;

        return await children.BuildAsync(job, plan, cancellationToken);
    }

    // Whether the job waited for a person before this attempt. Staff can create its site by hand meanwhile, and it goes on waiting
    // for them to close it then: retried like any other job, it couldn't be closed before its last attempt.
    private static bool IsWaiting(TenantProvisioningJob job)
        => job.WaitingForPersonSinceUtc is not null;

    // What becomes of a job whose site was finished by somebody.
    private static (string Error, ProvisioningNext Next) SiteUnproven(TenantProvisioningJob job)
    {
        var found = $"The site '{job.TenantName}' is set up, but nothing shows that this job finished it. Check the site under Tenants.";

        return IsWaiting(job)
            ? ($"{found} If it is this customer's site, use 'Mark as created'. If it isn't, remove it, then retry.", ProvisioningNext.WaitForPerson)
            : ($"{found} If it is this customer's site, use 'Mark as created' once the job is abandoned. If it isn't, remove it, then retry, or create the site by hand once the job is abandoned.", ProvisioningNext.SiteExists);
    }

    // What becomes of a job whose site name another tenant has.
    private static (string Error, ProvisioningNext Next) NameTaken(TenantProvisioningJob job, ShellSettings existing)
    {
        if (existing.IsUninitialized())
        {
            return ($"The site name '{job.TenantName}' is already in use by a tenant this job didn't create. If it is left over from another purchase, remove it under Tenants, then retry.", ProvisioningNext.WaitForPerson);
        }

        // One without a feature profile is never abandoned, so a person has to look at it too.
        return IsWaiting(job) || string.IsNullOrWhiteSpace(job.FeatureProfile)
            ? ($"The site name '{job.TenantName}' is already in use. If you created this customer's site by hand, use 'Mark as created'.", ProvisioningNext.WaitForPerson)
            : ($"The site name '{job.TenantName}' is already in use.", ProvisioningNext.Retry);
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
            throw new SiteSetupException("The provisioning job did not capture an administrator password.");
        }

        try
        {
            return _dataProtectionProvider.UnprotectSetting(SubscriptionConstants.ProtectorPurposes.TenantOnboardingStep, job.ProtectedAdminPassword);
        }
        catch (CryptographicException exception)
        {
            throw new SiteSetupException("The administrator password could not be unprotected. The site was not created.", exception);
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
            throw new SiteSetupException("The connection string for new sites could not be read. Enter it again, or choose its secret again, under the tenant onboarding settings. The site was not created.", exception);
        }
    }
}

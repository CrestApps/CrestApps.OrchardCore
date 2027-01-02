using CrestApps.OrchardCore.Subscriptions.Core;
using CrestApps.OrchardCore.Subscriptions.Core.Services;
using CrestApps.OrchardCore.Subscriptions.Models;
using CrestApps.OrchardCore.Subscriptions.Services;
using CrestApps.OrchardCore.TenantHierarchy.Models;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using OrchardCore;
using OrchardCore.ContentManagement;
using OrchardCore.Environment.Shell;
using OrchardCore.Environment.Shell.Models;
using OrchardCore.Environment.Shell.Scope;

namespace CrestApps.OrchardCore.Subscriptions.Services;

/// <summary>
/// Keeps a purchased site running for as long as its subscription is current, and takes it out of service
/// when the subscription is not.
/// </summary>
/// <remarks>
/// A site that keeps serving after the customer stops paying is the expensive failure in selling hosted
/// sites: it costs the owner real money indefinitely and nobody notices until a bill arrives.
///
/// The site is <em>disabled</em>, never removed. A disabled tenant stops serving immediately but keeps every
/// byte of the customer's data, so somebody who pays a late invoice gets their site back exactly as it was.
/// Deleting it would make a billing lapse indistinguishable from a decision to destroy a customer's work,
/// and nothing here is confident enough to make that call.
/// </remarks>
public sealed class TenantSubscriptionEntitlementApplier : ISubscriptionEntitlementApplier
{
    // Where Orchard Core reads the feature profile of a tenant.
    private const string FeatureProfileSetting = "FeatureProfile";

    private readonly IShellHost _shellHost;
    private readonly IShellSettingsManager _shellSettingsManager;
    private readonly ShellSettings _shellSettings;
    private readonly ITenantProvisioningJobStore _jobStore;
    private readonly ILogger _logger;
    private readonly SoldChildTenants _children;
    private readonly SubscriptionPlanReader _plans;

    /// <summary>
    /// Initializes a new instance of the <see cref="TenantSubscriptionEntitlementApplier"/> class.
    /// </summary>
    /// <param name="shellHost">The shell host used to read and update the tenant's state.</param>
    /// <param name="shellSettingsManager">The settings manager that tells how a tenant is stored, and saves its settings under a version chosen here.</param>
    /// <param name="shellSettings">The settings of the tenant this code runs on.</param>
    /// <param name="jobStore">The provisioning jobs, which tell which site a subscription bought.</param>
    /// <param name="logger">The logger.</param>
    /// <param name="children">The child tenants a parent tenant sells.</param>
    /// <param name="plans">Reads the plan a subscriber changed to.</param>
    public TenantSubscriptionEntitlementApplier(
        IShellHost shellHost,
        IShellSettingsManager shellSettingsManager,
        ShellSettings shellSettings,
        ITenantProvisioningJobStore jobStore,
        ILogger<TenantSubscriptionEntitlementApplier> logger,
        SoldChildTenants children = null,
        SubscriptionPlanReader plans = null)
    {
        _shellHost = shellHost;
        _shellSettingsManager = shellSettingsManager;
        _shellSettings = shellSettings;
        _jobStore = jobStore;
        _logger = logger;
        _children = children;
        _plans = plans;
    }

    /// <inheritdoc/>
    public string Kind => SubscriptionConstants.EntitlementKinds.Tenant;

    /// <inheritdoc/>
    public Task ApplyAsync(SubscriptionEntitlementContext context)
        => SetStateOrForgetItAsync(context, TenantState.Running);

    /// <inheritdoc/>
    public Task RevokeAsync(SubscriptionEntitlementContext context)
        => SetStateOrForgetItAsync(context, TenantState.Disabled);

    // The settings the shell host holds are changed before they are saved, as Orchard Core's own Tenants page does. When the
    // save fails they say what was asked for while the site is stored, and runs, as it was. The next try would then find
    // nothing left to do, so the site is loaded again as it is stored.
    private async Task SetStateOrForgetItAsync(SubscriptionEntitlementContext context, TenantState state)
    {
        if (_children is { IsAvailable: true })
        {
            await SetChildStateAsync(context, state);

            return;
        }

        try
        {
            await SetStateAsync(context, state);
        }
        catch
        {
            await ForgetUnsavedStateAsync(context.Entitlement.Value);

            throw;
        }
    }

    // In a parent tenant the site is a child tenant. The hierarchy changes it, and tells what billing suspended from what a person did.
    private async Task SetChildStateAsync(SubscriptionEntitlementContext context, TenantState state)
    {
        var tenantName = context?.Entitlement?.Value;

        if (string.IsNullOrEmpty(tenantName) ||
            await FindOwnJobAsync(context, tenantName) is not { } job ||
            await _children.FindAsync(job) is not { } child)
        {
            return;
        }

        if (!string.Equals(child.Entry.TenantName, tenantName, StringComparison.OrdinalIgnoreCase) ||
            (context.Entitlement.Data is not null &&
                context.Entitlement.Data.TryGetValue(SubscriptionConstants.EntitlementData.TenantId, out var tenantId) &&
                !string.IsNullOrEmpty(tenantId) &&
                !string.Equals(tenantId, child.Entry.TenantId, StringComparison.Ordinal)))
        {
            _logger.LogWarning("A site entitlement of subscription '{SubscriptionId}' names a site that was replaced since. It was ignored.", context.Subscription?.ItemId);

            return;
        }

        var changed = await _children.SetStateAsync(child, state == TenantState.Running);

        if (changed && state == TenantState.Disabled && child.State == ChildTenantRuntimeState.Running)
        {
            TellSubscriber(context, job);
        }

        if (state == TenantState.Running && await FindChangedPlanAsync(context.Subscription) is { } plan &&
            !(string.Equals(child.Entry.Plan?.PlanId, plan.ContentItemId, StringComparison.Ordinal) &&
                string.Equals(child.Entry.Plan?.PlanVersionId, plan.ContentItemVersionId, StringComparison.Ordinal)))
        {
            await _children.SetPlanAsync(child, SoldChildTenants.CreatePlan(plan));
        }

        if (!changed)
        {
            _logger.LogWarning("The site '{TenantName}' stays suspended although subscription '{SubscriptionId}' is current, because a person suspended it.", tenantName, context.Subscription?.ItemId);
        }
    }

    // A site keeps the plan it was made with until its subscriber changes plan: an operator can have given it another since.
    private Task<ContentItem> FindChangedPlanAsync(Subscription subscription)
        => _plans is null || subscription?.PlanChangedUtc is null
            ? Task.FromResult<ContentItem>(null)
            : _plans.FindAsync(subscription.ReferenceId, subscription.ReferenceVersionId);

    // After the change is saved, so nobody is told of one that was not.
    private static void TellSubscriber(SubscriptionEntitlementContext context, TenantProvisioningJob job)
    {
        if (ShellScope.Current is null || context.Subscription is null)
        {
            return;
        }

        var subscriptionId = context.Subscription.ItemId;
        var jobId = job.ItemId;

        ShellScope.AddDeferredTask(scope => scope.ServiceProvider.GetRequiredService<SoldSiteSuspendedNotice>().SendAsync(subscriptionId, jobId));
    }

    private async Task ForgetUnsavedStateAsync(string tenantName)
    {
        try
        {
            if (_shellHost.TryGetSettings(tenantName, out var held) &&
                await _shellSettingsManager.LoadSettingsAsync(held.Name) is { } stored &&
                stored.State != held.State)
            {
                await _shellHost.ReloadShellContextAsync(stored, eventSource: false);
            }
        }
        catch (Exception exception)
        {
            _logger.LogError(exception, "Tenant '{TenantName}' could not be loaded again after its state could not be saved. Until it is, the store takes it for changed.", tenantName);
        }
    }

    private async Task SetStateAsync(SubscriptionEntitlementContext context, TenantState state)
    {
        var tenantName = context?.Entitlement?.Value;

        if (string.IsNullOrEmpty(tenantName))
        {
            return;
        }

        // Only the default tenant hosts other tenants. Running this anywhere else would try to reach shells
        // the current tenant cannot see.
        if (!_shellSettings.IsDefaultShell())
        {
            return;
        }

        if (string.Equals(tenantName, ShellSettings.DefaultShellName, StringComparison.OrdinalIgnoreCase))
        {
            // Suspending the default tenant would take the whole installation down, including the billing
            // that decided to suspend it.
            _logger.LogWarning("A subscription entitlement named the default tenant. It was ignored.");

            return;
        }

        if (!_shellHost.TryGetSettings(tenantName, out var settings))
        {
            // The site has not been created yet, or was removed. Neither is an error here: the provisioning
            // job owns creation, and a removed site has nothing to suspend.
            return;
        }

        // The entitlement acts only on a tenant its own provisioning job created. A name typed at checkout, for a site
        // that was never created because the name was taken, must not reach the tenant that already had it. The jobs are
        // looked up by the name the shell host holds: it finds a tenant without case, and the database may compare the
        // name exactly, so the entitlement's spelling missed a name sold again in another case.
        var job = await FindOwnJobAsync(context, settings.Name);

        if (job is null)
        {
            _logger.LogWarning("A tenant entitlement of subscription '{SubscriptionId}' names a tenant its provisioning job did not create. It was ignored.", context.Subscription?.ItemId);

            return;
        }

        // A site removed and sold again under the same name is another tenant, with another id.
        if (context.Entitlement.Data is not null &&
            context.Entitlement.Data.TryGetValue(SubscriptionConstants.EntitlementData.TenantId, out var tenantId) &&
            !string.IsNullOrEmpty(tenantId) &&
            !string.Equals(tenantId, settings.TenantId, StringComparison.Ordinal))
        {
            _logger.LogWarning("A tenant entitlement of subscription '{SubscriptionId}' names a tenant that was replaced since. It was ignored.", context.Subscription?.ItemId);

            return;
        }

        // An uninitialized tenant has never been set up, so enabling it would present a setup screen to
        // somebody who bought a finished site.
        if (settings.IsUninitialized())
        {
            return;
        }

        if (state == TenantState.Running && settings.IsRunning() && await FindChangedPlanAsync(context.Subscription) is { } plan)
        {
            var profile = SoldChildTenants.CreatePlan(plan).FeatureProfile;

            if (!string.Equals(settings[FeatureProfileSetting] ?? string.Empty, profile ?? string.Empty, StringComparison.Ordinal))
            {
                settings[FeatureProfileSetting] = profile;
                await _shellHost.UpdateShellSettingsAsync(settings);
            }
        }

        if (settings.State == state)
        {
            // A running site whose billing mark stayed was switched back on by hand. The mark is cleared, so a later
            // disable by the operator isn't taken for billing's and undone by the subscriber.
            if (state == TenantState.Running && !string.IsNullOrEmpty(settings[SubscriptionConstants.SuspendedBySubscriptionSetting]))
            {
                settings[SubscriptionConstants.SuspendedBySubscriptionSetting] = null;
                await _shellHost.UpdateShellSettingsAsync(settings);
            }

            return;
        }

        // Only a site billing took down, and that nobody changed since, comes back with billing. One an operator disabled
        // stays disabled, whatever the subscriber does: canceling at period end makes the agreement current, and that used to
        // switch the site back on. Orchard Core gives the settings a new version on every change, so an operator who switched
        // the site on by hand while the subscription was not current, and disabled it again later, leaves another version
        // than the one billing marked. An earlier version kept no record of what it disabled, so nothing tells a site it took
        // down from one an operator did, and both wait for the operator.
        if (state == TenantState.Running && !IsSuspendedByBilling(settings, job))
        {
            _logger.LogWarning(
                "Tenant '{TenantName}' stays disabled although subscription '{SubscriptionId}' is current: a person disabled it or changed it after billing did, or it was disabled before billing recorded what it disables. Enable it under Tenants if it should run.",
                settings.Name,
                context.Subscription?.ItemId);

            return;
        }

        if (state == TenantState.Disabled)
        {
            await SuspendAsync(settings);
            TellSubscriber(context, job);
        }
        else
        {
            settings.State = state;
            settings[SubscriptionConstants.SuspendedBySubscriptionSetting] = null;

            await _shellHost.UpdateShellSettingsAsync(settings);
        }

        if (_logger.IsEnabled(LogLevel.Information))
        {
            _logger.LogInformation(
                "Tenant '{TenantName}' was set to {State} because subscription '{SubscriptionId}' is {Status}.",
                tenantName,
                state,
                context.Subscription.ItemId,
                context.Subscription.Status);
        }
    }

    // Whether billing disabled the site and nobody changed its settings since.
    private static bool IsSuspendedByBilling(ShellSettings settings, TenantProvisioningJob job)
    {
        var suspendedVersionId = settings[SubscriptionConstants.SuspendedBySubscriptionSetting];

        // A site disabled while the version was still kept on its job is only marked "true".
        if (string.Equals(suspendedVersionId, "true", StringComparison.OrdinalIgnoreCase))
        {
            suspendedVersionId = job.SuspendedTenantVersionId;
        }

        return !string.IsNullOrEmpty(suspendedVersionId) &&
            string.Equals(suspendedVersionId, settings.VersionId, StringComparison.Ordinal);
    }

    // Disables the site and marks it with the version its settings have from then on, in the same save. Kept on the job
    // instead, the version was lost when the request's own save failed after the tenant was already disabled, and the site
    // stayed off for good. IShellHost.UpdateShellSettingsAsync chooses the version as it saves, too late to mark it, so this
    // takes its steps with a version chosen first.
    private async Task SuspendAsync(ShellSettings settings)
    {
        settings.VersionId = IdGenerator.GenerateId();
        settings.State = TenantState.Disabled;
        settings[SubscriptionConstants.SuspendedBySubscriptionSetting] = settings.VersionId;

        await _shellSettingsManager.SaveSettingsAsync(settings);
        await _shellHost.ReloadShellContextAsync(settings);
    }

    // The job that created the tenant for this subscription; null when its own job did not create it.
    private async Task<TenantProvisioningJob> FindOwnJobAsync(SubscriptionEntitlementContext context, string tenantName)
    {
        TenantProvisioningJob job;

        if (context.Entitlement.Data is not null &&
            context.Entitlement.Data.TryGetValue(SubscriptionConstants.EntitlementData.ProvisioningJobId, out var jobId) &&
            !string.IsNullOrEmpty(jobId))
        {
            job = await _jobStore.FindByIdAsync(jobId);

            // After a site is removed its name can be sold again. The tenant answering to the name is then the newest
            // job's, and an entitlement recorded before it carried the tenant's id must not reach it.
            var newest = job is null ? null : await _jobStore.GetByTenantNameAsync(tenantName);

            if (newest is not null && !string.Equals(newest.ItemId, job.ItemId, StringComparison.Ordinal))
            {
                return null;
            }
        }
        else
        {
            // An entitlement recorded before it carried its job: the tenant's job must belong to this subscription.
            job = await _jobStore.GetByTenantNameAsync(tenantName);

            if (job is not null && !string.Equals(job.SubscriptionId, context.Subscription?.ItemId, StringComparison.Ordinal))
            {
                return null;
            }
        }

        return job is not null &&
            job.Status == TenantProvisioningStatus.Succeeded &&
            string.Equals(job.TenantName, tenantName, StringComparison.OrdinalIgnoreCase)
            ? job
            : null;
    }
}

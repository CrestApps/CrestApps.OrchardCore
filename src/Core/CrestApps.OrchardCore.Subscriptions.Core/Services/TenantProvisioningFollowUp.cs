using CrestApps.OrchardCore.Subscriptions.Core.Models;
using CrestApps.OrchardCore.Subscriptions.Core.Workflows.Events;
using CrestApps.OrchardCore.Subscriptions.Models;
using CrestApps.OrchardCore.Subscriptions.Services;
using Microsoft.Extensions.Logging;
using OrchardCore.Environment.Shell;
using OrchardCore.Modules;
using OrchardCore.Workflows.Services;

namespace CrestApps.OrchardCore.Subscriptions.Core.Services;

/// <summary>
/// What follows an attempt to build a sold site: the subscription it belongs to gains the entitlement naming it, and the
/// outcome is raised to workflows.
/// </summary>
/// <remarks>
/// Kept apart from <see cref="TenantProvisioningService"/>, which builds the site, so the subscriptions and the workflow
/// events are one collaborator of it rather than three.
/// </remarks>
public sealed class TenantProvisioningFollowUp
{
    private readonly ISubscriptionManager _subscriptionManager;
    private readonly ITenantProvisioningJobStore _jobStore;
    private readonly IShellHost _shellHost;
    private readonly IClock _clock;
    private readonly IEnumerable<ISubscriptionLifecycleHandler> _lifecycleHandlers;
    private readonly IEnumerable<IWorkflowManager> _workflowManagers;
    private readonly ILogger _logger;

    /// <summary>
    /// Initializes a new instance of the <see cref="TenantProvisioningFollowUp"/> class.
    /// </summary>
    /// <param name="subscriptionManager">The subscriptions, which gain the entitlement to the site once it exists.</param>
    /// <param name="jobStore">The durable provisioning job store.</param>
    /// <param name="shellHost">The shell host, which holds the created tenant's id.</param>
    /// <param name="clock">The clock.</param>
    /// <param name="lifecycleHandlers">The handlers told when a subscription stopped being current while its site was built.</param>
    /// <param name="workflowManagers">The workflow manager, when Workflows is enabled; a site without it still provisions.</param>
    /// <param name="logger">The logger.</param>
    public TenantProvisioningFollowUp(
        ISubscriptionManager subscriptionManager,
        ITenantProvisioningJobStore jobStore,
        IShellHost shellHost,
        IClock clock,
        IEnumerable<ISubscriptionLifecycleHandler> lifecycleHandlers,
        IEnumerable<IWorkflowManager> workflowManagers,
        ILogger<TenantProvisioningFollowUp> logger)
    {
        _subscriptionManager = subscriptionManager;
        _jobStore = jobStore;
        _shellHost = shellHost;
        _clock = clock;
        _lifecycleHandlers = lifecycleHandlers;
        _workflowManagers = workflowManagers;
        _logger = logger;
    }

    /// <summary>
    /// Returns the subscription the site belongs to, or every subscription of the checkout it was bought with when the job
    /// names none.
    /// </summary>
    /// <param name="job">The provisioning job.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    public async Task<IReadOnlyList<Subscription>> FindSubscriptionsAsync(TenantProvisioningJob job, CancellationToken cancellationToken)
    {
        if (!string.IsNullOrEmpty(job.SubscriptionId) &&
            await _subscriptionManager.FindByIdAsync(job.SubscriptionId, cancellationToken) is { } subscription)
        {
            return [subscription];
        }

        return string.IsNullOrEmpty(job.CheckoutSessionId)
            ? []
            : await _subscriptionManager.GetByCheckoutSessionAsync(job.CheckoutSessionId, cancellationToken);
    }

    /// <summary>
    /// Adds the entitlement naming the site and the job that created it to the site's subscription, now that the site
    /// exists.
    /// </summary>
    /// <param name="job">The provisioning job whose site was created.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <remarks>
    /// The site exists for as long as the subscription does. The entitlement lets the site be suspended when the customer
    /// stops paying, and keeps it from ever reaching a tenant this job did not create.
    /// </remarks>
    public async Task GrantEntitlementAsync(TenantProvisioningJob job, CancellationToken cancellationToken)
    {
        var subscriptions = await FindSubscriptionsAsync(job, cancellationToken);
        var subscription = subscriptions.Count > 0 ? subscriptions[0] : null;

        if (subscription is null)
        {
            return;
        }

        job.SubscriptionId ??= subscription.ItemId;

        if (subscription.Entitlements.Any(entitlement =>
            entitlement.Kind == SubscriptionConstants.EntitlementKinds.Tenant &&
            string.Equals(entitlement.Value, job.TenantName, StringComparison.OrdinalIgnoreCase)))
        {
            return;
        }

        var data = new Dictionary<string, string>
        {
            [SubscriptionConstants.EntitlementData.ProvisioningJobId] = job.ItemId,
        };

        // The tenant's own id, so the entitlement can never reach a later site sold under the same name.
        if (_shellHost.TryGetSettings(job.TenantName, out var created) && !string.IsNullOrEmpty(created.TenantId))
        {
            data[SubscriptionConstants.EntitlementData.TenantId] = created.TenantId;
        }

        subscription.Entitlements.Add(new SubscriptionEntitlement
        {
            Kind = SubscriptionConstants.EntitlementKinds.Tenant,
            Value = job.TenantName,
            Data = data,
        });

        await _subscriptionManager.UpdateAsync(subscription, cancellationToken: cancellationToken);

        // The subscription stopped being current while the site was being built (it lapsed, was paused or was canceled
        // outright), and the transition that did it found no site to suspend; nothing else would follow to suspend it. One
        // still waiting for its first payment is being started by that payment, which released this job.
        if (!subscription.IsCurrent(_clock.UtcNow) && subscription.Status != SubscriptionStatus.Incomplete)
        {
            // Saved first: the site's entitlement acts only on a tenant its job records as created.
            await _jobStore.UpdateAsync(job, cancellationToken);
            await _lifecycleHandlers.InvokeAsync(
                (handler, context) => handler.ChangedAsync(context),
                new SubscriptionLifecycleContext(subscription, subscription.Status),
                _logger);
        }
    }

    /// <summary>
    /// Raises the workflow event for the attempt's outcome: the site was created, or it was abandoned. A failure that will
    /// be retried raises nothing.
    /// </summary>
    /// <param name="job">The provisioning job, after the attempt.</param>
    /// <param name="failure">Why the attempt failed, or <see langword="null"/> when the site was created.</param>
    public async Task RaiseAsync(TenantProvisioningJob job, string failure)
    {
        // The workflow manager is optional; a site without Workflows still provisions.
        var workflowManager = _workflowManagers.FirstOrDefault();

        if (workflowManager is null)
        {
            return;
        }

        var input = new Dictionary<string, object>
        {
            ["TenantName"] = job.TenantName,
            ["JobId"] = job.ItemId,
            ["OwnerId"] = job.OwnerId,
            ["ContactEmail"] = job.ContactEmail,
            ["SiteUrl"] = job.SiteUrl,
            ["AttemptCount"] = job.AttemptCount,
        };

        if (failure is not null)
        {
            input["Errors"] = new Dictionary<string, string> { ["Provisioning"] = failure };
        }

        // A terminal failure and a retryable one are different messages: the first needs somebody to act,
        // the second is noise if it is announced every time.
        var eventName = failure is null
            ? SubscribedTenantSetupSucceededEvent.EventName
            : job.Status == TenantProvisioningStatus.Abandoned ? SubscribedTenantFailedSetupEvent.EventName : null;

        if (eventName is null)
        {
            return;
        }

        try
        {
            await workflowManager.TriggerEventAsync(eventName, input, correlationId: "TenantAutoSetup_" + job.TenantName);
        }
        catch (Exception exception)
        {
            // A workflow failure must not undo a site that was created.
            _logger.LogError(exception, "Failed to raise the '{EventName}' workflow event for tenant '{TenantName}'.", eventName, job.TenantName);
        }
    }
}

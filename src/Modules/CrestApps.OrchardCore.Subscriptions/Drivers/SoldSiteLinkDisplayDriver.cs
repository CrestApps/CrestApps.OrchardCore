using CrestApps.OrchardCore.Subscriptions.Core;
using CrestApps.OrchardCore.Subscriptions.Core.Services;
using CrestApps.OrchardCore.Subscriptions.Models;
using CrestApps.OrchardCore.Subscriptions.Services;
using CrestApps.OrchardCore.Subscriptions.ViewModels;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.DisplayManagement.Views;

namespace CrestApps.OrchardCore.Subscriptions.Drivers;

/// <summary>
/// Shows a subscriber the way to the site they bought, and whether it runs, such as right after they paid what was overdue.
/// </summary>
internal sealed class SoldSiteLinkDisplayDriver : DisplayDriver<SubscriptionAgreement>
{
    private readonly ITenantProvisioningJobStore _jobs;
    private readonly SoldSiteStates _states;

    public SoldSiteLinkDisplayDriver(
        ITenantProvisioningJobStore jobs,
        SoldSiteStates states)
    {
        _jobs = jobs;
        _states = states;
    }

    /// <inheritdoc/>
    public override async Task<IDisplayResult> DisplayAsync(SubscriptionAgreement agreement, BuildDisplayContext context)
    {
        if (context.DisplayType != SubscriptionConstants.AgreementCustomerDisplayType ||
            agreement.Subscription.Entitlements.FirstOrDefault(entitlement => entitlement.Kind == SubscriptionConstants.EntitlementKinds.Tenant) is not { Data: { } data } ||
            !data.TryGetValue(SubscriptionConstants.EntitlementData.ProvisioningJobId, out var jobId) ||
            string.IsNullOrEmpty(jobId) ||
            await _jobs.FindByIdAsync(jobId) is not { } job ||
            !TenantProvisioningJobActions.IsSiteAddress(job.SiteUrl))
        {
            return null;
        }

        var isRunning = await _states.IsRunningAsync(job);

        return Initialize<SoldSiteLinkViewModel>("SoldSiteLink", model =>
        {
            model.Title = job.SiteTitle;
            model.Url = job.SiteUrl;
            model.IsRunning = isRunning;
        }).Location(SubscriptionConstants.AgreementCustomerDisplayType, "Content:10");
    }
}

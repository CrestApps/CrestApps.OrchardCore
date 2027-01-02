using CrestApps.OrchardCore.Checkout;
using CrestApps.OrchardCore.Subscriptions.Models;
using CrestApps.OrchardCore.Subscriptions.Services;
using CrestApps.OrchardCore.Subscriptions.ViewModels;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.DisplayManagement.Views;

namespace CrestApps.OrchardCore.Subscriptions.Drivers;

/// <summary>
/// On the confirmation of a checkout that bought a site, what happens next: when the site is made, who is told, and where to
/// follow it.
/// </summary>
public sealed class SoldSiteConfirmationDisplayDriver : DisplayDriver<CheckoutFlow>
{
    private readonly ITenantProvisioningJobStore _jobStore;

    /// <summary>
    /// Initializes a new instance of the <see cref="SoldSiteConfirmationDisplayDriver"/> class.
    /// </summary>
    /// <param name="jobStore">The provisioning jobs.</param>
    public SoldSiteConfirmationDisplayDriver(ITenantProvisioningJobStore jobStore)
    {
        _jobStore = jobStore;
    }

    /// <inheritdoc/>
    public override async Task<IDisplayResult> DisplayAsync(CheckoutFlow flow, BuildDisplayContext context)
    {
        if (context.DisplayType != "Confirmation" ||
            string.IsNullOrEmpty(flow.Session?.SessionId) ||
            await _jobStore.GetByCheckoutSessionAsync(flow.Session.SessionId) is not { } job)
        {
            return null;
        }

        return Initialize<SoldSiteConfirmationViewModel>("SoldSiteConfirmation", model =>
        {
            model.SiteTitle = string.IsNullOrEmpty(job.TenantTitle) ? job.SiteName : job.TenantTitle;
            model.IsReady = job.Status == TenantProvisioningStatus.Succeeded;
            model.IsAwaitingPayment = job.Status == TenantProvisioningStatus.AwaitingPayment;
            model.InvitedEmail = job.InvitesAdministrator ? job.AdminEmail : null;
        }).Location("Confirmation", "Content:-5");
    }
}

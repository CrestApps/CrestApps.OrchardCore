namespace CrestApps.OrchardCore.Subscriptions.Models;

/// <summary>
/// A site a customer bought, as one row of their own sites (My Sites) and of <c>listMySites</c>.
/// </summary>
/// <remarks>
/// The administration provisioning list shows the same jobs, but a customer is told where their site stands in
/// their own words (<see cref="State"/>) and offered only to open it, so their rows are built from a type of their own.
/// </remarks>
/// <param name="Job">The provisioning job that builds the site.</param>
public sealed record CustomerSite(TenantProvisioningJob Job)
{
    /// <summary>
    /// Gets where the site stands, in the customer's words rather than the job's stored status.
    /// </summary>
    public CustomerSiteState State
        => Job?.Status switch
        {
            TenantProvisioningStatus.Succeeded => CustomerSiteState.Ready,
            TenantProvisioningStatus.Abandoned => CustomerSiteState.NeedsHelp,
            TenantProvisioningStatus.Failed => CustomerSiteState.Retrying,
            _ => CustomerSiteState.BeingCreated,
        };

    /// <summary>
    /// Gets the address the customer opens their site at: only once it is ready.
    /// </summary>
    public string SiteUrl
        => State == CustomerSiteState.Ready && !string.IsNullOrEmpty(Job.SiteUrl) ? Job.SiteUrl : null;
}

/// <summary>
/// Where a site a customer bought stands, as they are told.
/// </summary>
public enum CustomerSiteState
{
    /// <summary>
    /// The site is being created.
    /// </summary>
    BeingCreated = 0,

    /// <summary>
    /// The last attempt failed and another is scheduled.
    /// </summary>
    Retrying = 1,

    /// <summary>
    /// The site exists and the customer can open it.
    /// </summary>
    Ready = 2,

    /// <summary>
    /// The site could not be set up, and the customer is asked to contact support.
    /// </summary>
    NeedsHelp = 3,
}

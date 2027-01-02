using CrestApps.OrchardCore.Subscriptions.Models;
using Microsoft.AspNetCore.Http.HttpResults;

namespace CrestApps.OrchardCore.Subscriptions.Services;

/// <summary>
/// What an operator can do with a site provisioning job. The screen and the actions share these rules, so a
/// button is only offered when pressing it would work.
/// </summary>
public static class TenantProvisioningJobActions
{
    /// <summary>
    /// Whether the job can be tried again. A running job is already being tried, a finished one has nothing left
    /// to do, one waiting for its payment is built once the payment arrives, and a job that has lost its administrator
    /// password can never complete.
    /// </summary>
    /// <param name="job">The job.</param>
    public static bool CanRetry(TenantProvisioningJob job)
        => job is not null &&
            job.Status is not (TenantProvisioningStatus.Succeeded or TenantProvisioningStatus.Running or TenantProvisioningStatus.AwaitingPayment) &&
            (job.InvitesAdministrator || !string.IsNullOrEmpty(job.ProtectedAdminPassword));

    /// <summary>
    /// Whether staff can ask for a job that waits for its payment to be checked again, such as after the payment was
    /// recorded somewhere the site's checkout doesn't see.
    /// </summary>
    /// <param name="job">The job.</param>
    /// <returns><see langword="true"/> when the job waits for its payment and can still be created.</returns>
    public static bool CanReleasePaid(TenantProvisioningJob job)
        => job is not null &&
            job.Status == TenantProvisioningStatus.AwaitingPayment &&
            (job.InvitesAdministrator || !string.IsNullOrEmpty(job.ProtectedAdminPassword));

    /// <summary>
    /// Whether staff can give up a job that waits for its payment, such as an order the buyer will never pay, or one whose
    /// site was refused and that waits for a person, so the name, prefix and hosts held for its site are free again.
    /// </summary>
    /// <param name="job">The job.</param>
    /// <returns><see langword="true"/> when the job waits for its payment or for a person.</returns>
    public static bool CanAbandon(TenantProvisioningJob job)
        => job is { Status: TenantProvisioningStatus.AwaitingPayment } or { IsWaitingForPerson: true };

    /// <summary>
    /// Whether the customer can open a site at an address: a full http or https address, or a path of this site.
    /// </summary>
    /// <param name="address">The address.</param>
    public static bool IsSiteAddress(string address)
    {
        var trimmed = address?.Trim();

        return !string.IsNullOrEmpty(trimmed) &&
            (trimmed[0] == '/'
                ? RedirectHttpResult.IsLocalUrl(trimmed)
                : Uri.TryCreate(trimmed, UriKind.Absolute, out var uri) && uri.Scheme is "http" or "https");
    }

    /// <summary>
    /// Whether the job can be closed as created by hand. Only an abandoned job, which the site has stopped trying, and one
    /// whose site was refused, are left for a person to finish.
    /// </summary>
    /// <param name="job">The job.</param>
    public static bool CanMarkCreated(TenantProvisioningJob job)
        => job is { Status: TenantProvisioningStatus.Abandoned } or { IsWaitingForPerson: true };

    /// <summary>
    /// Makes a job due again at once. Retrying means an operator believes the cause is fixed, so the attempt counter
    /// and the back-off are reset; without that reset the job would be abandoned again on the next attempt. A job that
    /// waits for a person goes on waiting until its site is set up, so the operator isn't told again when it is refused
    /// again for the same reason. Call it only when <see cref="CanRetry"/> is <see langword="true"/>, then save the job.
    /// </summary>
    /// <param name="job">The job.</param>
    public static void PrepareRetry(TenantProvisioningJob job)
    {
        ArgumentNullException.ThrowIfNull(job);

        job.IsWaitRetried = job.WaitingForPersonSinceUtc is not null;
        job.Status = TenantProvisioningStatus.Pending;
        job.AttemptCount = 0;
        job.NextAttemptUtc = null;
    }

    /// <summary>
    /// Closes a job whose site an operator created by hand, so the customer sees it as ready. Call it only when
    /// <see cref="CanMarkCreated"/> is <see langword="true"/>, then save the job.
    /// </summary>
    /// <param name="job">The job.</param>
    /// <param name="siteUrl">The address of the site, shown to the customer, or <see langword="null"/> to keep the stored one.</param>
    /// <param name="utcNow">The current UTC time.</param>
    public static void MarkCreated(TenantProvisioningJob job, string siteUrl, DateTime utcNow)
    {
        ArgumentNullException.ThrowIfNull(job);

        job.Status = TenantProvisioningStatus.Succeeded;
        job.CompletedUtc = utcNow;
        job.UpdatedUtc = utcNow;
        job.NextAttemptUtc = null;
        job.LastError = null;
        job.EndWait();

        // A job that waited for a person still holds it, and nothing will use it any more.
        job.ProtectedAdminPassword = null;

        if (!string.IsNullOrWhiteSpace(siteUrl))
        {
            job.SiteUrl = siteUrl.Trim();
        }
    }
}

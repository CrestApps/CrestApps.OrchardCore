namespace CrestApps.OrchardCore.Subscriptions.Core.Services;

/// <summary>
/// What came of looking for the payment of a site that waits for it.
/// </summary>
public enum SiteReleaseResult
{
    /// <summary>
    /// The site isn't paid for, or doesn't wait for a payment.
    /// </summary>
    NotPaid,

    /// <summary>
    /// The site is paid for, and was queued to be created.
    /// </summary>
    Queued,

    /// <summary>
    /// The subscription the site was bought with has ended, so the site was given up. Its customer paid nothing for it.
    /// </summary>
    Abandoned,

    /// <summary>
    /// That subscription has ended, so the site was given up, and a payment issue asks staff to refund what its customer paid.
    /// </summary>
    AbandonedWithIssue,

    /// <summary>
    /// That subscription has ended, and the payment issue about the site could not be recorded. The job stays as it was, so
    /// the refund isn't forgotten.
    /// </summary>
    IssueNotRecorded,
}

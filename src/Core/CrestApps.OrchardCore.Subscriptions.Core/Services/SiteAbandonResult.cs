namespace CrestApps.OrchardCore.Subscriptions.Core.Services;

/// <summary>
/// What came of staff giving up a sold site.
/// </summary>
public enum SiteAbandonResult
{
    /// <summary>
    /// The job waits neither for its payment nor for a person, so it can't be given up.
    /// </summary>
    NotAllowed,

    /// <summary>
    /// The job's own site is set up, such as by somebody who finished it by hand. It would run on with nobody billed for it, so
    /// the job stays as it was until staff close it or remove the site.
    /// </summary>
    SiteExists,

    /// <summary>
    /// The site was given up, and its customer paid nothing for it.
    /// </summary>
    Abandoned,

    /// <summary>
    /// The site was given up, and a payment issue asks staff to refund what its customer paid for it.
    /// </summary>
    AbandonedWithIssue,

    /// <summary>
    /// The site waited for its payment and is paid for, so it was queued to be created instead of being given up.
    /// </summary>
    Queued,

    /// <summary>
    /// The payment issue could not be recorded. The job stays as it was, so the refund isn't forgotten.
    /// </summary>
    IssueNotRecorded,
}

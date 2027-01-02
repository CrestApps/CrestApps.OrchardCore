namespace CrestApps.OrchardCore.Tickets.Models;

/// <summary>
/// How a change's review judged it.
/// </summary>
public enum ChangeReviewOutcome
{
    /// <summary>
    /// It worked as planned.
    /// </summary>
    Successful,

    /// <summary>
    /// It worked, with issues.
    /// </summary>
    SuccessfulWithIssues,

    /// <summary>
    /// It failed.
    /// </summary>
    Failed,
}

using CrestApps.OrchardCore.AI.Core;
using CrestApps.OrchardCore.Invoicing.Models;

namespace CrestApps.OrchardCore.Invoicing.AI;

/// <summary>
/// What the tools that let recurring plans bill agree on: nothing is started, resumed or run before the user was shown who
/// is billed what, when and how, and only while that is still so.
/// </summary>
internal static class RecurringPlanPreviews
{
    /// <summary>
    /// Starts a draft plan.
    /// </summary>
    public const string Activate = "activate";

    /// <summary>
    /// Resumes a paused plan.
    /// </summary>
    public const string Resume = "resume";

    /// <summary>
    /// Makes the invoices of the runs that are due.
    /// </summary>
    public const string Run = "run";

    private const string Purpose = "recurring-plan";

    /// <summary>
    /// Says why an action can't be done on a plan as it is.
    /// </summary>
    /// <param name="plan">The plan.</param>
    /// <param name="action">The action.</param>
    /// <returns>The reason, or <see langword="null"/>.</returns>
    public static string Refuse(RecurringPlan plan, string action)
        => (action, plan?.Status) switch
        {
            (_, null) => "the plan is gone.",
            (Activate, not RecurringPlanStatus.Draft) => "only a draft plan can be started.",
            (Resume, not RecurringPlanStatus.Paused) => "only a paused plan can be resumed.",
            (Run, not RecurringPlanStatus.Active) => "only an active plan makes invoices.",
            _ => null,
        };

    /// <summary>
    /// Gives a token for plans that were shown to the user.
    /// </summary>
    /// <param name="services">The services of the call.</param>
    /// <param name="action">The action.</param>
    /// <param name="plans">The plans.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The token and when it expires, or nothing when the site can't keep tokens now.</returns>
    public static Task<(string Token, string ExpiresAt)> IssueAsync(IServiceProvider services, string action, IReadOnlyList<RecurringPlan> plans, CancellationToken cancellationToken)
        => AIActionPreviews.IssueAsync(services, Purpose, Fingerprint(action, plans), cancellationToken);

    /// <summary>
    /// Uses up the token of a preview, when the plans are still what was shown.
    /// </summary>
    /// <param name="services">The services of the call.</param>
    /// <param name="token">The token.</param>
    /// <param name="action">The action.</param>
    /// <param name="plans">The plans, as they are stored now.</param>
    /// <param name="refused">How a refusal starts.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>Why the tool can't go on, or <see langword="null"/>.</returns>
    public static Task<string> TakeAsync(IServiceProvider services, string token, string action, IReadOnlyList<RecurringPlan> plans, string refused, CancellationToken cancellationToken)
        => AIActionPreviews.TakeAsync(services, Purpose, token, Fingerprint(action, plans), refused, PreviewRecurringPlanTool.TheName, cancellationToken);

    private static string Fingerprint(string action, IReadOnlyList<RecurringPlan> plans)
        => AIActionPreviews.Fingerprint(new { action, plans });
}

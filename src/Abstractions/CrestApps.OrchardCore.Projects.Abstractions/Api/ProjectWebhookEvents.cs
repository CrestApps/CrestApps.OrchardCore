namespace CrestApps.OrchardCore.Projects.Api;

/// <summary>
/// The webhook events of projects, sent through the Webhooks building block when the Webhooks feature is on. Their
/// payloads carry ids, numbers, statuses and dates, never money: budgets, costs and change order amounts stay on the
/// site.
/// </summary>
public static class ProjectWebhookEvents
{
    /// <summary>A project was created; <c>data.project</c>.</summary>
    public const string Created = "project.created";

    /// <summary>A project's status changed; <c>data.project</c> and <c>data.previousStatus</c>.</summary>
    public const string StatusChanged = "project.status_changed";

    /// <summary>A task's status changed; <c>data.project</c>, <c>data.task</c> and <c>data.previousStatus</c>.</summary>
    public const string TaskStatusChanged = "project.task.status_changed";

    /// <summary>A recalculation moved a task's dates; <c>data.project</c> and <c>data.task</c>.</summary>
    public const string TaskRescheduled = "project.task.rescheduled";

    /// <summary>A milestone was achieved, once; <c>data.project</c> and <c>data.milestone</c>.</summary>
    public const string MilestoneAchieved = "project.milestone.achieved";

    /// <summary>A project's actuals reached a share of its budget; <c>data.project</c> and <c>data.percent</c>.</summary>
    public const string BudgetThresholdReached = "project.budget.threshold_reached";

    /// <summary>A change order was approved and applied to the budget; <c>data.project</c> and <c>data.changeOrder</c>.</summary>
    public const string ChangeOrderApproved = "project.change_order.approved";

    /// <summary>A project was closed; <c>data.project</c>.</summary>
    public const string Closed = "project.closed";

    /// <summary>
    /// The group the events are listed under when a webhook's events are chosen.
    /// </summary>
    public const string Group = "Projects";
}

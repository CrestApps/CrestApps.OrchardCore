using Microsoft.Extensions.Localization;
using OrchardCore.Workflows.Abstractions.Models;
using OrchardCore.Workflows.Activities;
using OrchardCore.Workflows.Models;

namespace CrestApps.OrchardCore.FollowUps.Workflows;

/// <summary>
/// Starts when a step of a follow-up is due and inside its send window, once per step. Its input carries the
/// follow-up, the record it is about, the step and the recipient, so a workflow can send the step itself.
/// </summary>
public sealed class FollowUpDueEvent : EventActivity
{
    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="FollowUpDueEvent"/> class.
    /// </summary>
    /// <param name="stringLocalizer">The string localizer.</param>
    public FollowUpDueEvent(IStringLocalizer<FollowUpDueEvent> stringLocalizer)
    {
        S = stringLocalizer;
    }

    /// <inheritdoc/>
    public override string Name => nameof(FollowUpDueEvent);

    /// <inheritdoc/>
    public override LocalizedString DisplayText => S["Follow-up Due Event"];

    /// <inheritdoc/>
    public override LocalizedString Category => S["Follow-ups"];

    /// <summary>
    /// Gets or sets the kind of follow-up the event starts for; empty for every kind.
    /// </summary>
    public string FollowUpKind
    {
        get => GetProperty<string>();
        set => SetProperty(value);
    }

    /// <inheritdoc/>
    public override bool CanExecute(WorkflowExecutionContext workflowContext, ActivityContext activityContext)
        => string.IsNullOrWhiteSpace(FollowUpKind)
            || (workflowContext.Input.TryGetValue("Kind", out var kind) && string.Equals(kind as string, FollowUpKind.Trim(), StringComparison.OrdinalIgnoreCase));

    /// <inheritdoc/>
    public override IEnumerable<Outcome> GetPossibleOutcomes(WorkflowExecutionContext workflowContext, ActivityContext activityContext)
        => [new Outcome(S["Done"])];

    /// <inheritdoc/>
    public override ActivityExecutionResult Resume(WorkflowExecutionContext workflowContext, ActivityContext activityContext)
        => Outcome("Done");
}

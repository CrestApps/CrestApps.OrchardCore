using CrestApps.OrchardCore.Tickets.Changes.Services;
using CrestApps.OrchardCore.Tickets.Models;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using OrchardCore.ContentManagement;
using OrchardCore.Workflows.Abstractions.Models;
using OrchardCore.Workflows.Activities;
using OrchardCore.Workflows.Models;
using OrchardCore.Workflows.Services;

namespace CrestApps.OrchardCore.Tickets.Changes.Workflows;

/// <summary>
/// Moves a change to a state a person could move it to: submit, schedule, start, implemented, back out, review, close.
/// </summary>
public sealed class MoveChangeTask : TaskActivity<MoveChangeTask>
{
    private readonly ChangeService _changes;
    private readonly IWorkflowExpressionEvaluator _expressionEvaluator;

    /// <summary>
    /// Initializes a new instance of the <see cref="MoveChangeTask"/> class.
    /// </summary>
    /// <param name="changes">The change service.</param>
    /// <param name="expressionEvaluator">The expression evaluator.</param>
    /// <param name="stringLocalizer">The string localizer.</param>
    public MoveChangeTask(ChangeService changes, IWorkflowExpressionEvaluator expressionEvaluator, IStringLocalizer<MoveChangeTask> stringLocalizer)
    {
        _changes = changes;
        _expressionEvaluator = expressionEvaluator;
        S = stringLocalizer;
    }

    private IStringLocalizer S { get; }

    /// <inheritdoc/>
    public override LocalizedString Category => S["Tickets"];

    /// <inheritdoc/>
    public override LocalizedString DisplayText => S["Move Change"];

    /// <summary>
    /// Gets or sets the change's ticket id (Liquid).
    /// </summary>
    public string TicketId
    {
        get => GetProperty<string>();
        set => SetProperty(value);
    }

    /// <summary>
    /// Gets or sets the state to move it to.
    /// </summary>
    public ChangeState State
    {
        get => GetProperty(() => ChangeState.Assessment);
        set => SetProperty(value);
    }

    /// <inheritdoc/>
    public override IEnumerable<Outcome> GetPossibleOutcomes(WorkflowExecutionContext workflowContext, ActivityContext activityContext)
        => [new Outcome(S["Done"]), new Outcome(S["Refused"])];

    /// <inheritdoc/>
    public override async Task<ActivityExecutionResult> ExecuteAsync(WorkflowExecutionContext workflowContext, ActivityContext activityContext)
    {
        var ticketId = string.IsNullOrWhiteSpace(TicketId)
            ? null
            : (await _expressionEvaluator.EvaluateAsync(new WorkflowExpression<string>(TicketId), workflowContext, null))?.Trim();
        var result = string.IsNullOrEmpty(ticketId) ? null : await _changes.MoveAsync(ticketId, State, user: null);

        if (result?.Succeeded != true)
        {
            workflowContext.LastResult = result?.Errors.Count > 0 ? result.Errors[0] : null;

            return Outcome("Refused");
        }

        workflowContext.LastResult = ticketId;

        return Outcome("Done");
    }
}

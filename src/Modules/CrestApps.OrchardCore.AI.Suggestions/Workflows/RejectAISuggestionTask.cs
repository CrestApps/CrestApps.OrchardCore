using CrestApps.OrchardCore.AI.Suggestions.Models;
using CrestApps.OrchardCore.AI.Suggestions.Services;
using Microsoft.Extensions.Localization;
using OrchardCore.Workflows.Abstractions.Models;
using OrchardCore.Workflows.Activities;
using OrchardCore.Workflows.Models;
using OrchardCore.Workflows.Services;

namespace CrestApps.OrchardCore.AI.Suggestions.Workflows;

/// <summary>
/// Rejects a pending AI suggestion, such as one nobody decided within a week.
/// </summary>
public sealed class RejectAISuggestionTask : TaskActivity<RejectAISuggestionTask>
{
    private readonly IAISuggestionService _suggestions;
    private readonly IWorkflowExpressionEvaluator _expressionEvaluator;

    /// <summary>
    /// Initializes a new instance of the <see cref="RejectAISuggestionTask"/> class.
    /// </summary>
    public RejectAISuggestionTask(IAISuggestionService suggestions, IWorkflowExpressionEvaluator expressionEvaluator, IStringLocalizer<RejectAISuggestionTask> stringLocalizer)
    {
        _suggestions = suggestions;
        _expressionEvaluator = expressionEvaluator;
        S = stringLocalizer;
    }

    /// <summary>Gets the string localizer.</summary>
    internal IStringLocalizer S { get; }

    /// <inheritdoc/>
    public override LocalizedString Category => S["Artificial intelligence"];

    /// <inheritdoc/>
    public override LocalizedString DisplayText => S["Reject AI Suggestion"];

    /// <summary>Gets or sets the suggestion's id (Liquid).</summary>
    public string Suggestion
    {
        get => GetProperty<string>();
        set => SetProperty(value);
    }

    /// <summary>Gets or sets why (Liquid).</summary>
    public string Reason
    {
        get => GetProperty<string>();
        set => SetProperty(value);
    }

    /// <inheritdoc/>
    public override IEnumerable<Outcome> GetPossibleOutcomes(WorkflowExecutionContext workflowContext, ActivityContext activityContext)
        => [new Outcome(S["Done"]), new Outcome(S["Refused"]), new Outcome(S["NotFound"])];

    /// <inheritdoc/>
    public override async Task<ActivityExecutionResult> ExecuteAsync(WorkflowExecutionContext workflowContext, ActivityContext activityContext)
    {
        var id = await EvaluateAsync(Suggestion, workflowContext);

        if (await _suggestions.FindAsync(id) is null)
        {
            return Outcome("NotFound");
        }

        var result = await _suggestions.DecideAsync(id, new AISuggestionDecision
        {
            Status = AISuggestionStatus.Rejected,
            Note = await EvaluateAsync(Reason, workflowContext) ?? S["Rejected by a workflow."],
        });

        if (!result.Succeeded)
        {
            workflowContext.LastResult = result.Error;

            return Outcome("Refused");
        }

        workflowContext.LastResult = id;

        return Outcome("Done");
    }

    private async Task<string> EvaluateAsync(string expression, WorkflowExecutionContext workflowContext)
    {
        if (string.IsNullOrWhiteSpace(expression))
        {
            return null;
        }

        var value = (await _expressionEvaluator.EvaluateAsync(new WorkflowExpression<string>(expression), workflowContext, null))?.Trim();

        return string.IsNullOrEmpty(value) ? null : value;
    }
}

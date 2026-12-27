using CrestApps.OrchardCore.AI.Suggestions.Models;
using CrestApps.OrchardCore.Tickets.Services;
using CrestApps.OrchardCore.Tickets.Workflows;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using OrchardCore.Workflows.Abstractions.Models;
using OrchardCore.Workflows.Activities;
using OrchardCore.Workflows.Models;
using OrchardCore.Workflows.Services;

namespace CrestApps.OrchardCore.Tickets.AI.Suggestions;

/// <summary>
/// Asks AI Suggestions for a ticket's triage, such as when a ticket arrives: the suggestion waits for a person, or, when
/// the ticket's desk sets a threshold and the model is at least that sure, its category and priority are applied on their
/// own (never another desk or the top priority) and recorded so it can be audited and undone. Output: SuggestionId, Triage, Confidence and Applied.
/// </summary>
public sealed class SuggestTicketTriageTask : TicketTaskActivity
{
    /// <summary>
    /// Initializes a new instance of the <see cref="SuggestTicketTriageTask"/> class.
    /// </summary>
    public SuggestTicketTriageTask(IServiceProvider services, IWorkflowExpressionEvaluator evaluator, IStringLocalizer<SuggestTicketTriageTask> stringLocalizer)
        : base(services, evaluator, stringLocalizer)
    {
    }

    /// <inheritdoc/>
    public override string Name => nameof(SuggestTicketTriageTask);

    /// <inheritdoc/>
    public override LocalizedString DisplayText => S["Suggest Ticket Triage"];

    /// <inheritdoc/>
    public override IReadOnlyList<TicketTaskField> Fields => [];

    /// <inheritdoc/>
    protected override async Task<ActivityExecutionResult> RunAsync(WorkflowExecutionContext workflowContext, ITicketService tickets, string ticketId)
    {
        var result = await Services.GetRequiredService<TicketTriageKind>().TriageForRuleAsync(ticketId);

        if (!result.Succeeded)
        {
            workflowContext.LastResult = result.Error;

            return Outcome("Failed");
        }

        workflowContext.Output["SuggestionId"] = result.Suggestion.ItemId;
        workflowContext.Output["Triage"] = result.Suggestion.Text;
        workflowContext.Output["Confidence"] = result.Suggestion.Confidence;
        workflowContext.Output["Applied"] = result.Suggestion.Status == AISuggestionStatus.AutoApplied;
        workflowContext.LastResult = result.Suggestion.ItemId;

        return Outcome("Done");
    }
}

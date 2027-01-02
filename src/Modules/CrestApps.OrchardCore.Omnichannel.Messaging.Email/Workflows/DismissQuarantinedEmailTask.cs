using CrestApps.OrchardCore.Omnichannel.Messaging.Email.Quarantine;
using Microsoft.Extensions.Localization;
using OrchardCore.Workflows.Abstractions.Models;
using OrchardCore.Workflows.Activities;
using OrchardCore.Workflows.Models;
using OrchardCore.Workflows.Services;

namespace CrestApps.OrchardCore.Omnichannel.Messaging.Email.Workflows;

/// <summary>
/// Dismisses a quarantined email: it is never received.
/// </summary>
public sealed class DismissQuarantinedEmailTask : EmailTaskActivity<DismissQuarantinedEmailTask>
{
    private readonly IEmailQuarantine _quarantine;

    /// <summary>
    /// Initializes a new instance of the <see cref="DismissQuarantinedEmailTask"/> class.
    /// </summary>
    public DismissQuarantinedEmailTask(IEmailQuarantine quarantine, IWorkflowExpressionEvaluator expressionEvaluator, IStringLocalizer<DismissQuarantinedEmailTask> stringLocalizer)
        : base(expressionEvaluator, stringLocalizer)
    {
        _quarantine = quarantine;
    }

    /// <inheritdoc/>
    public override LocalizedString DisplayText => S["Dismiss Quarantined Email"];

    /// <summary>
    /// Gets or sets the quarantined email, by id (Liquid).
    /// </summary>
    public string QuarantineItemId
    {
        get => GetProperty(() => "{{ Workflow.Input.QuarantineItemId }}");
        set => SetProperty(value);
    }

    /// <inheritdoc/>
    public override IEnumerable<Outcome> GetPossibleOutcomes(WorkflowExecutionContext workflowContext, ActivityContext activityContext)
        => [new Outcome(S["Done"]), new Outcome(S["NotFound"])];

    /// <inheritdoc/>
    public override async Task<ActivityExecutionResult> ExecuteAsync(WorkflowExecutionContext workflowContext, ActivityContext activityContext)
    {
        var id = await EvaluateAsync(QuarantineItemId, workflowContext);

        return !string.IsNullOrEmpty(id) && await _quarantine.DismissAsync(id, decidedBy: null)
            ? Outcome("Done")
            : Outcome("NotFound");
    }
}

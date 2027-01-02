using CrestApps.OrchardCore.Omnichannel.Messaging.Email.Quarantine;
using Microsoft.Extensions.Localization;
using OrchardCore.Workflows.Abstractions.Models;
using OrchardCore.Workflows.Activities;
using OrchardCore.Workflows.Models;
using OrchardCore.Workflows.Services;

namespace CrestApps.OrchardCore.Omnichannel.Messaging.Email.Workflows;

/// <summary>
/// Releases a quarantined email: it is received as if it had just arrived.
/// </summary>
public sealed class ReleaseQuarantinedEmailTask : EmailTaskActivity<ReleaseQuarantinedEmailTask>
{
    private readonly IEmailQuarantine _quarantine;

    /// <summary>
    /// Initializes a new instance of the <see cref="ReleaseQuarantinedEmailTask"/> class.
    /// </summary>
    public ReleaseQuarantinedEmailTask(IEmailQuarantine quarantine, IWorkflowExpressionEvaluator expressionEvaluator, IStringLocalizer<ReleaseQuarantinedEmailTask> stringLocalizer)
        : base(expressionEvaluator, stringLocalizer)
    {
        _quarantine = quarantine;
    }

    /// <inheritdoc/>
    public override LocalizedString DisplayText => S["Release Quarantined Email"];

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
        => [new Outcome(S["Done"]), new Outcome(S["NotReleased"])];

    /// <inheritdoc/>
    public override async Task<ActivityExecutionResult> ExecuteAsync(WorkflowExecutionContext workflowContext, ActivityContext activityContext)
    {
        var id = await EvaluateAsync(QuarantineItemId, workflowContext);

        return !string.IsNullOrEmpty(id) && await _quarantine.ReleaseAsync(id, decidedBy: null)
            ? Outcome("Done")
            : Outcome("NotReleased");
    }
}

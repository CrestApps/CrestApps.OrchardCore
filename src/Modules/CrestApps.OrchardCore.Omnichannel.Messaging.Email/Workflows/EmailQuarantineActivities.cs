using CrestApps.OrchardCore.Omnichannel.Messaging.Email.Models;
using CrestApps.OrchardCore.Omnichannel.Messaging.Email.Quarantine;
using CrestApps.OrchardCore.Recipes.Core.Schemas.Workflows;
using Json.Schema;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using OrchardCore.Environment.Shell.Scope;
using OrchardCore.Workflows.Abstractions.Models;
using OrchardCore.Workflows.Activities;
using OrchardCore.Workflows.Models;
using OrchardCore.Workflows.Services;

namespace CrestApps.OrchardCore.Omnichannel.Messaging.Email.Workflows;

/// <summary>
/// Starts when an inbound email is quarantined.
/// </summary>
public sealed class EmailQuarantinedEvent : EmailEventActivity
{
    /// <summary>
    /// Initializes a new instance of the <see cref="EmailQuarantinedEvent"/> class.
    /// </summary>
    /// <param name="stringLocalizer">The string localizer.</param>
    public EmailQuarantinedEvent(IStringLocalizer<EmailQuarantinedEvent> stringLocalizer)
        : base(stringLocalizer)
    {
    }

    /// <inheritdoc/>
    public override string Name => nameof(EmailQuarantinedEvent);

    /// <inheritdoc/>
    public override LocalizedString DisplayText => S["Email Quarantined"];
}

/// <summary>
/// Starts when a quarantined email is released or dismissed.
/// </summary>
public sealed class QuarantinedEmailDecidedEvent : EmailEventActivity
{
    /// <summary>
    /// Initializes a new instance of the <see cref="QuarantinedEmailDecidedEvent"/> class.
    /// </summary>
    /// <param name="stringLocalizer">The string localizer.</param>
    public QuarantinedEmailDecidedEvent(IStringLocalizer<QuarantinedEmailDecidedEvent> stringLocalizer)
        : base(stringLocalizer)
    {
    }

    /// <inheritdoc/>
    public override string Name => nameof(QuarantinedEmailDecidedEvent);

    /// <inheritdoc/>
    public override LocalizedString DisplayText => S["Quarantined Email Released or Dismissed"];
}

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

/// <summary>
/// Starts <see cref="EmailQuarantinedEvent"/> and <see cref="QuarantinedEmailDecidedEvent"/> once the request's work is
/// committed. The input names the email and its cause, never its body.
/// </summary>
internal sealed class EmailQuarantineWorkflowObserver : IEmailQuarantineObserver
{
    public Task QuarantinedAsync(EmailQuarantineItem item, CancellationToken cancellationToken = default)
        => TriggerAsync(nameof(EmailQuarantinedEvent), item);

    public Task DecidedAsync(EmailQuarantineItem item, CancellationToken cancellationToken = default)
        => TriggerAsync(nameof(QuarantinedEmailDecidedEvent), item);

    private static Task TriggerAsync(string eventName, EmailQuarantineItem item)
    {
        var input = new Dictionary<string, object>
        {
            ["QuarantineItemId"] = item.ItemId,
            ["AddressId"] = item.AddressId,
            ["ServiceAddress"] = item.ServiceAddress,
            ["Sender"] = item.Sender,
            ["Subject"] = item.Subject,
            ["Cause"] = item.Cause,
            ["Status"] = item.Status.ToString(),
        };

        ShellScope.AddDeferredTask(scope => scope.ServiceProvider.GetRequiredService<IWorkflowManager>().TriggerEventAsync(eventName, input, item.ItemId));

        return Task.CompletedTask;
    }
}

/// <summary>
/// Describes <see cref="EmailQuarantinedEvent"/>.
/// </summary>
internal sealed class EmailQuarantinedEventSchema : WorkflowActivitySchemaDefinitionBase
{
    public override string Name => nameof(EmailQuarantinedEvent);

    protected override string DisplayText => "Email Quarantined";

    protected override string Description => "Starts when an inbound email is quarantined. Input: QuarantineItemId, AddressId, ServiceAddress, Sender, Subject, Cause and Status.";

    protected override string Category => "Email";

    protected override IEnumerable<string> Outcomes => ["Done"];

    protected override IEnumerable<(string Name, JsonSchemaBuilder Schema)> GetPropertyDefinitions(WorkflowActivitySchemaContext context)
        => [];
}

/// <summary>
/// Describes <see cref="QuarantinedEmailDecidedEvent"/>.
/// </summary>
internal sealed class QuarantinedEmailDecidedEventSchema : WorkflowActivitySchemaDefinitionBase
{
    public override string Name => nameof(QuarantinedEmailDecidedEvent);

    protected override string DisplayText => "Quarantined Email Released or Dismissed";

    protected override string Description => "Starts when a quarantined email is released or dismissed. Input: QuarantineItemId, AddressId, ServiceAddress, Sender, Subject, Cause and Status (Released or Dismissed).";

    protected override string Category => "Email";

    protected override IEnumerable<string> Outcomes => ["Done"];

    protected override IEnumerable<(string Name, JsonSchemaBuilder Schema)> GetPropertyDefinitions(WorkflowActivitySchemaContext context)
        => [];
}

/// <summary>
/// Describes <see cref="ReleaseQuarantinedEmailTask"/>.
/// </summary>
internal sealed class ReleaseQuarantinedEmailTaskSchema : WorkflowActivitySchemaDefinitionBase
{
    public override string Name => nameof(ReleaseQuarantinedEmailTask);

    protected override string DisplayText => "Release Quarantined Email";

    protected override string Description => "Releases a quarantined email, which is received as if it had just arrived.";

    protected override string Category => "Email";

    protected override IEnumerable<string> Outcomes => ["Done", "NotReleased"];

    protected override IEnumerable<(string Name, JsonSchemaBuilder Schema)> GetPropertyDefinitions(WorkflowActivitySchemaContext context)
    {
        yield return ("QuarantineItemId", WorkflowActivitySchemaBuilders.String("The quarantined email, by id. A plain string that supports Liquid."));
    }
}

/// <summary>
/// Describes <see cref="DismissQuarantinedEmailTask"/>.
/// </summary>
internal sealed class DismissQuarantinedEmailTaskSchema : WorkflowActivitySchemaDefinitionBase
{
    public override string Name => nameof(DismissQuarantinedEmailTask);

    protected override string DisplayText => "Dismiss Quarantined Email";

    protected override string Description => "Dismisses a quarantined email, which is never received.";

    protected override string Category => "Email";

    protected override IEnumerable<string> Outcomes => ["Done", "NotFound"];

    protected override IEnumerable<(string Name, JsonSchemaBuilder Schema)> GetPropertyDefinitions(WorkflowActivitySchemaContext context)
    {
        yield return ("QuarantineItemId", WorkflowActivitySchemaBuilders.String("The quarantined email, by id. A plain string that supports Liquid."));
    }
}

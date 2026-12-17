using CrestApps.OrchardCore.Recipes.Core.Schemas.Workflows;
using CrestApps.OrchardCore.Tickets.Changes.Services;
using CrestApps.OrchardCore.Tickets.Models;
using Json.Schema;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using OrchardCore.ContentManagement;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.DisplayManagement.Views;
using OrchardCore.Environment.Shell.Scope;
using OrchardCore.Localization;
using OrchardCore.Workflows.Abstractions.Models;
using OrchardCore.Workflows.Activities;
using OrchardCore.Workflows.Display;
using OrchardCore.Workflows.Models;
using OrchardCore.Workflows.Services;

namespace CrestApps.OrchardCore.Tickets.Changes.Workflows;

/// <summary>
/// An event of changes: it has no settings and one outcome.
/// </summary>
public abstract class ChangeEventActivity : EventActivity
{
    /// <summary>
    /// Initializes a new instance of the <see cref="ChangeEventActivity"/> class.
    /// </summary>
    /// <param name="stringLocalizer">The string localizer.</param>
    protected ChangeEventActivity(IStringLocalizer stringLocalizer)
    {
        S = stringLocalizer;
    }

    /// <summary>
    /// Gets the string localizer.
    /// </summary>
    protected IStringLocalizer S { get; }

    /// <inheritdoc/>
    public override LocalizedString Category => S["Tickets"];

    /// <inheritdoc/>
    public override IEnumerable<Outcome> GetPossibleOutcomes(WorkflowExecutionContext workflowContext, ActivityContext activityContext)
        => [new Outcome(S["Done"])];

    /// <inheritdoc/>
    public override ActivityExecutionResult Resume(WorkflowExecutionContext workflowContext, ActivityContext activityContext)
        => Outcome("Done");
}

/// <summary>
/// Starts when a change is submitted.
/// </summary>
public sealed class ChangeSubmittedEvent : ChangeEventActivity
{
    /// <summary>
    /// Initializes a new instance of the <see cref="ChangeSubmittedEvent"/> class.
    /// </summary>
    /// <param name="stringLocalizer">The string localizer.</param>
    public ChangeSubmittedEvent(IStringLocalizer<ChangeSubmittedEvent> stringLocalizer)
        : base(stringLocalizer)
    {
    }

    /// <inheritdoc/>
    public override string Name => TicketsCmdbConstants.Events.ChangeSubmitted;

    /// <inheritdoc/>
    public override LocalizedString DisplayText => S["Change Submitted"];
}

/// <summary>
/// Starts when every CAB stage approved a change.
/// </summary>
public sealed class ChangeApprovedEvent : ChangeEventActivity
{
    /// <summary>
    /// Initializes a new instance of the <see cref="ChangeApprovedEvent"/> class.
    /// </summary>
    /// <param name="stringLocalizer">The string localizer.</param>
    public ChangeApprovedEvent(IStringLocalizer<ChangeApprovedEvent> stringLocalizer)
        : base(stringLocalizer)
    {
    }

    /// <inheritdoc/>
    public override string Name => TicketsCmdbConstants.Events.ChangeApproved;

    /// <inheritdoc/>
    public override LocalizedString DisplayText => S["Change Approved"];
}

/// <summary>
/// Starts when a CAB stage rejected a change.
/// </summary>
public sealed class ChangeRejectedEvent : ChangeEventActivity
{
    /// <summary>
    /// Initializes a new instance of the <see cref="ChangeRejectedEvent"/> class.
    /// </summary>
    /// <param name="stringLocalizer">The string localizer.</param>
    public ChangeRejectedEvent(IStringLocalizer<ChangeRejectedEvent> stringLocalizer)
        : base(stringLocalizer)
    {
    }

    /// <inheritdoc/>
    public override string Name => TicketsCmdbConstants.Events.ChangeRejected;

    /// <inheritdoc/>
    public override LocalizedString DisplayText => S["Change Rejected"];
}

/// <summary>
/// Starts when a change is implemented.
/// </summary>
public sealed class ChangeImplementedEvent : ChangeEventActivity
{
    /// <summary>
    /// Initializes a new instance of the <see cref="ChangeImplementedEvent"/> class.
    /// </summary>
    /// <param name="stringLocalizer">The string localizer.</param>
    public ChangeImplementedEvent(IStringLocalizer<ChangeImplementedEvent> stringLocalizer)
        : base(stringLocalizer)
    {
    }

    /// <inheritdoc/>
    public override string Name => TicketsCmdbConstants.Events.ChangeImplemented;

    /// <inheritdoc/>
    public override LocalizedString DisplayText => S["Change Implemented"];
}

/// <summary>
/// Starts when a change failed and was backed out.
/// </summary>
public sealed class ChangeBackedOutEvent : ChangeEventActivity
{
    /// <summary>
    /// Initializes a new instance of the <see cref="ChangeBackedOutEvent"/> class.
    /// </summary>
    /// <param name="stringLocalizer">The string localizer.</param>
    public ChangeBackedOutEvent(IStringLocalizer<ChangeBackedOutEvent> stringLocalizer)
        : base(stringLocalizer)
    {
    }

    /// <inheritdoc/>
    public override string Name => TicketsCmdbConstants.Events.ChangeBackedOut;

    /// <inheritdoc/>
    public override LocalizedString DisplayText => S["Change Backed Out"];
}

/// <summary>
/// Starts whenever a change moves to another state.
/// </summary>
public sealed class ChangeStateChangedEvent : ChangeEventActivity
{
    /// <summary>
    /// Initializes a new instance of the <see cref="ChangeStateChangedEvent"/> class.
    /// </summary>
    /// <param name="stringLocalizer">The string localizer.</param>
    public ChangeStateChangedEvent(IStringLocalizer<ChangeStateChangedEvent> stringLocalizer)
        : base(stringLocalizer)
    {
    }

    /// <inheritdoc/>
    public override string Name => TicketsCmdbConstants.Events.ChangeStateChanged;

    /// <inheritdoc/>
    public override LocalizedString DisplayText => S["Change State Changed"];
}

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

/// <summary>
/// Shows a change event, which has no settings.
/// </summary>
/// <typeparam name="TActivity">The event.</typeparam>
public sealed class ChangeEventDisplayDriver<TActivity> : ActivityDisplayDriver<TActivity>
    where TActivity : ChangeEventActivity
{
}

/// <summary>
/// The settings of <see cref="MoveChangeTask"/>.
/// </summary>
public class MoveChangeTaskViewModel
{
    /// <summary>
    /// Gets or sets the change's ticket id (Liquid).
    /// </summary>
    public string TicketId { get; set; }

    /// <summary>
    /// Gets or sets the state.
    /// </summary>
    public ChangeState State { get; set; } = ChangeState.Assessment;
}

/// <summary>
/// Shows and edits <see cref="MoveChangeTask"/>.
/// </summary>
public sealed class MoveChangeTaskDisplayDriver : ActivityDisplayDriver<MoveChangeTask, MoveChangeTaskViewModel>
{
    private static readonly LocalizationSource _settingsSource = LocalizationSource.Create<MoveChangeTaskDisplayDriver>("Settings");

    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="MoveChangeTaskDisplayDriver"/> class.
    /// </summary>
    /// <param name="stringLocalizer">The string localizer.</param>
    public MoveChangeTaskDisplayDriver(IStringLocalizer<MoveChangeTaskDisplayDriver> stringLocalizer)
    {
        S = stringLocalizer;
    }

    /// <inheritdoc/>
    public override IDisplayResult Edit(MoveChangeTask activity, BuildEditorContext context)
        => Initialize<MoveChangeTaskViewModel>($"{ActivityName}_Fields_Edit", model => EditActivityAsync(activity, model))
            .Location(l => l.Zone("Content", "1").Card(_settingsSource, "10"));

    /// <inheritdoc/>
    protected override void EditActivity(MoveChangeTask activity, MoveChangeTaskViewModel model)
    {
        model.TicketId = activity.TicketId;
        model.State = activity.State;
    }

    /// <inheritdoc/>
    protected override void UpdateActivity(MoveChangeTaskViewModel model, MoveChangeTask activity)
    {
        activity.TicketId = model.TicketId?.Trim();
        activity.State = model.State;
    }
}

/// <summary>
/// Starts the change events after a change moves.
/// </summary>
internal sealed class ChangeWorkflowObserver : IChangeObserver
{
    public Task StateChangedAsync(ContentItem ticket, ChangeState from, ChangeState to, CancellationToken cancellationToken = default)
    {
        var change = ticket.GetOrCreate<ChangePart>();
        var part = ticket.GetOrCreate<TicketPart>();
        var input = new Dictionary<string, object>
        {
            ["TicketId"] = ticket.ContentItemId,
            ["Number"] = part.Number,
            ["DeskId"] = part.DeskId,
            ["ChangeType"] = change.Type.ToString(),
            ["Risk"] = change.Risk.ToString(),
            ["From"] = from.ToString(),
            ["State"] = to.ToString(),
            ["ApprovalOutcome"] = change.ApprovalOutcome.ToString(),
        };
        var names = new List<string> { TicketsCmdbConstants.Events.ChangeStateChanged };

        switch (to)
        {
            case ChangeState.Assessment:
                names.Add(TicketsCmdbConstants.Events.ChangeSubmitted);
                break;
            case ChangeState.Approved:
                names.Add(TicketsCmdbConstants.Events.ChangeApproved);
                break;
            case ChangeState.Rejected:
                names.Add(TicketsCmdbConstants.Events.ChangeRejected);
                break;
            case ChangeState.Implemented:
                names.Add(TicketsCmdbConstants.Events.ChangeImplemented);
                break;
            case ChangeState.BackedOut:
                names.Add(TicketsCmdbConstants.Events.ChangeBackedOut);
                break;
        }

        ShellScope.AddDeferredTask(async scope =>
        {
            var workflows = scope.ServiceProvider.GetRequiredService<IWorkflowManager>();

            foreach (var name in names)
            {
                await workflows.TriggerEventAsync(name, input, ticket.ContentItemId);
            }
        });

        return Task.CompletedTask;
    }
}

/// <summary>
/// Describes a change event to CrestApps Recipes.
/// </summary>
internal abstract class ChangeEventSchema : WorkflowActivitySchemaDefinitionBase
{
    protected const string Input = "Input: TicketId, Number, DeskId, ChangeType, Risk, From, State and ApprovalOutcome.";

    protected override string Category => "Tickets";

    protected override IEnumerable<string> Outcomes => ["Done"];

    protected override IEnumerable<(string Name, JsonSchemaBuilder Schema)> GetPropertyDefinitions(WorkflowActivitySchemaContext context)
        => [];
}

internal sealed class ChangeSubmittedEventSchema : ChangeEventSchema
{
    public override string Name => TicketsCmdbConstants.Events.ChangeSubmitted;

    protected override string DisplayText => "Change Submitted";

    protected override string Description => "Starts when a change is submitted and its risk is scored. " + Input;
}

internal sealed class ChangeApprovedEventSchema : ChangeEventSchema
{
    public override string Name => TicketsCmdbConstants.Events.ChangeApproved;

    protected override string DisplayText => "Change Approved";

    protected override string Description => "Starts when every stage of a change's CAB approved it. " + Input;
}

internal sealed class ChangeRejectedEventSchema : ChangeEventSchema
{
    public override string Name => TicketsCmdbConstants.Events.ChangeRejected;

    protected override string DisplayText => "Change Rejected";

    protected override string Description => "Starts when a stage of a change's CAB rejected it. " + Input;
}

internal sealed class ChangeImplementedEventSchema : ChangeEventSchema
{
    public override string Name => TicketsCmdbConstants.Events.ChangeImplemented;

    protected override string DisplayText => "Change Implemented";

    protected override string Description => "Starts when a change is implemented. " + Input;
}

internal sealed class ChangeBackedOutEventSchema : ChangeEventSchema
{
    public override string Name => TicketsCmdbConstants.Events.ChangeBackedOut;

    protected override string DisplayText => "Change Backed Out";

    protected override string Description => "Starts when a change failed and was backed out. " + Input;
}

internal sealed class ChangeStateChangedEventSchema : ChangeEventSchema
{
    public override string Name => TicketsCmdbConstants.Events.ChangeStateChanged;

    protected override string DisplayText => "Change State Changed";

    protected override string Description => "Starts whenever a change moves to another state. " + Input;
}

/// <summary>
/// Describes <see cref="MoveChangeTask"/> to CrestApps Recipes.
/// </summary>
internal sealed class MoveChangeTaskSchema : WorkflowActivitySchemaDefinitionBase
{
    public override string Name => nameof(MoveChangeTask);

    protected override string DisplayText => "Move Change";

    protected override string Description => "Moves a change to a state a person could move it to: Assessment (submit), Scheduled, Implementing, Implemented, BackedOut, Review or Closed.";

    protected override string Category => "Tickets";

    protected override IEnumerable<string> Outcomes => ["Done", "Refused"];

    protected override IEnumerable<(string Name, JsonSchemaBuilder Schema)> GetPropertyDefinitions(WorkflowActivitySchemaContext context)
    {
        yield return ("TicketId", WorkflowActivitySchemaBuilders.String("The change's ticket id. A plain string that supports Liquid."));
        yield return ("State", new JsonSchemaBuilder().Type(SchemaValueType.String).Enum(ChangeStateMachine.ManualStates.Select(state => state.ToString()).ToArray()).Description("The state to move the change to."));
    }
}

using CrestApps.OrchardCore.AI.Suggestions.Models;
using CrestApps.OrchardCore.AI.Suggestions.Services;
using CrestApps.OrchardCore.Recipes.Core.Schemas.Workflows;
using Json.Schema;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.DisplayManagement.Views;
using OrchardCore.Environment.Shell.Scope;
using OrchardCore.Localization;
using OrchardCore.Workflows.Abstractions.Models;
using OrchardCore.Workflows.Activities;
using OrchardCore.Workflows.Display;
using OrchardCore.Workflows.Models;
using OrchardCore.Workflows.Services;

namespace CrestApps.OrchardCore.AI.Suggestions.Workflows;

/// <summary>
/// An event of AI suggestions: it has no settings and one outcome. Input: SuggestionId, Kind, SubjectKind, SubjectId,
/// UserId, Status, Confidence, Model and DecidedByUserId.
/// </summary>
public abstract class AISuggestionEventActivity : EventActivity
{
    /// <summary>
    /// Initializes a new instance of the <see cref="AISuggestionEventActivity"/> class.
    /// </summary>
    /// <param name="stringLocalizer">The string localizer.</param>
    protected AISuggestionEventActivity(IStringLocalizer stringLocalizer)
    {
        S = stringLocalizer;
    }

    /// <summary>Gets the string localizer.</summary>
    protected IStringLocalizer S { get; }

    /// <inheritdoc/>
    public override LocalizedString Category => S["Artificial intelligence"];

    /// <inheritdoc/>
    public override IEnumerable<Outcome> GetPossibleOutcomes(WorkflowExecutionContext workflowContext, ActivityContext activityContext)
        => [new Outcome(S["Done"])];

    /// <inheritdoc/>
    public override ActivityExecutionResult Resume(WorkflowExecutionContext workflowContext, ActivityContext activityContext)
        => Outcome("Done");
}

/// <summary>Starts when an AI model writes a suggestion.</summary>
public sealed class AISuggestionCreatedEvent(IStringLocalizer<AISuggestionCreatedEvent> stringLocalizer) : AISuggestionEventActivity(stringLocalizer)
{
    /// <inheritdoc/>
    public override string Name => nameof(AISuggestionCreatedEvent);

    /// <inheritdoc/>
    public override LocalizedString DisplayText => S["AI Suggestion Created"];
}

/// <summary>Starts when a person accepts an AI suggestion.</summary>
public sealed class AISuggestionAcceptedEvent(IStringLocalizer<AISuggestionAcceptedEvent> stringLocalizer) : AISuggestionEventActivity(stringLocalizer)
{
    /// <inheritdoc/>
    public override string Name => nameof(AISuggestionAcceptedEvent);

    /// <inheritdoc/>
    public override LocalizedString DisplayText => S["AI Suggestion Accepted"];
}

/// <summary>Starts when a person rejects an AI suggestion.</summary>
public sealed class AISuggestionRejectedEvent(IStringLocalizer<AISuggestionRejectedEvent> stringLocalizer) : AISuggestionEventActivity(stringLocalizer)
{
    /// <inheritdoc/>
    public override string Name => nameof(AISuggestionRejectedEvent);

    /// <inheritdoc/>
    public override LocalizedString DisplayText => S["AI Suggestion Rejected"];
}

/// <summary>Starts when a rule applies an AI suggestion on its own, such as a triage above its desk's threshold.</summary>
public sealed class AISuggestionAutoAppliedEvent(IStringLocalizer<AISuggestionAutoAppliedEvent> stringLocalizer) : AISuggestionEventActivity(stringLocalizer)
{
    /// <inheritdoc/>
    public override string Name => nameof(AISuggestionAutoAppliedEvent);

    /// <inheritdoc/>
    public override LocalizedString DisplayText => S["AI Suggestion Applied By a Rule"];
}

/// <summary>Starts when a person undoes what an AI suggestion changed.</summary>
public sealed class AISuggestionUndoneEvent(IStringLocalizer<AISuggestionUndoneEvent> stringLocalizer) : AISuggestionEventActivity(stringLocalizer)
{
    /// <inheritdoc/>
    public override string Name => nameof(AISuggestionUndoneEvent);

    /// <inheritdoc/>
    public override LocalizedString DisplayText => S["AI Suggestion Undone"];
}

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

/// <summary>
/// Shows an AI suggestion event, which has no settings.
/// </summary>
/// <typeparam name="TActivity">The event.</typeparam>
public sealed class AISuggestionEventDisplayDriver<TActivity> : ActivityDisplayDriver<TActivity>
    where TActivity : AISuggestionEventActivity
{
}

/// <summary>
/// Edits the <see cref="RejectAISuggestionTask"/>.
/// </summary>
public sealed class RejectAISuggestionTaskDisplayDriver : ActivityDisplayDriver<RejectAISuggestionTask, RejectAISuggestionTaskViewModel>
{
    private static readonly LocalizationSource _settingsSource = LocalizationSource.Create<RejectAISuggestionTaskDisplayDriver>("Settings");

    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="RejectAISuggestionTaskDisplayDriver"/> class.
    /// </summary>
    /// <param name="stringLocalizer">The string localizer.</param>
    public RejectAISuggestionTaskDisplayDriver(IStringLocalizer<RejectAISuggestionTaskDisplayDriver> stringLocalizer)
    {
        S = stringLocalizer;
    }

    /// <inheritdoc/>
    public override IDisplayResult Edit(RejectAISuggestionTask activity, BuildEditorContext context)
        => Initialize<RejectAISuggestionTaskViewModel>($"{ActivityName}_Fields_Edit", model => EditActivityAsync(activity, model))
            .Location(l => l.Zone("Content", "1").Card(_settingsSource, "10"));

    /// <inheritdoc/>
    protected override void EditActivity(RejectAISuggestionTask activity, RejectAISuggestionTaskViewModel model)
    {
        model.Suggestion = activity.Suggestion;
        model.Reason = activity.Reason;
    }

    /// <inheritdoc/>
    protected override void UpdateActivity(RejectAISuggestionTaskViewModel model, RejectAISuggestionTask activity)
    {
        activity.Suggestion = model.Suggestion;
        activity.Reason = model.Reason;
    }
}

/// <summary>
/// The settings of <see cref="RejectAISuggestionTask"/>.
/// </summary>
public class RejectAISuggestionTaskViewModel
{
    /// <summary>Gets or sets the suggestion's id.</summary>
    public string Suggestion { get; set; }

    /// <summary>Gets or sets why.</summary>
    public string Reason { get; set; }
}

/// <summary>
/// Starts the suggestion events once each change is saved.
/// </summary>
internal sealed class AISuggestionWorkflowObserver : IAISuggestionObserver
{
    public Task OnSuggestedAsync(AISuggestion suggestion, CancellationToken cancellationToken = default)
    {
        Trigger(nameof(AISuggestionCreatedEvent), suggestion);

        return Task.CompletedTask;
    }

    public Task OnDecidedAsync(AISuggestion suggestion, AISuggestionStatus previous, CancellationToken cancellationToken = default)
    {
        var eventName = suggestion.Status switch
        {
            AISuggestionStatus.Accepted => nameof(AISuggestionAcceptedEvent),
            AISuggestionStatus.Rejected => nameof(AISuggestionRejectedEvent),
            AISuggestionStatus.AutoApplied => nameof(AISuggestionAutoAppliedEvent),
            AISuggestionStatus.Undone => nameof(AISuggestionUndoneEvent),
            _ => null,
        };

        if (eventName is not null)
        {
            Trigger(eventName, suggestion);
        }

        return Task.CompletedTask;
    }

    private static void Trigger(string eventName, AISuggestion suggestion)
    {
        var input = new Dictionary<string, object>
        {
            ["SuggestionId"] = suggestion.ItemId,
            ["Kind"] = suggestion.Kind,
            ["SubjectKind"] = suggestion.Subject.Kind,
            ["SubjectId"] = suggestion.Subject.Id,
            ["UserId"] = suggestion.UserId,
            ["Status"] = suggestion.Status.ToString(),
            ["Confidence"] = suggestion.Confidence,
            ["Model"] = suggestion.Model,
            ["DecidedByUserId"] = suggestion.DecidedByUserId,
        };

        ShellScope.AddDeferredTask(scope => scope.ServiceProvider.GetRequiredService<IWorkflowManager>().TriggerEventAsync(eventName, input, suggestion.ItemId));
    }
}

/// <summary>
/// Describes an AI suggestion event to CrestApps Recipes.
/// </summary>
internal abstract class AISuggestionEventSchema : WorkflowActivitySchemaDefinitionBase
{
    protected const string InputText = " Input: SuggestionId, Kind, SubjectKind, SubjectId, UserId, Status, Confidence, Model and DecidedByUserId.";

    protected override string Category => "Artificial Intelligence";

    protected override IEnumerable<string> Outcomes => ["Done"];

    protected override IEnumerable<(string Name, JsonSchemaBuilder Schema)> GetPropertyDefinitions(WorkflowActivitySchemaContext context)
        => [];
}

internal sealed class AISuggestionCreatedEventSchema : AISuggestionEventSchema
{
    public override string Name => nameof(AISuggestionCreatedEvent);

    protected override string DisplayText => "AI Suggestion Created";

    protected override string Description => "Starts when an AI model writes a suggestion." + InputText;
}

internal sealed class AISuggestionAcceptedEventSchema : AISuggestionEventSchema
{
    public override string Name => nameof(AISuggestionAcceptedEvent);

    protected override string DisplayText => "AI Suggestion Accepted";

    protected override string Description => "Starts when a person accepts an AI suggestion." + InputText;
}

internal sealed class AISuggestionRejectedEventSchema : AISuggestionEventSchema
{
    public override string Name => nameof(AISuggestionRejectedEvent);

    protected override string DisplayText => "AI Suggestion Rejected";

    protected override string Description => "Starts when a person rejects an AI suggestion." + InputText;
}

internal sealed class AISuggestionAutoAppliedEventSchema : AISuggestionEventSchema
{
    public override string Name => nameof(AISuggestionAutoAppliedEvent);

    protected override string DisplayText => "AI Suggestion Applied By a Rule";

    protected override string Description => "Starts when a rule applies an AI suggestion on its own, such as a triage above its desk's confidence threshold." + InputText;
}

internal sealed class AISuggestionUndoneEventSchema : AISuggestionEventSchema
{
    public override string Name => nameof(AISuggestionUndoneEvent);

    protected override string DisplayText => "AI Suggestion Undone";

    protected override string Description => "Starts when a person undoes what an AI suggestion changed." + InputText;
}

internal sealed class RejectAISuggestionTaskSchema : WorkflowActivitySchemaDefinitionBase
{
    public override string Name => nameof(RejectAISuggestionTask);

    protected override string Category => "Artificial Intelligence";

    protected override IEnumerable<string> Outcomes => ["Done", "Refused", "NotFound"];

    protected override string DisplayText => "Reject AI Suggestion";

    protected override string Description => "Rejects a pending AI suggestion.";

    protected override IEnumerable<(string Name, JsonSchemaBuilder Schema)> GetPropertyDefinitions(WorkflowActivitySchemaContext context)
        =>
        [
            ("Suggestion", WorkflowActivitySchemaBuilders.String("The suggestion's id. A plain string that supports Liquid.")),
            ("Reason", WorkflowActivitySchemaBuilders.String("Why. A plain string that supports Liquid.")),
        ];
}

using CrestApps.OrchardCore.Records;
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

namespace CrestApps.OrchardCore.Resources.Workflows;

/// <summary>
/// A workflow event of record links. Its input holds the link: LinkId, From, FromKind, FromId, To, ToKind, ToId, Kind
/// and CreatedById.
/// </summary>
public abstract class RecordLinkEventActivity : EventActivity
{
    /// <summary>
    /// Initializes a new instance of the <see cref="RecordLinkEventActivity"/> class.
    /// </summary>
    /// <param name="stringLocalizer">The string localizer.</param>
    protected RecordLinkEventActivity(IStringLocalizer stringLocalizer)
    {
        S = stringLocalizer;
    }

    /// <summary>
    /// Gets the string localizer.
    /// </summary>
    protected IStringLocalizer S { get; }

    /// <inheritdoc />
    public override LocalizedString Category => S["Records"];

    /// <summary>
    /// Gets or sets the link kind the event starts for; empty for every kind.
    /// </summary>
    public string LinkKind
    {
        get => GetProperty<string>();
        set => SetProperty(value);
    }

    /// <summary>
    /// Gets or sets the record kind either end must have for the event to start, such as Ticket; empty for any.
    /// </summary>
    public string RecordKind
    {
        get => GetProperty<string>();
        set => SetProperty(value);
    }

    /// <inheritdoc />
    public override bool CanExecute(WorkflowExecutionContext workflowContext, ActivityContext activityContext)
        => Matches(LinkKind, workflowContext, "Kind")
            && (string.IsNullOrWhiteSpace(RecordKind) || Matches(RecordKind, workflowContext, "FromKind") || Matches(RecordKind, workflowContext, "ToKind"));

    /// <inheritdoc />
    public override IEnumerable<Outcome> GetPossibleOutcomes(WorkflowExecutionContext workflowContext, ActivityContext activityContext)
        => [new Outcome(S["Done"])];

    /// <inheritdoc />
    public override ActivityExecutionResult Resume(WorkflowExecutionContext workflowContext, ActivityContext activityContext)
        => Outcome("Done");

    private static bool Matches(string expected, WorkflowExecutionContext workflowContext, string input)
        => string.IsNullOrWhiteSpace(expected)
            || (workflowContext.Input.TryGetValue(input, out var value) && string.Equals(value as string, expected.Trim(), StringComparison.OrdinalIgnoreCase));
}

/// <summary>
/// Starts when a person links two records.
/// </summary>
public sealed class RecordLinkCreatedEvent : RecordLinkEventActivity
{
    /// <summary>
    /// Initializes a new instance of the <see cref="RecordLinkCreatedEvent"/> class.
    /// </summary>
    /// <param name="stringLocalizer">The string localizer.</param>
    public RecordLinkCreatedEvent(IStringLocalizer<RecordLinkCreatedEvent> stringLocalizer)
        : base(stringLocalizer)
    {
    }

    /// <inheritdoc />
    public override string Name => nameof(RecordLinkCreatedEvent);

    /// <inheritdoc />
    public override LocalizedString DisplayText => S["Record Link Created"];
}

/// <summary>
/// Starts when a person removes the link between two records.
/// </summary>
public sealed class RecordLinkRemovedEvent : RecordLinkEventActivity
{
    /// <summary>
    /// Initializes a new instance of the <see cref="RecordLinkRemovedEvent"/> class.
    /// </summary>
    /// <param name="stringLocalizer">The string localizer.</param>
    public RecordLinkRemovedEvent(IStringLocalizer<RecordLinkRemovedEvent> stringLocalizer)
        : base(stringLocalizer)
    {
    }

    /// <inheritdoc />
    public override string Name => nameof(RecordLinkRemovedEvent);

    /// <inheritdoc />
    public override LocalizedString DisplayText => S["Record Link Removed"];
}

/// <summary>
/// Displays a record link event in the workflow editor.
/// </summary>
/// <typeparam name="TActivity">The event.</typeparam>
public sealed class RecordLinkEventDisplayDriver<TActivity> : ActivityDisplayDriver<TActivity, RecordLinkEventViewModel>
    where TActivity : RecordLinkEventActivity
{
    private static readonly LocalizationSource _settingsSource = LocalizationSource.Create<RecordLinkEventDisplayDriver<TActivity>>("Settings");

    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="RecordLinkEventDisplayDriver{TActivity}"/> class.
    /// </summary>
    /// <param name="stringLocalizer">The string localizer.</param>
    public RecordLinkEventDisplayDriver(IStringLocalizer<RecordLinkEventDisplayDriver<TActivity>> stringLocalizer)
    {
        S = stringLocalizer;
    }

    /// <inheritdoc />
    public override IDisplayResult Edit(TActivity activity, BuildEditorContext context)
        => Initialize<RecordLinkEventViewModel>($"{ActivityName}_Fields_Edit", model => EditActivityAsync(activity, model))
            .Location(l => l.Zone("Content", "1").Card(_settingsSource, "10"));

    /// <inheritdoc />
    protected override void EditActivity(TActivity activity, RecordLinkEventViewModel model)
    {
        model.LinkKind = activity.LinkKind;
        model.RecordKind = activity.RecordKind;
    }

    /// <inheritdoc />
    protected override void UpdateActivity(RecordLinkEventViewModel model, TActivity activity)
    {
        activity.LinkKind = string.IsNullOrWhiteSpace(model.LinkKind) ? null : model.LinkKind.Trim();
        activity.RecordKind = string.IsNullOrWhiteSpace(model.RecordKind) ? null : model.RecordKind.Trim();
    }
}

/// <summary>
/// The editor of a record link event.
/// </summary>
public class RecordLinkEventViewModel
{
    /// <summary>
    /// Gets or sets the link kind, or empty for every kind.
    /// </summary>
    public string LinkKind { get; set; }

    /// <summary>
    /// Gets or sets the record kind either end must have, or empty for any.
    /// </summary>
    public string RecordKind { get; set; }
}

/// <summary>
/// Starts the record link workflow events after the unit of work is saved. The correlation id is the link's id.
/// </summary>
internal sealed class RecordLinkWorkflowObserver : IRecordLinkObserver
{
    public Task LinkedAsync(RecordLink link, CancellationToken cancellationToken = default)
        => TriggerAsync(nameof(RecordLinkCreatedEvent), link);

    public Task UnlinkedAsync(RecordLink link, CancellationToken cancellationToken = default)
        => TriggerAsync(nameof(RecordLinkRemovedEvent), link);

    internal static Dictionary<string, object> Input(RecordLink link)
        => new()
        {
            ["LinkId"] = link.ItemId,
            ["From"] = link.From.ToString(),
            ["FromKind"] = link.From.Kind,
            ["FromId"] = link.From.Id,
            ["To"] = link.To.ToString(),
            ["ToKind"] = link.To.Kind,
            ["ToId"] = link.To.Id,
            ["Kind"] = link.Kind,
            ["CreatedById"] = link.CreatedById,
        };

    private static Task TriggerAsync(string name, RecordLink link)
    {
        var input = Input(link);

        ShellScope.AddDeferredTask(scope => scope.ServiceProvider.GetRequiredService<IWorkflowManager>().TriggerEventAsync(name, input, link.ItemId));

        return Task.CompletedTask;
    }
}

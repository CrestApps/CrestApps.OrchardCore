using Microsoft.Extensions.Localization;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.DisplayManagement.Views;
using OrchardCore.Localization;
using OrchardCore.Workflows.Abstractions.Models;
using OrchardCore.Workflows.Activities;
using OrchardCore.Workflows.Display;
using OrchardCore.Workflows.Models;

namespace CrestApps.OrchardCore.Boards.Workflows;

/// <summary>
/// A workflow event of the Boards module, which can be narrowed to the boards of one source.
/// </summary>
public abstract class BoardEventActivity : EventActivity
{
    /// <summary>
    /// Initializes a new instance of the <see cref="BoardEventActivity"/> class.
    /// </summary>
    /// <param name="stringLocalizer">The string localizer.</param>
    protected BoardEventActivity(IStringLocalizer stringLocalizer)
    {
        S = stringLocalizer;
    }

    /// <summary>
    /// Gets the string localizer.
    /// </summary>
    protected IStringLocalizer S { get; }

    /// <inheritdoc />
    public override LocalizedString Category => S["Boards"];

    /// <summary>
    /// Gets or sets the kind of board source the event starts for, such as Ticket; empty for every source.
    /// </summary>
    public string Source
    {
        get => GetProperty<string>();
        set => SetProperty(value);
    }

    /// <inheritdoc />
    public override bool CanExecute(WorkflowExecutionContext workflowContext, ActivityContext activityContext)
        => string.IsNullOrWhiteSpace(Source)
            || (workflowContext.Input.TryGetValue("Source", out var source) && string.Equals(source as string, Source.Trim(), StringComparison.OrdinalIgnoreCase));

    /// <inheritdoc />
    public override IEnumerable<Outcome> GetPossibleOutcomes(WorkflowExecutionContext workflowContext, ActivityContext activityContext)
        => [new Outcome(S["Done"])];

    /// <inheritdoc />
    public override ActivityExecutionResult Resume(WorkflowExecutionContext workflowContext, ActivityContext activityContext)
        => Outcome("Done");
}

/// <summary>
/// Starts when a board is created.
/// </summary>
public sealed class BoardCreatedEvent : BoardEventActivity
{
    /// <summary>
    /// Initializes a new instance of the <see cref="BoardCreatedEvent"/> class.
    /// </summary>
    /// <param name="stringLocalizer">The string localizer.</param>
    public BoardCreatedEvent(IStringLocalizer<BoardCreatedEvent> stringLocalizer)
        : base(stringLocalizer)
    {
    }

    /// <inheritdoc />
    public override string Name => BoardsConstants.WorkflowEvents.BoardCreated;

    /// <inheritdoc />
    public override LocalizedString DisplayText => S["Board Created"];
}

/// <summary>
/// Starts when a board is changed.
/// </summary>
public sealed class BoardUpdatedEvent : BoardEventActivity
{
    /// <summary>
    /// Initializes a new instance of the <see cref="BoardUpdatedEvent"/> class.
    /// </summary>
    /// <param name="stringLocalizer">The string localizer.</param>
    public BoardUpdatedEvent(IStringLocalizer<BoardUpdatedEvent> stringLocalizer)
        : base(stringLocalizer)
    {
    }

    /// <inheritdoc />
    public override string Name => BoardsConstants.WorkflowEvents.BoardUpdated;

    /// <inheritdoc />
    public override LocalizedString DisplayText => S["Board Updated"];
}

/// <summary>
/// Starts when a board is deleted.
/// </summary>
public sealed class BoardDeletedEvent : BoardEventActivity
{
    /// <summary>
    /// Initializes a new instance of the <see cref="BoardDeletedEvent"/> class.
    /// </summary>
    /// <param name="stringLocalizer">The string localizer.</param>
    public BoardDeletedEvent(IStringLocalizer<BoardDeletedEvent> stringLocalizer)
        : base(stringLocalizer)
    {
    }

    /// <inheritdoc />
    public override string Name => BoardsConstants.WorkflowEvents.BoardDeleted;

    /// <inheritdoc />
    public override LocalizedString DisplayText => S["Board Deleted"];
}

/// <summary>
/// Starts when a card is moved to another column of a board, after its source moved the record.
/// </summary>
public sealed class BoardCardMovedEvent : BoardEventActivity
{
    /// <summary>
    /// Initializes a new instance of the <see cref="BoardCardMovedEvent"/> class.
    /// </summary>
    /// <param name="stringLocalizer">The string localizer.</param>
    public BoardCardMovedEvent(IStringLocalizer<BoardCardMovedEvent> stringLocalizer)
        : base(stringLocalizer)
    {
    }

    /// <inheritdoc />
    public override string Name => BoardsConstants.WorkflowEvents.CardMoved;

    /// <inheritdoc />
    public override LocalizedString DisplayText => S["Board Card Moved"];
}

/// <summary>
/// Displays a Boards workflow event in the workflow editor.
/// </summary>
/// <typeparam name="TActivity">The event.</typeparam>
public sealed class BoardEventActivityDisplayDriver<TActivity> : ActivityDisplayDriver<TActivity, BoardEventViewModel>
    where TActivity : BoardEventActivity
{
    private static readonly LocalizationSource _settingsSource = LocalizationSource.Create<BoardEventActivityDisplayDriver<TActivity>>("Settings");

    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="BoardEventActivityDisplayDriver{TActivity}"/> class.
    /// </summary>
    /// <param name="stringLocalizer">The string localizer.</param>
    public BoardEventActivityDisplayDriver(IStringLocalizer<BoardEventActivityDisplayDriver<TActivity>> stringLocalizer)
    {
        S = stringLocalizer;
    }

    /// <inheritdoc />
    public override IDisplayResult Edit(TActivity activity, BuildEditorContext context)
        => Initialize<BoardEventViewModel>($"{ActivityName}_Fields_Edit", model => EditActivityAsync(activity, model))
            .Location(l => l.Zone("Content", "1").Card(_settingsSource, "10"));

    /// <inheritdoc />
    protected override void EditActivity(TActivity activity, BoardEventViewModel model)
        => model.Source = activity.Source;

    /// <inheritdoc />
    protected override void UpdateActivity(BoardEventViewModel model, TActivity activity)
        => activity.Source = string.IsNullOrWhiteSpace(model.Source) ? null : model.Source.Trim();
}

/// <summary>
/// The editor of a board event: the kind of board source it starts for.
/// </summary>
public class BoardEventViewModel
{
    /// <summary>
    /// Gets or sets the source's kind, or empty for every source.
    /// </summary>
    public string Source { get; set; }
}

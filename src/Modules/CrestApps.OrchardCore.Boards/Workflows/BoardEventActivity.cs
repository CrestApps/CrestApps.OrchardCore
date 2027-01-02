using Microsoft.Extensions.Localization;
using OrchardCore.Workflows.Abstractions.Models;
using OrchardCore.Workflows.Activities;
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

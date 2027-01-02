using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using OrchardCore.Workflows.Abstractions.Models;
using OrchardCore.Workflows.Activities;
using OrchardCore.Workflows.Models;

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

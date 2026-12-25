using CrestApps.OrchardCore.Psa.Analytics.Models;
using CrestApps.OrchardCore.Psa.Analytics.Services;
using CrestApps.OrchardCore.Recipes.Core.Schemas.Workflows;
using Json.Schema;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using OrchardCore.Environment.Shell.Scope;
using OrchardCore.Workflows.Abstractions.Models;
using OrchardCore.Workflows.Activities;
using OrchardCore.Workflows.Display;
using OrchardCore.Workflows.Models;
using OrchardCore.Workflows.Services;

namespace CrestApps.OrchardCore.Psa.Analytics.Workflows;

/// <summary>
/// Starts when the nightly PSA KPI snapshot is kept. Its input is the day (<c>Date</c>, <c>yyyy-MM-dd</c>) and every
/// KPI of the snapshot by name.
/// </summary>
public sealed class PsaKpiSnapshotTakenEvent : EventActivity
{
    /// <summary>The name of the event.</summary>
    public const string EventName = nameof(PsaKpiSnapshotTakenEvent);

    internal readonly IStringLocalizer S;

    public PsaKpiSnapshotTakenEvent(IStringLocalizer<PsaKpiSnapshotTakenEvent> stringLocalizer)
    {
        S = stringLocalizer;
    }

    /// <inheritdoc/>
    public override string Name => EventName;

    /// <inheritdoc/>
    public override LocalizedString DisplayText => S["PSA KPI Snapshot Taken"];

    /// <inheritdoc/>
    public override LocalizedString Category => S["PSA"];

    /// <inheritdoc/>
    public override IEnumerable<Outcome> GetPossibleOutcomes(WorkflowExecutionContext workflowContext, ActivityContext activityContext)
        => [new Outcome(S["Done"])];

    /// <inheritdoc/>
    public override ActivityExecutionResult Resume(WorkflowExecutionContext workflowContext, ActivityContext activityContext)
        => Outcome("Done");
}

/// <summary>
/// Shows the snapshot event in the workflow editor.
/// </summary>
public sealed class PsaKpiSnapshotTakenEventDisplayDriver : ActivityDisplayDriver<PsaKpiSnapshotTakenEvent>
{
}

/// <summary>
/// Starts the snapshot event once the snapshot is saved.
/// </summary>
internal sealed class PsaKpiSnapshotWorkflowObserver : IPsaKpiSnapshotObserver
{
    public Task SnapshotTakenAsync(PsaKpiSnapshot snapshot)
    {
        var input = new Dictionary<string, object>(StringComparer.Ordinal)
        {
            ["Date"] = snapshot.Date.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture),
        };

        foreach (var (name, value) in snapshot.Values)
        {
            input[name] = value;
        }

        ShellScope.AddDeferredTask(scope => scope.ServiceProvider.GetRequiredService<IWorkflowManager>().TriggerEventAsync(PsaKpiSnapshotTakenEvent.EventName, input, snapshot.ItemId));

        return Task.CompletedTask;
    }
}

/// <summary>
/// Describes the snapshot event to CrestApps Recipes.
/// </summary>
internal sealed class PsaKpiSnapshotTakenEventSchema : WorkflowActivitySchemaDefinitionBase
{
    public override string Name => PsaKpiSnapshotTakenEvent.EventName;

    protected override string DisplayText => "PSA KPI Snapshot Taken";

    protected override string Description => "Starts when the nightly PSA KPI snapshot is kept. Input: Date and every KPI of the snapshot by name, such as UtilizationPercent and Dso.";

    protected override string Category => "PSA";

    protected override IEnumerable<string> Outcomes => ["Done"];

    protected override IEnumerable<(string Name, JsonSchemaBuilder Schema)> GetPropertyDefinitions(WorkflowActivitySchemaContext context)
        => [];
}

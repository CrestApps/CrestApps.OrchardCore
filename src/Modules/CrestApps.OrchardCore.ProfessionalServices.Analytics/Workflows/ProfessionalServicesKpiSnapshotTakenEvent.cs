using CrestApps.OrchardCore.ProfessionalServices.Analytics.Models;
using CrestApps.OrchardCore.ProfessionalServices.Analytics.Services;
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

namespace CrestApps.OrchardCore.ProfessionalServices.Analytics.Workflows;

/// <summary>
/// Starts when the nightly professional services KPI snapshot is kept. Its input is the day (<c>Date</c>, <c>yyyy-MM-dd</c>) and every
/// KPI of the snapshot by name.
/// </summary>
public sealed class ProfessionalServicesKpiSnapshotTakenEvent : EventActivity
{
    /// <summary>The name of the event.</summary>
    public const string EventName = nameof(ProfessionalServicesKpiSnapshotTakenEvent);

    internal readonly IStringLocalizer S;

    public ProfessionalServicesKpiSnapshotTakenEvent(IStringLocalizer<ProfessionalServicesKpiSnapshotTakenEvent> stringLocalizer)
    {
        S = stringLocalizer;
    }

    /// <inheritdoc/>
    public override string Name => EventName;

    /// <inheritdoc/>
    public override LocalizedString DisplayText => S["Professional Services KPI Snapshot Taken"];

    /// <inheritdoc/>
    public override LocalizedString Category => S["Professional Services"];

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
public sealed class ProfessionalServicesKpiSnapshotTakenEventDisplayDriver : ActivityDisplayDriver<ProfessionalServicesKpiSnapshotTakenEvent>
{
}

/// <summary>
/// Starts the snapshot event once the snapshot is saved.
/// </summary>
internal sealed class ProfessionalServicesKpiSnapshotWorkflowObserver : IProfessionalServicesKpiSnapshotObserver
{
    public Task SnapshotTakenAsync(ProfessionalServicesKpiSnapshot snapshot, CancellationToken cancellationToken = default)
    {
        var input = new Dictionary<string, object>(StringComparer.Ordinal)
        {
            ["Date"] = snapshot.Date.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture),
        };

        foreach (var (name, value) in snapshot.Values)
        {
            input[name] = value;
        }

        ShellScope.AddDeferredTask(scope => scope.ServiceProvider.GetRequiredService<IWorkflowManager>().TriggerEventAsync(ProfessionalServicesKpiSnapshotTakenEvent.EventName, input, snapshot.ItemId));

        return Task.CompletedTask;
    }
}

/// <summary>
/// Describes the snapshot event to CrestApps Recipes.
/// </summary>
internal sealed class ProfessionalServicesKpiSnapshotTakenEventSchema : WorkflowActivitySchemaDefinitionBase
{
    public override string Name => ProfessionalServicesKpiSnapshotTakenEvent.EventName;

    protected override string DisplayText => "Professional Services KPI Snapshot Taken";

    protected override string Description => "Starts when the nightly professional services KPI snapshot is kept. Input: Date and every KPI of the snapshot by name, such as UtilizationPercent and Dso.";

    protected override string Category => "Professional Services";

    protected override IEnumerable<string> Outcomes => ["Done"];

    protected override IEnumerable<(string Name, JsonSchemaBuilder Schema)> GetPropertyDefinitions(WorkflowActivitySchemaContext context)
        => [];
}

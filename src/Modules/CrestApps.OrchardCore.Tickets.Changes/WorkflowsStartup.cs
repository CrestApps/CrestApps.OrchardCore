using CrestApps.OrchardCore.Approvals;
using CrestApps.OrchardCore.Calendars;
using CrestApps.OrchardCore.Tickets.Changes.Services;
using CrestApps.OrchardCore.Tickets.Changes.Workflows;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Modules;
using OrchardCore.Workflows.Helpers;

namespace CrestApps.OrchardCore.Tickets.Changes;

/// <summary>
/// Starts workflows when a change moves, and moves a change from a task.
/// </summary>
[RequireFeatures(OrchardCoreFeatureIds.Workflows)]
public sealed class WorkflowsStartup : StartupBase
{
    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddActivity<ChangeSubmittedEvent, ChangeEventDisplayDriver<ChangeSubmittedEvent>>();
        services.AddActivity<ChangeApprovedEvent, ChangeEventDisplayDriver<ChangeApprovedEvent>>();
        services.AddActivity<ChangeRejectedEvent, ChangeEventDisplayDriver<ChangeRejectedEvent>>();
        services.AddActivity<ChangeImplementedEvent, ChangeEventDisplayDriver<ChangeImplementedEvent>>();
        services.AddActivity<ChangeBackedOutEvent, ChangeEventDisplayDriver<ChangeBackedOutEvent>>();
        services.AddActivity<ChangeStateChangedEvent, ChangeEventDisplayDriver<ChangeStateChangedEvent>>();
        services.AddActivity<MoveChangeTask, MoveChangeTaskDisplayDriver>();
        services.AddScoped<IChangeObserver, ChangeWorkflowObserver>();
    }
}

using CrestApps.Core.Services;
using CrestApps.OrchardCore.Tickets.Models;
using CrestApps.OrchardCore.Tickets.Services;
using CrestApps.OrchardCore.Tickets.Workflows;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using OrchardCore.Modules;
using OrchardCore.Workflows.Helpers;
using ISession = YesSql.ISession;

namespace CrestApps.OrchardCore.Tickets.Escalations;

/// <summary>
/// The escalation chain workflow events and tasks.
/// </summary>
[RequireFeatures(OrchardCoreFeatureIds.Workflows)]
public sealed class EscalationsWorkflowsStartup : StartupBase
{
    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        services.TryAddEnumerable(ServiceDescriptor.Scoped<ICatalogEntryHandler<TicketEscalationChain>, TicketEscalationChainWorkflowHandler>());
        services.TryAddEnumerable(ServiceDescriptor.Scoped<ITicketEscalationObserver, TicketEscalationWorkflowObserver>());
        services.AddActivity<TicketEscalationChainCreatedEvent, TicketRecordEventDisplayDriver<TicketEscalationChainCreatedEvent>>();
        services.AddActivity<TicketEscalationChainUpdatedEvent, TicketRecordEventDisplayDriver<TicketEscalationChainUpdatedEvent>>();
        services.AddActivity<TicketEscalationChainDeletedEvent, TicketRecordEventDisplayDriver<TicketEscalationChainDeletedEvent>>();
        services.AddActivity<TicketEscalationStepRunEvent, TicketRecordEventDisplayDriver<TicketEscalationStepRunEvent>>();
        services.AddActivity<SetTicketEscalationChainTask, TicketTaskDisplayDriver<SetTicketEscalationChainTask>>();
        services.AddActivity<RunTicketEscalationTask, TicketTaskDisplayDriver<RunTicketEscalationTask>>();
    }
}

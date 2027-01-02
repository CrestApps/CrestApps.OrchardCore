using CrestApps.Core.Services;
using CrestApps.OrchardCore.Tickets.Models;
using CrestApps.OrchardCore.Tickets.Services;
using CrestApps.OrchardCore.Tickets.Workflows;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using OrchardCore.Modules;
using OrchardCore.Workflows.Helpers;

namespace CrestApps.OrchardCore.Tickets.Recurring;

/// <summary>
/// The recurring ticket workflow events and tasks.
/// </summary>
[Feature(TicketsConstants.Features.Recurring)]
[RequireFeatures(OrchardCoreFeatureIds.Workflows)]
public sealed class RecurringWorkflowsStartup : StartupBase
{
    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        services.TryAddEnumerable(ServiceDescriptor.Scoped<ICatalogEntryHandler<RecurringTicketSchedule>, RecurringTicketScheduleWorkflowHandler>());
        services.TryAddEnumerable(ServiceDescriptor.Scoped<IRecurringTicketObserver, RecurringTicketWorkflowObserver>());
        services.AddActivity<RecurringTicketScheduleCreatedEvent, TicketRecordEventDisplayDriver<RecurringTicketScheduleCreatedEvent>>();
        services.AddActivity<RecurringTicketScheduleUpdatedEvent, TicketRecordEventDisplayDriver<RecurringTicketScheduleUpdatedEvent>>();
        services.AddActivity<RecurringTicketScheduleDeletedEvent, TicketRecordEventDisplayDriver<RecurringTicketScheduleDeletedEvent>>();
        services.AddActivity<RecurringTicketCreatedEvent, TicketRecordEventDisplayDriver<RecurringTicketCreatedEvent>>();
        services.AddActivity<RecurringTicketSkippedEvent, TicketRecordEventDisplayDriver<RecurringTicketSkippedEvent>>();
        services.AddActivity<RunRecurringTicketScheduleTask, TicketTaskDisplayDriver<RunRecurringTicketScheduleTask>>();
        services.AddActivity<SetRecurringTicketScheduleTask, TicketTaskDisplayDriver<SetRecurringTicketScheduleTask>>();
    }
}

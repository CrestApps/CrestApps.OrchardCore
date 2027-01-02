using CrestApps.OrchardCore.Tickets.Models;
using CrestApps.OrchardCore.Tickets.Workflows;
using CrestApps.Core.Services;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using OrchardCore.Modules;
using OrchardCore.Workflows.Helpers;

namespace CrestApps.OrchardCore.Tickets.Templates;

/// <summary>
/// The ticket template workflow events and the Create Ticket From Template task.
/// </summary>
[Feature(TicketsConstants.Features.Templates)]
[RequireFeatures(OrchardCoreFeatureIds.Workflows)]
public sealed class TemplatesWorkflowsStartup : StartupBase
{
    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        services.TryAddEnumerable(ServiceDescriptor.Scoped<ICatalogEntryHandler<TicketTemplate>, TicketTemplateWorkflowHandler>());
        services.AddActivity<TicketTemplateCreatedEvent, TicketRecordEventDisplayDriver<TicketTemplateCreatedEvent>>();
        services.AddActivity<TicketTemplateUpdatedEvent, TicketRecordEventDisplayDriver<TicketTemplateUpdatedEvent>>();
        services.AddActivity<TicketTemplateDeletedEvent, TicketRecordEventDisplayDriver<TicketTemplateDeletedEvent>>();
        services.AddActivity<CreateTicketFromTemplateTask, TicketTaskDisplayDriver<CreateTicketFromTemplateTask>>();
    }
}

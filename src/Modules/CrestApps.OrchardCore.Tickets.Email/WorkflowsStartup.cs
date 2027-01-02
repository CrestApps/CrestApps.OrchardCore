using CrestApps.Core.Services;
using CrestApps.OrchardCore.Tickets.Email.Models;
using CrestApps.OrchardCore.Tickets.Email.Services;
using CrestApps.OrchardCore.Tickets.Email.Workflows;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using OrchardCore.Modules;
using OrchardCore.Workflows.Helpers;

namespace CrestApps.OrchardCore.Tickets.Email;

/// <summary>
/// Starts workflows when an e-mail address mapping changes and when an e-mail reaches a ticket, and turns a mapping on or
/// off from a task.
/// </summary>
[RequireFeatures(OrchardCoreFeatureIds.Workflows)]
public sealed class WorkflowsStartup : StartupBase
{
    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddActivity<TicketEmailAddressChangedEvent, TicketEmailEventDisplayDriver<TicketEmailAddressChangedEvent>>();
        services.AddActivity<TicketEmailReceivedEvent, TicketEmailEventDisplayDriver<TicketEmailReceivedEvent>>();
        services.AddActivity<SetTicketEmailAddressEnabledTask, SetTicketEmailAddressEnabledTaskDisplayDriver>();
        services.TryAddEnumerable(ServiceDescriptor.Scoped<ICatalogEntryHandler<TicketEmailAddress>, TicketEmailAddressWorkflowHandler>());
        services.AddScoped<ITicketEmailObserver, TicketEmailWorkflowObserver>();
    }
}

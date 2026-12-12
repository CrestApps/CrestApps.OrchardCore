using CrestApps.Core.Services;
using CrestApps.OrchardCore.ServiceLevels.Services;
using CrestApps.OrchardCore.Tickets.Core.Handlers;
using CrestApps.OrchardCore.Tickets.Core.Indexes;
using CrestApps.OrchardCore.Tickets.Core.Services;
using CrestApps.OrchardCore.Tickets.Models;
using CrestApps.OrchardCore.Tickets.Services;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace CrestApps.OrchardCore.Tickets.Core;

/// <summary>
/// Registers the escalation chains.
/// </summary>
public static class TicketEscalationsServiceCollectionExtensions
{
    /// <summary>
    /// Registers the escalation chains, one document per chain in the service desk's collection, the service that runs
    /// them and the service-level observer that starts it.
    /// </summary>
    /// <param name="services">The services.</param>
    /// <returns>The services.</returns>
    public static IServiceCollection AddTicketEscalations(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);

        services.TryAddScoped<ICatalog<TicketEscalationChain>, TicketSettingsStore<TicketEscalationChain, TicketEscalationChainIndex>>();
        services.TryAddEnumerable(ServiceDescriptor.Scoped<ICatalogEntryHandler<TicketEscalationChain>, TicketSettingsRecordHandler<TicketEscalationChain>>());
        services.TryAddEnumerable(ServiceDescriptor.Scoped<ICatalogEntryHandler<TicketEscalationChain>, TicketEscalationChainHandler>());
        services.TryAddScoped<ITicketEscalationService, DefaultTicketEscalationService>();
        services.TryAddEnumerable(ServiceDescriptor.Scoped<IServiceLevelObserver, TicketEscalationServiceLevelObserver>());

        return services;
    }
}

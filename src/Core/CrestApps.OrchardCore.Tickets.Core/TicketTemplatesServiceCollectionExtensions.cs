using CrestApps.Core.Services;
using CrestApps.OrchardCore.Tickets.Core.Handlers;
using CrestApps.OrchardCore.Tickets.Core.Indexes;
using CrestApps.OrchardCore.Tickets.Core.Services;
using CrestApps.OrchardCore.Tickets.Models;
using CrestApps.OrchardCore.Tickets.Services;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace CrestApps.OrchardCore.Tickets.Core;

/// <summary>
/// Registers the ticket templates.
/// </summary>
public static class TicketTemplatesServiceCollectionExtensions
{
    /// <summary>
    /// Registers the ticket templates, one document per template in the service desk's collection, and the service that
    /// opens tickets from them.
    /// </summary>
    /// <param name="services">The services.</param>
    /// <returns>The services.</returns>
    public static IServiceCollection AddTicketTemplates(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);

        services.TryAddScoped<ICatalog<TicketTemplate>, TicketSettingsStore<TicketTemplate, TicketTemplateIndex>>();
        services.TryAddEnumerable(ServiceDescriptor.Scoped<ICatalogEntryHandler<TicketTemplate>, TicketSettingsRecordHandler<TicketTemplate>>());
        services.TryAddEnumerable(ServiceDescriptor.Scoped<ICatalogEntryHandler<TicketTemplate>, TicketTemplateHandler>());
        services.TryAddScoped<ITicketTemplateService, DefaultTicketTemplateService>();

        // A service catalog category's fulfilment opens its template's child tickets under an approved request.
        services.TryAddScoped<TicketFulfilment>();
        services.TryAddEnumerable(ServiceDescriptor.Scoped<ITicketObserver, TicketFulfilmentObserver>());

        return services;
    }
}

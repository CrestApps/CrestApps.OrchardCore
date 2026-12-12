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
/// Registers the recurring tickets.
/// </summary>
public static class RecurringTicketsServiceCollectionExtensions
{
    /// <summary>
    /// Registers the recurring ticket schedules, one document per schedule in the service desk's collection, and the
    /// service that runs them. Recurring tickets open their tickets from templates, so the templates come along.
    /// </summary>
    /// <param name="services">The services.</param>
    /// <returns>The services.</returns>
    public static IServiceCollection AddRecurringTickets(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);

        services.AddTicketTemplates();
        services.TryAddScoped<ICatalog<RecurringTicketSchedule>, TicketSettingsStore<RecurringTicketSchedule, RecurringTicketScheduleIndex>>();
        services.TryAddEnumerable(ServiceDescriptor.Scoped<ICatalogEntryHandler<RecurringTicketSchedule>, TicketSettingsRecordHandler<RecurringTicketSchedule>>());
        services.TryAddEnumerable(ServiceDescriptor.Scoped<ICatalogEntryHandler<RecurringTicketSchedule>, RecurringTicketScheduleHandler>());
        services.TryAddScoped<IRecurringTicketService, DefaultRecurringTicketService>();

        return services;
    }
}

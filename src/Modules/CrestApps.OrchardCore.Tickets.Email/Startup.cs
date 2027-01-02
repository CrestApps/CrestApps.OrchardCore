using CrestApps.Core.Services;
using CrestApps.OrchardCore.Core;
using CrestApps.OrchardCore.Omnichannel.Messaging.Email.Inbound;
using CrestApps.OrchardCore.Omnichannel.Messaging.Email.Quarantine;
using CrestApps.OrchardCore.Tickets.Core.Handlers;
using CrestApps.OrchardCore.Tickets.Core.Indexes;
using CrestApps.OrchardCore.Tickets.Core.Services;
using CrestApps.OrchardCore.Tickets.Email.BackgroundTasks;
using CrestApps.OrchardCore.Tickets.Email.Drivers;
using CrestApps.OrchardCore.Tickets.Email.Indexes;
using CrestApps.OrchardCore.Tickets.Email.Migrations;
using CrestApps.OrchardCore.Tickets.Email.Models;
using CrestApps.OrchardCore.Tickets.Email.Navigation;
using CrestApps.OrchardCore.Tickets.Email.Services;
using CrestApps.OrchardCore.Users.Core;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using OrchardCore.BackgroundTasks;
using OrchardCore.Data;
using OrchardCore.Data.Migration;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.Modules;
using OrchardCore.Navigation;

namespace CrestApps.OrchardCore.Tickets.Email;

/// <summary>
/// Registers the Tickets E-mail feature: the e-mail address mappings and their pages, the intake that takes the mapped
/// addresses' mail into tickets, the threads, and the route that answers from the mailbox.
/// </summary>
public sealed class Startup : StartupBase
{
    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        // The signed references use the tenant's keyed hash, whose key is kept in the tenant's database.
        services.AddTenantRemoteAddressProtector();

        services.AddDataMigration<TicketEmailMigrations>();
        services.AddIndexProvider<TicketSettingsRecordIndexProvider<TicketEmailAddress, TicketEmailAddressIndex>>();
        services.AddIndexProvider<TicketEmailThreadIndexProvider>();
        services.AddIndexProvider<TicketEmailMessageIndexProvider>();
        services.TryAddScoped<ICatalog<TicketEmailAddress>, TicketSettingsStore<TicketEmailAddress, TicketEmailAddressIndex>>();
        services.TryAddEnumerable(ServiceDescriptor.Scoped<ICatalogEntryHandler<TicketEmailAddress>, TicketSettingsRecordHandler<TicketEmailAddress>>());
        services.TryAddEnumerable(ServiceDescriptor.Scoped<ICatalogEntryHandler<TicketEmailAddress>, TicketEmailAddressHandler>());
        services.AddDisplayDriver<TicketEmailAddress, TicketEmailAddressDisplayDriver>();
        services.AddNavigationProvider<TicketEmailAdminMenu>();

        services.AddScoped<ITicketEmailThreads, TicketEmailThreads>();
        services.AddUserPrincipals();
        services.AddScoped<ITicketEmailPeople, TicketEmailPeople>();
        services.AddScoped<TicketEmailSenders>();
        services.AddScoped<TicketEmailReferences>();
        services.AddScoped<TicketEmailDesks>();
        services.AddScoped<TicketEmailFiles>();
        services.AddScoped<TicketEmailIntake>();
        services.AddLazy<TicketEmailIntake>();
        services.AddScoped<IEmailInboundConsumer>(sp => sp.GetRequiredService<TicketEmailIntake>());
        services.AddScoped<IEmailQuarantineReleaseHandler, TicketEmailQuarantineReleaseHandler>();
        services.TryAddEnumerable(ServiceDescriptor.Scoped<ITicketRequesterEmailRoute, TicketEmailRoute>());
        services.AddSingleton<IBackgroundTask, HeldTicketEmailBackgroundTask>();
    }
}

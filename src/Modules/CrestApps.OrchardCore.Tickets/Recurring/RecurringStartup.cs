using CrestApps.Core.Services;
using CrestApps.OrchardCore.Tickets.Core;
using CrestApps.OrchardCore.Tickets.Core.Indexes;
using CrestApps.OrchardCore.Tickets.Core.Handlers;
using CrestApps.OrchardCore.Tickets.Models;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Localization;
using OrchardCore;
using OrchardCore.BackgroundTasks;
using OrchardCore.Data;
using OrchardCore.Data.Migration;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.Modules;
using OrchardCore.Navigation;
using OrchardCore.Security.Permissions;

namespace CrestApps.OrchardCore.Tickets.Recurring;

/// <summary>
/// Registers recurring tickets: the schedules and their index, the service and background task that run them, the pages
/// under Service Desk &gt; Recurring Tickets and the permission.
/// </summary>
[Feature(TicketsConstants.Features.Recurring)]
public sealed class RecurringStartup : StartupBase
{
    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddDataMigration<RecurringTicketsMigrations>()
            .AddIndexProvider<RecurringTicketScheduleIndexProvider>();
        services.AddRecurringTickets();
        services.TryAddEnumerable(ServiceDescriptor.Scoped<ICatalogEntryHandler<RecurringTicketSchedule>, TicketSettingsRecordHandler<RecurringTicketSchedule>>());
        services.TryAddEnumerable(ServiceDescriptor.Scoped<ICatalogEntryHandler<RecurringTicketSchedule>, RecurringTicketScheduleHandler>());
        services.AddDisplayDriver<RecurringTicketSchedule, RecurringTicketScheduleDisplayDriver>();
        services.AddPermissionProvider<RecurringTicketsPermissionProvider>();
        services.AddNavigationProvider<RecurringTicketsAdminMenu>();
        services.AddSingleton<IBackgroundTask, RecurringTicketsBackgroundTask>();
    }
}

/// <summary>
/// Declares the Manage recurring tickets permission.
/// </summary>
internal sealed class RecurringTicketsPermissionProvider : IPermissionProvider
{
    private static readonly IEnumerable<Permission> _permissions = [TicketsPermissions.ManageRecurringTickets];

    public Task<IEnumerable<Permission>> GetPermissionsAsync()
        => Task.FromResult(_permissions);

    public IEnumerable<PermissionStereotype> GetDefaultStereotypes()
        => [new PermissionStereotype { Name = OrchardCoreConstants.Roles.Administrator, Permissions = _permissions }];
}

/// <summary>
/// Adds Recurring Tickets to the Service Desk menu, beside Desks, Statuses, Priorities and Templates.
/// </summary>
internal sealed class RecurringTicketsAdminMenu : AdminNavigationProvider
{
    internal readonly IStringLocalizer S;

    public RecurringTicketsAdminMenu(IStringLocalizer<RecurringTicketsAdminMenu> stringLocalizer)
    {
        S = stringLocalizer;
    }

    protected override ValueTask BuildAsync(NavigationBuilder builder)
    {
        builder.Add(S["Service desk"], serviceDesk => serviceDesk
            .Add(S["Recurring tickets"], S["Recurring tickets"].PrefixPosition("7"), recurring => recurring
                .Id("recurringTickets")
                .Action("Index", "RecurringTicketSchedules", TicketsConstants.Features.Tickets)
                .Permission(TicketsPermissions.ManageRecurringTickets)
                .LocalNav()));

        return ValueTask.CompletedTask;
    }
}

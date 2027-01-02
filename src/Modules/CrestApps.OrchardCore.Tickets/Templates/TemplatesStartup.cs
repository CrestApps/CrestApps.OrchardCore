using CrestApps.OrchardCore.Tickets.Core;
using CrestApps.OrchardCore.Tickets.Core.Indexes;
using CrestApps.OrchardCore.Tickets.Core.Handlers;
using CrestApps.OrchardCore.Tickets.Models;
using CrestApps.Core.Services;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Localization;
using OrchardCore;
using OrchardCore.Data;
using OrchardCore.Data.Migration;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.Modules;
using OrchardCore.Navigation;
using OrchardCore.Security.Permissions;

namespace CrestApps.OrchardCore.Tickets.Templates;

/// <summary>
/// Registers the ticket templates: the records and their index, the service that opens tickets from them, the pages
/// under Service Desk &gt; Templates and the permission.
/// </summary>
[Feature(TicketsConstants.Features.Templates)]
public sealed class TemplatesStartup : StartupBase
{
    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddDataMigration<TicketTemplatesMigrations>()
            .AddIndexProvider<TicketSettingsRecordIndexProvider<TicketTemplate, TicketTemplateIndex>>();
        services.AddTicketTemplates();
        services.TryAddEnumerable(ServiceDescriptor.Scoped<ICatalogEntryHandler<TicketTemplate>, TicketSettingsRecordHandler<TicketTemplate>>());
        services.TryAddEnumerable(ServiceDescriptor.Scoped<ICatalogEntryHandler<TicketTemplate>, TicketTemplateHandler>());
        services.AddDisplayDriver<TicketTemplate, TicketTemplateDisplayDriver>();
        services.AddPermissionProvider<TicketTemplatesPermissionProvider>();
        services.AddNavigationProvider<TicketTemplatesAdminMenu>();
    }
}

/// <summary>
/// Declares the Manage ticket templates permission.
/// </summary>
internal sealed class TicketTemplatesPermissionProvider : IPermissionProvider
{
    private static readonly IEnumerable<Permission> _permissions = [TicketsPermissions.ManageTicketTemplates];

    public Task<IEnumerable<Permission>> GetPermissionsAsync()
        => Task.FromResult(_permissions);

    public IEnumerable<PermissionStereotype> GetDefaultStereotypes()
        => [new PermissionStereotype { Name = OrchardCoreConstants.Roles.Administrator, Permissions = _permissions }];
}

/// <summary>
/// Adds Templates to the Service Desk menu, beside Desks, Statuses and Priorities.
/// </summary>
internal sealed class TicketTemplatesAdminMenu : AdminNavigationProvider
{
    internal readonly IStringLocalizer S;

    public TicketTemplatesAdminMenu(IStringLocalizer<TicketTemplatesAdminMenu> stringLocalizer)
    {
        S = stringLocalizer;
    }

    protected override ValueTask BuildAsync(NavigationBuilder builder)
    {
        builder.Add(S["Service desk"], serviceDesk => serviceDesk
            .Add(S["Templates"], S["Templates"].PrefixPosition("6"), templates => templates
                .Id("ticketTemplates")
                .Action("Index", "TicketTemplates", TicketsConstants.Features.Tickets)
                .Permission(TicketsPermissions.ManageTicketTemplates)
                .LocalNav()));

        return ValueTask.CompletedTask;
    }
}

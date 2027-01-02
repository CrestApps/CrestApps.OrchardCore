using CrestApps.OrchardCore.Approvals;
using CrestApps.OrchardCore.Approvals.Models;
using CrestApps.OrchardCore.Calendars;
using CrestApps.OrchardCore.Records;
using CrestApps.OrchardCore.Tickets.Changes.Approvals;
using CrestApps.OrchardCore.Tickets.Changes.Drivers;
using CrestApps.OrchardCore.Tickets.Changes.Handlers;
using CrestApps.OrchardCore.Tickets.Changes.Indexes;
using CrestApps.OrchardCore.Tickets.Changes.Migrations;
using CrestApps.OrchardCore.Tickets.Changes.Navigation;
using CrestApps.OrchardCore.Tickets.Changes.Services;
using CrestApps.OrchardCore.Tickets.Changes.ViewModels;
using CrestApps.OrchardCore.Tickets.Models;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using OrchardCore.ContentManagement;
using OrchardCore.ContentManagement.Display.ContentDisplay;
using OrchardCore.Data;
using OrchardCore.Data.Migration;
using OrchardCore.DataSources;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.Localization;
using OrchardCore.Modules;
using OrchardCore.Navigation;
using OrchardCore.Security.Permissions;

namespace CrestApps.OrchardCore.Tickets.Changes;

/// <summary>
/// Registers Tickets Changes: the Change part and ticket type, the change index, the change service and its state
/// machine, the Change approval type and its policy conditions, the change pages, the risk questionnaire under
/// Settings &gt; Service Desk, and the CausedBy and Implements link kinds.
/// </summary>
public sealed class Startup : StartupBase
{
    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddContentPart<ChangePart>()
            .UseDisplayDriver<ChangePartDisplayDriver>()
            .AddHandler<ChangePartHandler>();
        services.AddIndexProvider<ChangeIndexProvider>();
        services.AddDataMigration<ChangeMigrations>();
        services.AddPermissionProvider<ChangesPermissionsProvider>();

        services.TryAddScoped<ChangePlanTracker>();
        services.TryAddScoped<ChangeService>();
        services.AddLazy<ChangeService>();
        services.TryAddScoped<ChangeOverlapService>();
        services.AddApprovalType<ChangeApprovalTypeHandler>(TicketsCmdbConstants.Changes.ApprovalType, type =>
        {
            type.DisplayName = LocalizationSource.Create<Startup>("Change");
            type.Description = LocalizationSource.Create<Startup>("A change to the business's or a customer's configuration items, approved by its CAB before it is scheduled, or after it is implemented for an emergency change. Policies are chosen by the change's type and risk.");

            // A forwarded e-mail must not be enough to approve a change.
            type.RequireSignedInDecision = true;
        });
        services.AddDisplayDriver<ApprovalPolicy, ChangePolicyConditionsDisplayDriver>();

        services.AddRecordLinkKind(TicketsCmdbConstants.LinkKinds.CausedBy, TicketsCmdbConstants.LinkKinds.Caused, LocalizationSource.Create<Startup>("Caused by"), LocalizationSource.Create<Startup>("Caused"));
        services.AddRecordLinkKind(TicketsCmdbConstants.LinkKinds.Implements, TicketsCmdbConstants.LinkKinds.ImplementedBy, LocalizationSource.Create<Startup>("Implements"), LocalizationSource.Create<Startup>("Implemented by"));

        services.AddDisplayDriver<ChangeRow, ChangeRowDisplayDriver>();
        services.AddSiteDisplayDriver<ChangeRiskSettingsDisplayDriver>();
        services.AddSiteSettingsPermission(ChangeRiskSettingsDisplayDriver.GroupId, TicketsPermissions.ManageTicketSettings);
        services.AddNavigationProvider<ChangesAdminMenu>();
    }
}

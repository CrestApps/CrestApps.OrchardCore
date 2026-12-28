using CrestApps.OrchardCore.Approvals;
using CrestApps.OrchardCore.Approvals.Models;
using CrestApps.OrchardCore.Calendars;
using CrestApps.OrchardCore.Recipes.Core;
using CrestApps.OrchardCore.Recipes.Core.Schemas.Workflows;
using CrestApps.OrchardCore.Records;
using CrestApps.OrchardCore.Tickets.Changes.Approvals;
using CrestApps.OrchardCore.Tickets.Changes.Calendar;
using CrestApps.OrchardCore.Tickets.Changes.Drivers;
using CrestApps.OrchardCore.Tickets.Changes.Handlers;
using CrestApps.OrchardCore.Tickets.Changes.Indexes;
using CrestApps.OrchardCore.Tickets.Changes.Migrations;
using CrestApps.OrchardCore.Tickets.Changes.Navigation;
using CrestApps.OrchardCore.Tickets.Changes.Recipes;
using CrestApps.OrchardCore.Tickets.Changes.Reports;
using CrestApps.OrchardCore.Tickets.Changes.Services;
using CrestApps.OrchardCore.Tickets.Changes.ViewModels;
using CrestApps.OrchardCore.Tickets.Changes.Workflows;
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
using OrchardCore.Workflows.Helpers;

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

/// <summary>
/// Puts changes on the change calendar, a calendar of the Changes type this feature creates, whose events are free time
/// so changes never refuse each other.
/// </summary>
[RequireFeatures(CalendarsConstants.Features.Calendars)]
public sealed class CalendarStartup : StartupBase
{
    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddCalendarType(TicketsCmdbConstants.Changes.CalendarType, type => type
            .WithDisplayName(LocalizationSource.Create<CalendarStartup>("Changes"))
            .WithDescription(LocalizationSource.Create<CalendarStartup>("The planned windows of changes. Tickets Changes creates this calendar and keeps it up to date."))
            .WithIcon("fa-solid fa-code-branch")
            .WithColor("#e8590c")
            .WithPosition(65)
            .WithParentPage(LocalizationSource.Create<CalendarStartup>("Changes"), "TicketChanges")
            .ManagedByCode()
            .AddEventType(TicketsCmdbConstants.Changes.CalendarEventType, LocalizationSource.Create<CalendarStartup>("Change"), e => e.Color("#e8590c").Free()));

        services.TryAddScoped<ChangeCalendar>();
        services.AddScoped<IChangeObserver>(serviceProvider => serviceProvider.GetRequiredService<ChangeCalendar>());
        services.AddScoped<Tickets.Services.ITicketObserver>(serviceProvider => serviceProvider.GetRequiredService<ChangeCalendar>());
    }
}

/// <summary>
/// Starts workflows when a change moves, and moves a change from a task.
/// </summary>
[RequireFeatures(OrchardCoreFeatureIds.Workflows)]
public sealed class WorkflowsStartup : StartupBase
{
    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddActivity<ChangeSubmittedEvent, ChangeEventDisplayDriver<ChangeSubmittedEvent>>();
        services.AddActivity<ChangeApprovedEvent, ChangeEventDisplayDriver<ChangeApprovedEvent>>();
        services.AddActivity<ChangeRejectedEvent, ChangeEventDisplayDriver<ChangeRejectedEvent>>();
        services.AddActivity<ChangeImplementedEvent, ChangeEventDisplayDriver<ChangeImplementedEvent>>();
        services.AddActivity<ChangeBackedOutEvent, ChangeEventDisplayDriver<ChangeBackedOutEvent>>();
        services.AddActivity<ChangeStateChangedEvent, ChangeEventDisplayDriver<ChangeStateChangedEvent>>();
        services.AddActivity<MoveChangeTask, MoveChangeTaskDisplayDriver>();
        services.AddScoped<IChangeObserver, ChangeWorkflowObserver>();
    }
}

/// <summary>
/// Describes the Change part and the risk questionnaire to CrestApps Recipes.
/// </summary>
[RequireFeatures(CrestAppsRecipesConstants.Feature.Area)]
public sealed class RecipesSchemaStartup : StartupBase
{
    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
        => services
            .AddScoped<IContentSchemaDefinition, ChangePartSchemaDefinition>()
            .AddScoped<ISiteSettingsSchemaDefinition, ChangeRiskSettingsSchema>();
}

/// <summary>
/// Describes the change workflow activities to CrestApps Recipes.
/// </summary>
[RequireFeatures(CrestAppsRecipesConstants.Feature.Area, OrchardCoreFeatureIds.Workflows)]
public sealed class WorkflowsRecipeSchemaStartup : StartupBase
{
    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
        => services
            .AddWorkflowActivitySchema<ChangeSubmittedEventSchema>()
            .AddWorkflowActivitySchema<ChangeApprovedEventSchema>()
            .AddWorkflowActivitySchema<ChangeRejectedEventSchema>()
            .AddWorkflowActivitySchema<ChangeImplementedEventSchema>()
            .AddWorkflowActivitySchema<ChangeBackedOutEventSchema>()
            .AddWorkflowActivitySchema<ChangeStateChangedEventSchema>()
            .AddWorkflowActivitySchema<MoveChangeTaskSchema>();
}

/// <summary>
/// Exposes the changes as the Changes data source, for reports and data pipelines.
/// </summary>
[RequireFeatures(OrchardCoreFeatureIds.DataPipelinesCore)]
public sealed class DataSourcesStartup : StartupBase
{
    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
        => services
            .AddDataSource<ChangesReportDataSource>()
            .AddScoped<IChangesReportDataSet, ChangesDataSet>();
}

using CrestApps.OrchardCore.Workforce.Core.Indexes;
using CrestApps.OrchardCore.Workforce.Drivers;
using CrestApps.OrchardCore.Workforce.Jobs;
using CrestApps.OrchardCore.Workforce.Migrations;
using CrestApps.OrchardCore.Workforce.Models;
using CrestApps.OrchardCore.Workforce.Navigation;
using CrestApps.OrchardCore.Workforce.ViewModels;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Data;
using OrchardCore.Data.Migration;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.Modules;
using OrchardCore.Navigation;
using OrchardCore.Security.Permissions;

namespace CrestApps.OrchardCore.Workforce;

/// <summary>
/// Registers shift templates, rotations, coverage, team schedules, open shifts and shift trades, and their admin
/// screens.
/// </summary>
[Feature(WorkforceConstants.Features.ShiftPlanning)]
public sealed class ShiftPlanningStartup : StartupBase
{
    /// <inheritdoc />
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddDataMigration<ShiftPlanningMigrations>()
            .AddIndexProvider<ShiftTemplateIndexProvider>()
            .AddIndexProvider<ShiftPatternIndexProvider>()
            .AddIndexProvider<CoverageRequirementIndexProvider>()
            .AddIndexProvider<SchedulePeriodIndexProvider>()
            .AddIndexProvider<ScheduleScenarioIndexProvider>()
            .AddIndexProvider<DraftShiftIndexProvider>()
            .AddIndexProvider<ScheduleChangeIndexProvider>()
            .AddIndexProvider<OpenShiftIndexProvider>()
            .AddIndexProvider<ShiftTradeIndexProvider>();

        services.AddDisplayDriver<ShiftTemplate, ShiftTemplateRowDisplayDriver>();
        services.AddDisplayDriver<ShiftTemplateEditViewModel, ShiftTemplateEditDisplayDriver>();
        services.AddDisplayDriver<ShiftPattern, ShiftPatternRowDisplayDriver>();
        services.AddDisplayDriver<RotationEditViewModel, RotationEditDisplayDriver>();
        services.AddDisplayDriver<CoverageRequirement, CoverageRequirementRowDisplayDriver>();
        services.AddDisplayDriver<CoverageEditViewModel, CoverageEditDisplayDriver>();
        services.AddDisplayDriver<SchedulePeriod, SchedulePeriodRowDisplayDriver>();
        services.AddDisplayDriver<ScheduleCreateViewModel, ScheduleCreateEditDisplayDriver>();
        services.AddDisplayDriver<DraftShiftEditViewModel, DraftShiftEditDisplayDriver>();
        services.AddDisplayDriver<ScheduleChangeRowViewModel, ScheduleChangeRowDisplayDriver>();
        services.AddDisplayDriver<OpenShiftRowViewModel, OpenShiftRowDisplayDriver>();
        services.AddDisplayDriver<OpenShiftEditViewModel, OpenShiftEditDisplayDriver>();
        services.AddDisplayDriver<ShiftTradeRowViewModel, ShiftTradeRowDisplayDriver>();
        services.AddDisplayDriver<ShiftTradeCreateViewModel, ShiftTradeEditDisplayDriver>();
        services.AddJob<OpenShiftAwardJob>(OpenShiftAwardJob.Name, OpenShiftAwardJob.Describe)
            .ReplaceBackgroundTask(OpenShiftAwardJob.Name, "CrestApps.OrchardCore.Workforce.BackgroundTasks.OpenShiftAwardBackgroundTask");
        services.AddPermissionProvider<ShiftPlanningPermissionsProvider>();
        services.AddNavigationProvider<ShiftPlanningAdminMenu>();
        services.AddDisplayDriver<CrestApps.OrchardCore.Calendars.Models.Calendar, WorkforceCalendarRowDisplayDriver>();
    }
}

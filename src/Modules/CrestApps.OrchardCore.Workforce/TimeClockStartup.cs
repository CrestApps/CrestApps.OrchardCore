using CrestApps.OrchardCore.Core;
using CrestApps.OrchardCore.Payroll.Models;
using CrestApps.OrchardCore.PersonalData.Core;
using CrestApps.OrchardCore.Staff.Models;
using CrestApps.OrchardCore.Workforce.Jobs;
using CrestApps.OrchardCore.Workforce.Core;
using CrestApps.OrchardCore.Workforce.Core.Indexes;
using CrestApps.OrchardCore.Workforce.Core.Services;
using CrestApps.OrchardCore.Workforce.Drivers;
using CrestApps.OrchardCore.Workforce.Migrations;
using CrestApps.OrchardCore.Workforce.Models;
using CrestApps.OrchardCore.Workforce.Navigation;
using CrestApps.OrchardCore.Workforce.PersonalData;
using CrestApps.OrchardCore.Workforce.Portal;
using CrestApps.OrchardCore.Workforce.Recipes;
using CrestApps.OrchardCore.Workforce.ViewModels;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using OrchardCore.Admin;
using OrchardCore.Data;
using OrchardCore.Data.Migration;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.Modules;
using OrchardCore.Navigation;
using OrchardCore.Security.Permissions;

namespace CrestApps.OrchardCore.Workforce;

/// <summary>
/// Registers the time clock: punches, timesheets, attendance, payroll export and their admin screens.
/// </summary>
[Feature(WorkforceConstants.Features.TimeClock)]
public sealed class TimeClockStartup : StartupBase
{
    /// <inheritdoc />
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddWorkforceTimeClockCore();
        services.AddSignedLinks();
        services.AddPersonalDataContributor<TimePunchPersonalDataContributor>();
        services.AddWorkforceTimeClockTimeTracker();
        services.AddOptions<TimeClockTimeTrackerOptions>()
            .Configure<IOptions<AdminOptions>>((options, admin) => options.ManageUrl = "~/" + admin.Value.AdminUrlPrefix + "/workforce/timesheets");
        services.AddScoped<TimesheetViews>();
        services.AddDataMigration<TimeClockMigrations>()
            .AddIndexProvider<TimeClockPolicyIndexProvider>()
            .AddIndexProvider<TimeClockKioskIndexProvider>()
            .AddIndexProvider<TimePunchIndexProvider>()
            .AddIndexProvider<TimesheetIndexProvider>()
            .AddIndexProvider<AttendanceExceptionIndexProvider>()
            .AddIndexProvider<PunchCorrectionIndexProvider>()
            .AddIndexProvider<PayrollExportBatchIndexProvider>();

        services.AddDisplayDriver<TimeClockPolicy, TimeClockPolicyRowDisplayDriver>();
        services.AddDisplayDriver<TimeClockPolicyEditViewModel, TimeClockPolicyEditDisplayDriver>();
        services.AddDisplayDriver<TimeClockKiosk, TimeClockKioskRowDisplayDriver>();
        services.AddDisplayDriver<TimeClockKioskEditViewModel, TimeClockKioskEditDisplayDriver>();
        services.AddDisplayDriver<TimesheetRowViewModel, TimesheetRowDisplayDriver>();
        services.AddDisplayDriver<AttendanceRowViewModel, AttendanceRowDisplayDriver>();
        services.AddDisplayDriver<PayrollExportBatch, PayrollExportBatchRowDisplayDriver>();
        services.AddDisplayDriver<StaffMember, WorkerTimeClockRowDisplayDriver>();
        services.AddDisplayDriver<PayCode, WorkforcePayCodeDisplayDriver>();
        services.AddScoped<PayrollCsvPipelineImporter>();
        services.AddScoped<IModularTenantEvents, PayrollCsvColumnsRetry>();
        services.AddJob<TimesheetRefreshJob>(TimesheetRefreshJob.Name, TimesheetRefreshJob.Describe)
            .ReplaceBackgroundTask(TimesheetRefreshJob.Name, "CrestApps.OrchardCore.Workforce.BackgroundTasks.TimesheetRefreshBackgroundTask");
        services.AddJob<TimeClockTrackerBackfillJob>(TimeClockTrackerBackfillJob.Name, TimeClockTrackerBackfillJob.Describe)
            .ReplaceBackgroundTask(TimeClockTrackerBackfillJob.Name, "CrestApps.OrchardCore.Workforce.BackgroundTasks.TimeClockTrackerBackfillBackgroundTask");
        services.AddPermissionProvider<TimeClockPermissionsProvider>();
        services.AddNavigationProvider<TimeClockAdminMenu>();
    }
}

using CrestApps.OrchardCore.Payroll;
using CrestApps.OrchardCore.PersonalData.Core;
using CrestApps.OrchardCore.Staff.Models;
using CrestApps.OrchardCore.Workforce.Core;
using CrestApps.OrchardCore.Workforce.Core.Indexes;
using CrestApps.OrchardCore.Workforce.Drivers;
using CrestApps.OrchardCore.Workforce.Jobs;
using CrestApps.OrchardCore.Workforce.Migrations;
using CrestApps.OrchardCore.Workforce.Models;
using CrestApps.OrchardCore.Workforce.Navigation;
using CrestApps.OrchardCore.Workforce.PersonalData;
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
/// Registers time-off types, policies, balances, requests, allotments and blackout dates, the nightly accrual, and
/// their admin screens.
/// </summary>
[Feature(WorkforceConstants.Features.TimeOff)]
public sealed class TimeOffStartup : StartupBase
{
    /// <inheritdoc />
    public override void ConfigureServices(IServiceCollection services)
    {
        services.Configure<StoreCollectionOptions>(options => options.Collections.Add(WorkforceConstants.TimeOffLedgerCollectionName));
        services.AddWorkforceTimeOffCore();
        services.AddScoped<IModularTenantEvents, TimeOffLedgerCopyTenantEvents>();
        services.AddPersonalDataContributor<TimeOffRequestPersonalDataContributor>();
        services.AddDataMigration<TimeOffMigrations>()
            .AddIndexProvider<TimeOffTypeIndexProvider>()
            .AddIndexProvider<TimeOffPolicyIndexProvider>()
            .AddIndexProvider<TimeOffPolicyAssignmentIndexProvider>()
            .AddIndexProvider<TimeOffRequestIndexProvider>()
            .AddIndexProvider<TimeOffAllotmentIndexProvider>()
            .AddIndexProvider<BlackoutPeriodIndexProvider>();

        services.AddDisplayDriver<TimeOffRequestRowViewModel, TimeOffRequestRowDisplayDriver>();
        services.AddDisplayDriver<TimeOffRequestEditViewModel, TimeOffRequestEditDisplayDriver>();
        services.AddDisplayDriver<TimeOffType, TimeOffTypeRowDisplayDriver>();
        services.AddDisplayDriver<TimeOffTypeEditViewModel, TimeOffTypeEditDisplayDriver>();
        services.AddDisplayDriver<TimeOffPolicy, TimeOffPolicyRowDisplayDriver>();
        services.AddDisplayDriver<TimeOffPolicyEditViewModel, TimeOffPolicyEditDisplayDriver>();
        services.AddDisplayDriver<TimeOffAllotment, TimeOffAllotmentRowDisplayDriver>();
        services.AddDisplayDriver<TimeOffAllotmentEditViewModel, TimeOffAllotmentEditDisplayDriver>();
        services.AddDisplayDriver<BlackoutPeriod, BlackoutPeriodRowDisplayDriver>();
        services.AddDisplayDriver<BlackoutPeriodEditViewModel, BlackoutPeriodEditDisplayDriver>();
        services.AddDisplayDriver<TimeOffLedgerRowViewModel, TimeOffLedgerRowDisplayDriver>();
        services.AddDisplayDriver<StaffMember, WorkerTimeOffRowDisplayDriver>();
        services.AddJob<TimeOffAccrualJob>(TimeOffAccrualJob.Name, TimeOffAccrualJob.Describe)
            .ReplaceBackgroundTask(TimeOffAccrualJob.Name, "CrestApps.OrchardCore.Workforce.BackgroundTasks.TimeOffAccrualBackgroundTask");
        services.AddPermissionProvider<TimeOffPermissionsProvider>();
        services.AddNavigationProvider<TimeOffAdminMenu>();
    }
}

/// <summary>
/// With Pay Setup on: time-off payouts become pay inputs, and pay statements show time-off balances.
/// </summary>
[Feature(WorkforceConstants.Features.TimeOff)]
[RequireFeatures(PayrollConstants.Features.PaySetup)]
public sealed class TimeOffPayrollStartup : StartupBase
{
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddWorkforceTimeOffPayrollCore();
    }
}

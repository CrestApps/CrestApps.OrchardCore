using CrestApps.Core.Services;
using CrestApps.OrchardCore.Approvals;
using CrestApps.OrchardCore.Payroll;
using CrestApps.OrchardCore.TimeTracker.Approvals.Payroll;
using CrestApps.OrchardCore.TimeTracker.Approvals.Navigation;
using CrestApps.OrchardCore.TimeTracker.Services;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.Modules;
using OrchardCore.Navigation;
using OrchardCore.Security.Permissions;

namespace CrestApps.OrchardCore.TimeTracker.Approvals;

/// <summary>
/// With Payroll on: a person's approval period is their pay period, and approved time can be handed to payroll as pay
/// inputs under the pay code of <b>Settings &gt; Time Approval</b>.
/// </summary>
[RequireFeatures(PayrollConstants.Features.Payroll)]
public sealed class PayrollStartup : StartupBase
{
    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        services.TryAddEnumerable(ServiceDescriptor.Scoped<ITimeApprovalPeriodProvider, PayScheduleTimeApprovalPeriodProvider>());
        services.AddPayInputSource<TimeApprovalPayInputSource>();
        services.AddSiteDisplayDriver<TimeApprovalSettingsDisplayDriver>();
        services.AddSiteSettingsPermission(TimeTrackerConstants.ApprovalSettingsGroupId, TimeTrackerPermissions.ManageTimeTrackerSettings);
        services.AddNavigationProvider<TimeApprovalSettingsAdminMenu>();
    }
}

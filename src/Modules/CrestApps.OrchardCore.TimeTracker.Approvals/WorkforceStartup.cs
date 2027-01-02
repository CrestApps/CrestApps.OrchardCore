using CrestApps.Core.Services;
using CrestApps.OrchardCore.Approvals;
using CrestApps.OrchardCore.Workforce;
using CrestApps.OrchardCore.Workforce.Services;
using CrestApps.OrchardCore.TimeTracker.Approvals.Services;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.TimeTracker.Approvals;

/// <summary>
/// Approves a period of a time clock worker's time when their Workforce timesheet for it is approved.
/// </summary>
[RequireFeatures(WorkforceConstants.Features.TimeClock)]
public sealed class WorkforceStartup : StartupBase
{
    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        services.TryAddEnumerable(ServiceDescriptor.Scoped<ITimesheetObserver, WorkforceTimesheetApprovalObserver>());
    }
}

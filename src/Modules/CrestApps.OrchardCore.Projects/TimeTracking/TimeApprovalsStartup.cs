using CrestApps.OrchardCore.TimeTracker;
using CrestApps.OrchardCore.TimeTracker.Services;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Projects.TimeTracking;

/// <summary>
/// With Time Approval on, project managers approve the time logged on their projects, and approved time checks the
/// projects' budget thresholds.
/// </summary>
[RequireFeatures(TimeTrackerConstants.Features.Approvals)]
public sealed class TimeApprovalsStartup : StartupBase
{
    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        services.TryAddEnumerable(ServiceDescriptor.Scoped<ITimeApprovalApproverSource, ProjectManagerApproverSource>());
        services.TryAddEnumerable(ServiceDescriptor.Scoped<ITimeApprovalObserver, ProjectBudgetTimeApprovalObserver>());
    }
}

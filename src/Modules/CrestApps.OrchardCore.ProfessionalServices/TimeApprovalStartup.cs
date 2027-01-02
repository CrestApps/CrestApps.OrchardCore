using CrestApps.OrchardCore.ProfessionalServices.Services;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.ProfessionalServices;

/// <summary>
/// The default approval period of Settings > Professional services, for people without a pay schedule, when Time Approval is enabled.
/// </summary>
[RequireFeatures(CrestApps.OrchardCore.TimeTracker.TimeTrackerConstants.Features.Approvals)]
public sealed class TimeApprovalStartup : StartupBase
{
    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        services.TryAddEnumerable(ServiceDescriptor.Scoped<CrestApps.OrchardCore.TimeTracker.Services.ITimeApprovalPeriodProvider, ProfessionalServicesTimeApprovalPeriodProvider>());
    }
}

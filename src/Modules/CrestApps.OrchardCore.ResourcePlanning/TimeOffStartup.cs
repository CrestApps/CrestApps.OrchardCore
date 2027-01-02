using CrestApps.Core.Services;
using CrestApps.OrchardCore.ResourcePlanning.Core.Capacity;
using CrestApps.OrchardCore.ResourcePlanning.Services;
using CrestApps.OrchardCore.Workforce;
using CrestApps.OrchardCore.Workforce.Services;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.ResourcePlanning;

/// <summary>
/// With Workforce Time Off on, approved time off takes people's capacity away, and approving or cancelling it looks again at
/// the person's confirmed allocations.
/// </summary>
[RequireFeatures(WorkforceConstants.Features.TimeOff)]
public sealed class TimeOffStartup : StartupBase
{
    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddCapacityInputSource<WorkforceTimeOffCapacitySource>();
        services.TryAddEnumerable(ServiceDescriptor.Scoped<ITimeOffRequestObserver, TimeOffAllocationObserver>());
    }
}

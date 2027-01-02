using CrestApps.Core.Services;
using CrestApps.OrchardCore.ResourcePlanning.Models;
using CrestApps.OrchardCore.ResourcePlanning.Services;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;
using OrchardCore.AuditTrail.Services.Models;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.ResourcePlanning.AuditTrail;

/// <summary>
/// Records allocation changes in the Audit Trail when it is on.
/// </summary>
[RequireFeatures(OrchardCoreFeatureIds.AuditTrail)]
public sealed class AuditTrailStartup : StartupBase
{
    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddTransient<IConfigureOptions<AuditTrailOptions>, ResourcePlanningAuditTrailEvents>();
        services.TryAddScoped<AllocationAuditTrailHandler>();
        services.TryAddEnumerable(ServiceDescriptor.Scoped<ICatalogEntryHandler<Allocation>, AllocationAuditTrailHandler>(serviceProvider => serviceProvider.GetRequiredService<AllocationAuditTrailHandler>()));
        services.TryAddEnumerable(ServiceDescriptor.Scoped<IResourcePlanningObserver, AllocationAuditTrailHandler>(serviceProvider => serviceProvider.GetRequiredService<AllocationAuditTrailHandler>()));
    }
}

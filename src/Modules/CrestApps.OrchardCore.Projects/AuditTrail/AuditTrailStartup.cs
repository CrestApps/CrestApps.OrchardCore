using CrestApps.Core.Services;
using CrestApps.OrchardCore.Projects.Models;
using CrestApps.OrchardCore.Projects.Services;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;
using OrchardCore.AuditTrail.Services.Models;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Projects.AuditTrail;

/// <summary>
/// Records project changes in the Audit Trail when it is on.
/// </summary>
[RequireFeatures(OrchardCoreFeatureIds.AuditTrail)]
public sealed class AuditTrailStartup : StartupBase
{
    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddTransient<IConfigureOptions<AuditTrailOptions>, ProjectsAuditTrailEvents>();
        services.TryAddScoped<ProjectAuditTrailHandler>();
        services.TryAddEnumerable(ServiceDescriptor.Scoped<ICatalogEntryHandler<Project>, ProjectAuditTrailHandler>(serviceProvider => serviceProvider.GetRequiredService<ProjectAuditTrailHandler>()));
        services.TryAddEnumerable(ServiceDescriptor.Scoped<IProjectObserver, ProjectAuditTrailHandler>(serviceProvider => serviceProvider.GetRequiredService<ProjectAuditTrailHandler>()));
    }
}

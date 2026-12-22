using CrestApps.OrchardCore.TenantHierarchy.Drivers;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.ContentManagement.Display.ContentDisplay;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.TenantHierarchy;

/// <summary>
/// Shows the child tenants a content item owns on its admin page.
/// </summary>
[Feature(TenantHierarchyConstants.Features.Parent)]
[RequireFeatures(OrchardCoreFeatureIds.Contents)]
public sealed class ParentContentsStartup : StartupBase
{
    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddScoped<IContentDisplayDriver, OwnerChildTenantsDisplayDriver>();
    }
}

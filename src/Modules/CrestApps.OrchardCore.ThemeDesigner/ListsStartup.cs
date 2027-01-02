using CrestApps.OrchardCore.ThemeDesigner.Liquid;
using CrestApps.OrchardCore.ThemeDesigner.Services;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Liquid;
using OrchardCore.Lists.Services;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.ThemeDesigner;

/// <summary>
/// Shows previews with the draft items of a list.
/// </summary>
[RequireFeatures(OrchardCoreFeatureIds.Lists)]
public sealed class ListsStartup : StartupBase
{
    // After Lists has registered the service and the filter this one takes the place of.
    public override int Order => 100;

    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddLiquidFilter<ThemeListItemsFilter>("list_items");
        services.AddLiquidFilter<ThemeListCountFilter>("list_count");

        var inner = services.LastOrDefault(descriptor => descriptor.ServiceType == typeof(IContainerService));

        if (inner is null)
        {
            return;
        }

        services.Remove(inner);
        services.AddScoped<IContainerService>(serviceProvider => new ThemeContainerService(
            (IContainerService)(inner.ImplementationInstance ??
                inner.ImplementationFactory?.Invoke(serviceProvider) ??
                ActivatorUtilities.CreateInstance(serviceProvider, inner.ImplementationType)),
            serviceProvider.GetRequiredService<ThemeWaitingListItems>()));
    }
}

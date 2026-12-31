using CrestApps.OrchardCore.DncRegistry;
using CrestApps.OrchardCore.Resources;
using OrchardCore.Modules.Manifest;

namespace CrestApps.OrchardCore.Tests.Modules.DncRegistry;

/// <summary>
/// The rows of the Local DNC registry page require the <c>crestapps-browser</c> script, which only CrestApps Resources
/// defines. Without that feature Orchard Core finds no such script and renders the page without its scripts and styles, so
/// the feature declares the dependency instead of counting on another feature to turn it on.
/// </summary>
public sealed class LocalDncRegistryFeatureDependencyTests
{
    [Fact]
    public void LocalRegistry_DependsOnCrestAppsResources()
    {
        // Act
        var feature = typeof(LocalDncRegistryStartup).Assembly
            .GetCustomAttributes(typeof(FeatureAttribute), inherit: false)
            .Cast<FeatureAttribute>()
            .Single(attribute => attribute.Id == DncRegistryConstants.Features.Local);

        // Assert
        Assert.Contains(ResourcesConstants.Feature.Area, feature.Dependencies);
    }
}

using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Seo;

namespace CrestApps.OrchardCore.Tests.Seo;

public sealed class SeoStartupTests
{
    [Fact]
    public void SeoStartup_RegistersTheRobotsProviderWithoutAScope()
    {
        // Arrange: Orchard Core's robots.txt middleware takes every IRobotsProvider in its constructor, from the
        // tenant's root container, so a scoped provider stops the tenant's pipeline from being built.
        var services = new ServiceCollection();

        // Act
        new global::CrestApps.OrchardCore.Seo.SeoStartup().ConfigureServices(services);

        // Assert
        var providers = services.Where(service => service.ServiceType == typeof(IRobotsProvider)).ToList();
        Assert.NotEmpty(providers);
        Assert.All(providers, provider => Assert.NotEqual(ServiceLifetime.Scoped, provider.Lifetime));
    }
}

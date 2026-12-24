using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Seo;

namespace CrestApps.OrchardCore.Tests.Seo;

public sealed class SeoStartupTests
{
    [Fact]
    public void AICrawlerRobotsStartup_AddsTheHandlerAfterTheOtherStartups()
    {
        // Arrange: robots handlers run in the order of their registration, and the AI crawler handler copies what the
        // others wrote for all robots, so its startup runs last.
        var startup = new global::CrestApps.OrchardCore.Seo.AICrawlerRobotsStartup();
        var services = new ServiceCollection();

        // Act
        startup.ConfigureServices(services);

        // Assert
        Assert.Single(services, service => service.ServiceType == typeof(IRobotsHandler));
        Assert.True(startup.Order > new global::OrchardCore.Seo.Startup().Order);
        Assert.True(startup.Order >= 10_000);
    }
}

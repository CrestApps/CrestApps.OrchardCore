using CrestApps.OrchardCore.SiteLimits.Core.Models;
using CrestApps.OrchardCore.SiteLimits.Core.Services;
using CrestApps.OrchardCore.SiteLimits.Models;
using CrestApps.OrchardCore.SiteLimits.Services;
using CrestApps.OrchardCore.TenantHierarchy.Models;
using CrestApps.OrchardCore.Tests.Doubles;
using Moq;

namespace CrestApps.OrchardCore.Tests.SiteLimits;

/// <summary>
/// When administrators are told that a limit is near.
/// </summary>
public sealed class SiteUsageWarnerTests
{
    [Fact]
    public async Task EachLevel_IsToldOnce_AndAgainAfterItWasLeft()
    {
        // Arrange
        var meter = new CountingMeter();
        var kit = new SiteLimitsKit(new ChildTenantPlan { Limits = { ["Staff"] = 100 } }) { Meters = { meter } };
        var told = new List<SiteUsageLevel>();
        var sender = new Mock<ISiteUsageWarningSender>();
        sender.Setup(value => value.SendAsync(It.IsAny<SiteUsage>(), It.IsAny<ISiteUsageMeter>(), It.IsAny<CancellationToken>()))
            .Callback((SiteUsage usage, ISiteUsageMeter _, CancellationToken _) => told.Add(usage.Level))
            .Returns(Task.CompletedTask);
        var documents = new InMemoryDocumentManager<SiteUsageWarnings>();

        // Act: a month passes at the end.
        foreach (var used in new[] { 10, 80, 85, 96, 96, 100, 120, 5, 81 })
        {
            meter.Used = used;
            await new SiteUsageWarner(kit.CreateService(), kit.Meters, [sender.Object], documents).RunAsync(TestContext.Current.CancellationToken);
        }

        // Assert
        Assert.Equal([SiteUsageLevel.Near, SiteUsageLevel.VeryNear, SiteUsageLevel.Reached, SiteUsageLevel.Near], told);
    }
}

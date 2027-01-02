using CrestApps.OrchardCore.SiteLimits.Models;
using CrestApps.OrchardCore.TenantHierarchy.Models;

namespace CrestApps.OrchardCore.Tests.SiteLimits;

/// <summary>
/// Whether a site's plan has room for more.
/// </summary>
public sealed class SiteLimitServiceTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task WithoutAPlan_EverythingIsAllowed_AndNothingIsCounted()
    {
        // Arrange
        var meter = new CountingMeter { Used = 1_000_000 };
        var kit = new SiteLimitsKit { Meters = { meter } };

        // Act
        var check = await kit.CreateService().CheckAsync("Staff", cancellationToken: Token);

        // Assert
        Assert.True(check.IsAllowed);
        Assert.Null(check.Usage.Limit);
        Assert.Equal(0, meter.Measured);
        Assert.Empty(kit.Lock.Taken);
    }

    [Theory]
    [InlineData(4, 1, true)]
    [InlineData(5, 1, false)]
    [InlineData(6, 1, false)]
    [InlineData(3, 2, true)]
    [InlineData(4, 2, false)]
    [InlineData(4, 0, true)]
    [InlineData(5, 0, false)]
    public async Task AtTheLimit_NoMoreIsAllowed(long used, long amount, bool expected)
    {
        // Arrange
        var kit = Kit(5, used);

        // Act
        var check = await kit.CreateService().CheckAsync("staff", amount, Token);

        // Assert
        Assert.Equal(expected, check.IsAllowed);
        Assert.Equal(5, check.Usage.Limit);
        Assert.Equal(used, check.Usage.Used);
    }

    [Fact]
    public async Task ConcurrentChecks_AtTheLastFreeUnit_AdmitOne()
    {
        // Arrange: nothing is saved while the others ask.
        var kit = Kit(5, 4);

        // Act
        var checks = await Task.WhenAll(Enumerable.Range(0, 20).Select(_ => Task.Run(() => kit.CreateService().CheckAsync("Staff", cancellationToken: Token), Token)));

        // Assert
        Assert.Single(checks, check => check.IsAllowed);
    }

    [Fact]
    public async Task OneRequest_ThatAddsSeveral_IsNotCountedTwice()
    {
        // Arrange
        var meter = new CountingMeter();
        var kit = new SiteLimitsKit(Plan(3)) { Meters = { meter } };
        var service = kit.CreateService();
        var answers = new List<bool>();

        // Act: the meter sees what the request added before it asks again.
        for (var i = 0; i < 4; i++)
        {
            var check = await service.CheckAsync("Staff", cancellationToken: Token);

            answers.Add(check.IsAllowed);

            if (check.IsAllowed)
            {
                meter.Used++;
            }
        }

        // Assert
        Assert.Equal([true, true, true, false], answers);
    }

    [Fact]
    public async Task AHold_ThatWasNeverUsed_IsForgotten()
    {
        // Arrange
        var kit = Kit(5, 4);
        await kit.CreateService().CheckAsync("Staff", cancellationToken: Token);
        var held = await kit.CreateService().CheckAsync("Staff", cancellationToken: Token);

        // Act
        kit.UtcNow = kit.UtcNow.AddMinutes(3);
        var later = await kit.CreateService().CheckAsync("Staff", cancellationToken: Token);

        // Assert
        Assert.False(held.IsAllowed);
        Assert.True(later.IsAllowed);
    }

    [Fact]
    public async Task AMeterThatFails_DoesNotStopTheSite()
    {
        // Arrange
        var kit = new SiteLimitsKit(Plan(1)) { Meters = { new CountingMeter { Used = 9, Fails = true } } };

        // Act
        var check = await kit.CreateService().CheckAsync("Staff", cancellationToken: Token);
        var usage = await kit.CreateService().GetAsync("Staff", Token);

        // Assert
        Assert.True(check.IsAllowed);
        Assert.Equal(1, usage.Limit);
        Assert.Null(usage.Used);
    }

    [Fact]
    public async Task List_HasWhatIsCounted_AndWhatIsLimited()
    {
        // Arrange
        var plan = Plan(5);
        plan.Limits["Storage"] = 9;
        var kit = new SiteLimitsKit(plan) { Meters = { new CountingMeter { Used = 2 }, new CountingMeter { Kind = "Courses", Used = 7 } } };

        // Act
        var usages = (await kit.CreateService().MeasureAllAsync(Token)).ToDictionary(usage => usage.Kind);

        // Assert
        Assert.Equal(3, usages.Count);
        Assert.Equal(3, usages["Staff"].Left);
        Assert.Null(usages["Courses"].Limit);
        Assert.Equal(7, usages["Courses"].Used);
        Assert.Equal(9, usages["Storage"].Limit);
        Assert.Null(usages["Storage"].Used);
    }

    [Theory]
    [InlineData(100, 79, SiteUsageLevel.Fine)]
    [InlineData(100, 80, SiteUsageLevel.Near)]
    [InlineData(100, 94, SiteUsageLevel.Near)]
    [InlineData(100, 95, SiteUsageLevel.VeryNear)]
    [InlineData(100, 100, SiteUsageLevel.Reached)]
    [InlineData(100, 130, SiteUsageLevel.Reached)]
    [InlineData(0, 0, SiteUsageLevel.Reached)]
    [InlineData(1, 0, SiteUsageLevel.Fine)]
    public void Level_FollowsWhatIsUsed(long limit, long used, SiteUsageLevel expected)
        => Assert.Equal(expected, new SiteUsage("Staff", limit, used).Level);

    private static SiteLimitsKit Kit(long limit, long used)
        => new(Plan(limit)) { Meters = { new CountingMeter { Used = used } } };

    private static ChildTenantPlan Plan(long staff)
        => new() { Name = "Starter", Limits = { ["Staff"] = staff } };
}

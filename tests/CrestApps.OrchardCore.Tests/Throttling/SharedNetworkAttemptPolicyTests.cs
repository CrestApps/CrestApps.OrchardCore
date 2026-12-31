using CrestApps.OrchardCore.Core.Throttling;
using CrestApps.OrchardCore.Throttling;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Moq;
using OrchardCore.Environment.Shell.Configuration;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Tests.Throttling;

/// <summary>
/// The policy of a network every visitor may share is never stricter than the one of a shopper, unless the store sets it.
/// Before it existed everybody there counted under the shopper's policy, so a store may have raised that one or turned it
/// off for them; the new policy must not refuse whom it let through.
/// </summary>
public sealed class SharedNetworkAttemptPolicyTests
{
    [Theory]

    // Nothing configured, or the shopper's policy made stricter: the registered numbers.
    [InlineData(null, null, null, null, null, 100, 30)]
    [InlineData("3", null, null, null, null, 100, 30)]
    [InlineData("10", "01:00:00", null, null, null, 100, 30)]

    // The shopper's policy raised: as many as it allows in the thirty minutes of the shared one.
    [InlineData("500", null, null, null, null, 1500, 30)]
    [InlineData("20", "00:01:00", null, null, null, 600, 30)]
    [InlineData("500", "00:20:00", null, null, null, 1000, 30)]
    [InlineData("2147483647", null, null, null, null, int.MaxValue, 30)]

    // The shopper's policy holds back for a shorter time, by its block or, without one, by its window: so does the shared one,
    // which lets through as many an hour as before, or as many as a shopper when that is more.
    [InlineData(null, null, "00:15:00", null, null, 50, 15)]
    [InlineData(null, null, "00:00:00", null, null, 34, 10)]
    [InlineData(null, null, "00:01:00", null, null, 10, 1)]
    [InlineData("500", null, "00:00:00", null, null, 500, 10)]

    // Turned off, so nobody is limited.
    [InlineData("0", null, null, null, null, 0, 30)]

    // The store sets the shared policy itself: that wins, whatever the shopper's says.
    [InlineData("500", null, null, "50", null, 50, 30)]
    [InlineData("0", null, null, "50", null, 50, 30)]
    [InlineData(null, null, null, null, "02:00:00", 100, 120)]
    [InlineData(null, null, null, "0", null, 0, 30)]
    public void ThePolicy_FollowsTheShoppers_UnlessItIsConfigured(string ownLimit, string ownWindow, string ownBlock, string sharedLimit, string sharedWindow, int limit, int minutes)
    {
        // Arrange
        var configuration = new ShellConfiguration(new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string>
        {
            [AttemptLimitOptions.SectionName + ":own:PermitLimit"] = ownLimit,
            [AttemptLimitOptions.SectionName + ":own:Window"] = ownWindow,
            [AttemptLimitOptions.SectionName + ":own:BlockDuration"] = ownBlock,
            [AttemptLimitOptions.SectionName + ":own-proxy:PermitLimit"] = sharedLimit,
            [AttemptLimitOptions.SectionName + ":own-proxy:Window"] = sharedWindow,
        }.Where(setting => setting.Value is not null)).Build());

        // Act: with the overrides a module applies itself too, as Checkout does.
        using var provider = new ServiceCollection()
            .AddSingleton<IShellConfiguration>(configuration)
            .AddAttemptPolicy("own", 10, TimeSpan.FromMinutes(10), blockDuration: TimeSpan.FromMinutes(30))
            .AddSharedNetworkAttemptPolicy("own-proxy", "own", 100, TimeSpan.FromMinutes(30), countsFailures: true)
            .AddAttemptPolicyOverrides(configuration.GetSection(AttemptLimitOptions.SectionName))
            .BuildServiceProvider();
        var policy = provider.GetRequiredService<IOptions<AttemptLimitOptions>>().Value.Policies["own-proxy"];

        // Assert: no block outlasts the window, which would hold back everybody there.
        Assert.Equal((limit, TimeSpan.FromMinutes(minutes), TimeSpan.Zero), (policy.PermitLimit, policy.Window, policy.BlockDuration));
    }

    /// <summary>
    /// The limiter blocks only for failures. A block somebody sets for a policy that counts attempts does nothing there, so the
    /// shared policy doesn't follow it.
    /// </summary>
    [Theory]
    [InlineData("00:05:00", null, 120, 60)]
    [InlineData("01:00:00", "00:10:00", 20, 10)]
    public void ABlock_OfAPolicyThatCountsAttempts_ChangesNothing(string block, string window, int limit, int minutes)
    {
        // Arrange
        using var provider = CreateStore(new ShellConfiguration(new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string>
        {
            [$"{AttemptLimitOptions.SectionName}:scheduling-booking-network:BlockDuration"] = block,
            [$"{AttemptLimitOptions.SectionName}:scheduling-booking-network:Window"] = window,
        }.Where(setting => setting.Value is not null)).Build()));

        // Act
        var policy = provider.GetRequiredService<IOptions<AttemptLimitOptions>>().Value.Policies["scheduling-booking-proxy"];

        // Assert
        Assert.Equal((limit, TimeSpan.FromMinutes(minutes)), (policy.PermitLimit, policy.Window));
    }

    [Theory]
    [InlineData("coupon-code-proxy", 100, 10)]
    [InlineData("gift-card-code-proxy", 50, 30)]
    [InlineData("order-create-account-proxy", 120, 60)]
    [InlineData("booking-waitlist-join-proxy", 300, 60)]
    [InlineData("scheduling-booking-proxy", 120, 60)]
    public void TheStoresPolicies_AreRegisteredWithTheirDefaults(string name, int limit, int minutes)
    {
        // Arrange
        using var provider = CreateStore(new ShellConfiguration());

        // Act
        var policy = provider.GetRequiredService<IOptions<AttemptLimitOptions>>().Value.Policies[name];

        // Assert
        Assert.Equal((limit, TimeSpan.FromMinutes(minutes), TimeSpan.Zero), (policy.PermitLimit, policy.Window, policy.BlockDuration));
    }

    [Theory]
    [InlineData("coupon-code", "coupon-code-proxy")]
    [InlineData("gift-card-code", "gift-card-code-proxy")]
    [InlineData("order-create-account", "order-create-account-proxy")]
    [InlineData("booking-waitlist-join-network", "booking-waitlist-join-proxy")]
    [InlineData("scheduling-booking-network", "scheduling-booking-proxy")]
    public void AStoreThatRaisedTheShoppersPolicy_KeepsItForEverybodyBehindTheProxy(string shopperPolicy, string sharedPolicy)
    {
        // Arrange
        using var provider = CreateStore(new ShellConfiguration(new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string>
        {
            [$"{AttemptLimitOptions.SectionName}:{shopperPolicy}:PermitLimit"] = "1000",
        }).Build()));

        // Act
        var policies = provider.GetRequiredService<IOptions<AttemptLimitOptions>>().Value.Policies;
        var own = policies[shopperPolicy];
        var shared = policies[sharedPolicy];

        // Assert
        Assert.Equal(1000, own.PermitLimit);
        Assert.Equal(1000 * (shared.Window / own.Window), shared.PermitLimit);
    }

    /// <summary>
    /// Before, everybody behind the proxy counted under the shopper's policy. Somebody uses up the limit in one go, however
    /// long they go on, and stops. A shopper who tries afterwards is let through at every minute they were before.
    /// </summary>
    [Theory]
    [InlineData("coupon-code", "coupon-code-proxy", true)]
    [InlineData("gift-card-code", "gift-card-code-proxy", true)]
    [InlineData("order-create-account", "order-create-account-proxy", false)]
    [InlineData("booking-waitlist-join-network", "booking-waitlist-join-proxy", false)]
    [InlineData("scheduling-booking-network", "scheduling-booking-proxy", false)]
    public async Task TheSharedPolicy_LetsAShopperThroughAgain_NoLaterThanBefore(string shopperPolicy, string sharedPolicy, bool countsFailures)
    {
        // Arrange
        using var provider = CreateStore(new ShellConfiguration());
        var options = provider.GetRequiredService<IOptions<AttemptLimitOptions>>();
        var token = TestContext.Current.CancellationToken;

        foreach (var tries in new[] { 5, 10, 60, 1000 })
        {
            var start = DateTime.UtcNow;
            var now = start;
            var clock = new Mock<IClock>();
            clock.SetupGet(value => value.UtcNow).Returns(() => now);
            var limiter = LimitedRequests.CreateLimiter(options, clock.Object);

            for (var i = 0; i < tries; i++)
            {
                if (countsFailures)
                {
                    // A refused code isn't looked up, so it doesn't count.
                    await FailAsync(limiter, shopperPolicy);
                    await FailAsync(limiter, sharedPolicy);
                }
                else
                {
                    await limiter.AcquireAsync(shopperPolicy, "proxy", token);
                    await limiter.AcquireAsync(sharedPolicy, "proxy", token);
                }
            }

            // Act & Assert
            for (var minute = 0; minute <= 180; minute++)
            {
                now = start.AddMinutes(minute);

                if ((await limiter.PeekAsync(shopperPolicy, "proxy", token)).Allowed)
                {
                    Assert.True((await limiter.PeekAsync(sharedPolicy, "proxy", token)).Allowed, $"Refused {minute} minutes after {tries} tries.");
                }
            }
        }

        async Task FailAsync(DistributedAttemptLimiter limiter, string policy)
        {
            if ((await limiter.PeekAsync(policy, "proxy", token)).Allowed)
            {
                await limiter.RecordFailureAsync(policy, "proxy", token);
            }
        }
    }

    // What the features that have such a policy register.
    private static ServiceProvider CreateStore(ShellConfiguration configuration)
    {
        var services = new ServiceCollection();
        services.AddSingleton<IShellConfiguration>(configuration);
        new CrestApps.OrchardCore.Checkout.Startup(configuration).ConfigureServices(services);
        new CrestApps.OrchardCore.Orders.Startup().ConfigureServices(services);
        new CrestApps.OrchardCore.Bookings.Startup().ConfigureServices(services);
        new CrestApps.OrchardCore.Scheduling.SelfServiceStartup().ConfigureServices(services);

        return services.BuildServiceProvider();
    }
}

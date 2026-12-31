using CrestApps.OrchardCore.Core.Throttling;
using CrestApps.OrchardCore.Throttling;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using OrchardCore.Environment.Shell.Configuration;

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
    [InlineData(null, null, null, null, 100, 10)]
    [InlineData("3", null, null, null, 100, 10)]
    [InlineData("10", "01:00:00", null, null, 100, 10)]

    // The shopper's policy raised, over the same window or a shorter one.
    [InlineData("500", null, null, null, 500, 10)]
    [InlineData("20", "00:01:00", null, null, 100, 1)]
    [InlineData("500", "00:01:00", null, null, 500, 1)]

    // Turned off, so nobody is limited.
    [InlineData("0", null, null, null, 0, 10)]

    // The store sets the shared policy itself: that wins, whatever the shopper's says.
    [InlineData("500", null, "50", null, 50, 10)]
    [InlineData("0", null, "50", null, 50, 10)]
    [InlineData(null, null, null, "00:05:00", 100, 5)]
    [InlineData(null, null, "0", null, 0, 10)]
    public void ThePolicy_FollowsTheShoppers_UnlessItIsConfigured(string ownLimit, string ownWindow, string sharedLimit, string sharedWindow, int limit, int minutes)
    {
        // Arrange
        var configuration = new ShellConfiguration(new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string>
        {
            [AttemptLimitOptions.SectionName + ":own:PermitLimit"] = ownLimit,
            [AttemptLimitOptions.SectionName + ":own:Window"] = ownWindow,
            [AttemptLimitOptions.SectionName + ":own-proxy:PermitLimit"] = sharedLimit,
            [AttemptLimitOptions.SectionName + ":own-proxy:Window"] = sharedWindow,
        }.Where(setting => setting.Value is not null)).Build());

        // Act: with the overrides a module applies itself too, as Checkout does.
        using var provider = new ServiceCollection()
            .AddSingleton<IShellConfiguration>(configuration)
            .AddAttemptPolicy("own", 10, TimeSpan.FromMinutes(10), blockDuration: TimeSpan.FromMinutes(10))
            .AddSharedNetworkAttemptPolicy("own-proxy", "own", 100, TimeSpan.FromMinutes(10))
            .AddAttemptPolicyOverrides(configuration.GetSection(AttemptLimitOptions.SectionName))
            .BuildServiceProvider();
        var policy = provider.GetRequiredService<IOptions<AttemptLimitOptions>>().Value.Policies["own-proxy"];

        // Assert: no block outlasts the window, which would hold back everybody there.
        Assert.Equal((limit, TimeSpan.FromMinutes(minutes), TimeSpan.Zero), (policy.PermitLimit, policy.Window, policy.BlockDuration));
    }

    [Theory]
    [InlineData("coupon-code-proxy", 100, 10)]
    [InlineData("gift-card-code-proxy", 50, 10)]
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

        // Assert
        Assert.Equal(1000, policies[shopperPolicy].PermitLimit);
        Assert.Equal(1000, policies[sharedPolicy].PermitLimit);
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

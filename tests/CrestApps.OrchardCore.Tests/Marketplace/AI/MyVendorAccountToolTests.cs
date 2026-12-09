using CrestApps.OrchardCore.Marketplace.AI;
using CrestApps.OrchardCore.Marketplace.Models;
using CrestApps.OrchardCore.Marketplace.Services;
using CrestApps.OrchardCore.Tests.Agent;
using Microsoft.Extensions.DependencyInjection;
using Moq;
using OrchardCore.Security.Permissions;

namespace CrestApps.OrchardCore.Tests.Marketplace.AI;

/// <summary>
/// <c>getMyVendorAccount</c> (issue #1412, M7) shows a signed-in vendor their own vendor page through the page's service:
/// the vendor they run, its totals, earnings and payouts, and whether payouts are set up. It never returns the one-time
/// Stripe onboarding link nor the Stripe account id, and takes no vendor id.
/// </summary>
public sealed class MyVendorAccountToolTests
{
    private readonly Vendor _vendor = new()
    {
        ItemId = "v-potter",
        Name = "Potter's Wheel",
        Email = "potter@example.com",
        UserIds = [AgentToolTestContext.UserId],
        StripeAccountId = "acct_SECRET123",
        StripeAccountRequestKey = "vendor-account-request-key",
        PayoutsEnabled = false,
    };

    [Fact]
    public async Task GetMyVendorAccount_ShowsTheCallersVendorTotalsEarningsAndPayouts()
    {
        // Act
        var result = await AgentToolTestContext.InvokeAsync(new GetMyVendorAccountTool(), Build(), new());

        // Assert
        var json = AgentToolTestContext.ReadJson(result);
        var totals = Assert.Single(json.GetProperty("totals").EnumerateArray());

        Assert.Equal("Potter's Wheel", json.GetProperty("vendor").GetString());
        Assert.False(json.GetProperty("payoutsSetUp").GetBoolean());
        Assert.Equal(90m, totals.GetProperty("held").GetDecimal());
        Assert.Equal(45m, totals.GetProperty("available").GetDecimal());
        Assert.Equal(2, json.GetProperty("earnings").GetArrayLength());
        Assert.Equal(30m, Assert.Single(json.GetProperty("payouts").EnumerateArray()).GetProperty("amount").GetDecimal());
    }

    [Fact]
    public async Task GetMyVendorAccount_NeverReturnsTheStripeOnboardingLinkOrAccount()
    {
        // Act
        var result = await AgentToolTestContext.InvokeAsync(new GetMyVendorAccountTool(), Build(), new());

        // Assert
        Assert.DoesNotContain("acct_SECRET123", result, StringComparison.Ordinal);
        Assert.DoesNotContain("vendor-account-request-key", result, StringComparison.Ordinal);
        Assert.DoesNotContain("stripe.com", result, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("onboarding", result, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("account_links", result, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task GetMyVendorAccount_AnswersSomeoneWhoRunsNoVendor_AndRefusesAVendorIdAndSomeoneNotSignedIn()
    {
        // Arrange
        _vendor.UserIds = ["u-someone-else"];

        // Act
        var none = await AgentToolTestContext.InvokeAsync(new GetMyVendorAccountTool(), Build(), new());
        var anonymous = await AgentToolTestContext.InvokeAsync(new GetMyVendorAccountTool(), Build(signedIn: false), new());
        var byId = await AgentToolTestContext.InvokeAsync(new GetMyVendorAccountTool(), Build(), new() { ["vendorId"] = "v-potter" });

        // Assert
        Assert.StartsWith("Nothing was found: you don't run a vendor", none, StringComparison.Ordinal);
        Assert.Equal(MarketplaceAIToolBase.NotAllowedMessage, anonymous);
        Assert.StartsWith("Nothing was done: 'vendorId' is not an argument", byId, StringComparison.Ordinal);
    }

    private ServiceProvider Build(bool signedIn = true, Func<Permission, object, bool> authorize = null)
    {
        var services = AgentToolTestContext.CreateServices(signedIn, authorize);

        var vendors = new Mock<IVendorStore>();
        vendors.Setup(store => store.ListByUserAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((string userId, CancellationToken _) => _vendor.UserIds.Contains(userId) ? new List<Vendor> { _vendor } : new List<Vendor>());
        services.AddSingleton(vendors.Object);

        var earnings = new Mock<IVendorEarningStore>();
        earnings.Setup(store => store.ListByVendorAsync("v-potter", It.IsAny<int>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new List<VendorEarning>
            {
                new() { ItemId = "e-1", VendorId = "v-potter", OrderNumber = "1001", Title = "Bowl", Currency = "USD", Gross = 100m, Commission = 10m, Net = 90m, Status = VendorEarningStatus.Held, CreatedUtc = new DateTime(2026, 11, 20, 0, 0, 0, DateTimeKind.Utc) },
                new() { ItemId = "e-2", VendorId = "v-potter", OrderNumber = "1000", Title = "Mug", Currency = "USD", Gross = 50m, Commission = 5m, Net = 45m, Status = VendorEarningStatus.Available, CreatedUtc = new DateTime(2026, 11, 10, 0, 0, 0, DateTimeKind.Utc) },
            });
        services.AddSingleton(earnings.Object);

        var payouts = new Mock<IVendorPayoutStore>();
        payouts.Setup(store => store.ListByVendorAsync("v-potter", It.IsAny<int>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new List<VendorPayout>
            {
                new() { ItemId = "p-1", VendorId = "v-potter", OrderNumber = "0999", Amount = 30m, Currency = "USD", Status = VendorPayoutStatus.Paid, CreatedUtc = new DateTime(2026, 11, 1, 0, 0, 0, DateTimeKind.Utc) },
            });
        services.AddSingleton(payouts.Object);
        services.AddScoped<VendorPortal>();

        return services.BuildServiceProvider();
    }
}

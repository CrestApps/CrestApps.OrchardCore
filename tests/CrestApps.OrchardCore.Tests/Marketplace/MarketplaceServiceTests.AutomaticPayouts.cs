using CrestApps.OrchardCore.Marketplace.Jobs;
using CrestApps.OrchardCore.Marketplace.Models;
using CrestApps.OrchardCore.Marketplace.Services;
using CrestApps.OrchardCore.Testing;
using Microsoft.Extensions.DependencyInjection;
using Moq;
using OrchardCore.Settings;

namespace CrestApps.OrchardCore.Tests.Marketplace;

/// <summary>
/// The hourly job that pays every vendor what's ready.
/// </summary>
public sealed partial class MarketplaceServiceTests
{
    /// <summary>
    /// An error while one vendor was paid ended the run, so every vendor after it was left unpaid, each hour, for as long
    /// as that vendor kept failing.
    /// </summary>
    [Fact]
    public async Task TheAutomaticPayouts_PayTheOtherVendors_WhenOneFails()
    {
        // Arrange
        var settings = new MarketplaceSettings { CommissionPercent = 10m, HoldDays = 0, ReleaseOnFulfillment = false, PayoutProvider = "Test", AutomaticPayouts = true };
        var service = Create(settings);
        var failing = new Vendor { ItemId = "v0", Name = "Failing", Status = VendorStatus.Active, PayoutsEnabled = true };

        await service.RecordSaleAsync(_order, TestContext.Current.CancellationToken);

        _earnings.Add(new VendorEarning { ItemId = "e0", VendorId = failing.ItemId, OrderId = _order.ItemId, Currency = "EUR", Net = 10m, Status = VendorEarningStatus.Available });
        _failNextPayoutSave = true;

        // Act
        var run = new MarketplaceJob().RunAsync(CreateTaskServices(service, settings, failing, _vendor), TestContext.Current.CancellationToken);

        // Assert: the run is shown as failed, after everyone else was paid.
        await Assert.ThrowsAsync<InvalidOperationException>(() => run);

        var payout = Assert.Single(_payouts);

        Assert.Equal(_vendor.ItemId, payout.VendorId);
        Assert.Equal(VendorPayoutStatus.Paid, payout.Status);
    }

    /// <summary>
    /// A vendor that is suspended, or whose payout account isn't set up, isn't paid, nor is anyone while payouts aren't
    /// automatic.
    /// </summary>
    [Theory]
    [InlineData(false, true, true)]
    [InlineData(true, false, true)]
    [InlineData(true, true, false)]
    public async Task TheAutomaticPayouts_PayOnlyActiveVendorsSetUp_WhenTurnedOn(bool automatic, bool active, bool payoutsEnabled)
    {
        // Arrange
        var settings = new MarketplaceSettings { CommissionPercent = 10m, HoldDays = 0, ReleaseOnFulfillment = false, PayoutProvider = "Test", AutomaticPayouts = automatic };
        var service = Create(settings);

        _vendor.Status = active ? VendorStatus.Active : VendorStatus.Suspended;
        _vendor.PayoutsEnabled = payoutsEnabled;

        await service.RecordSaleAsync(_order, TestContext.Current.CancellationToken);

        // Act
        await new MarketplaceJob().RunAsync(CreateTaskServices(service, settings, _vendor), TestContext.Current.CancellationToken);

        // Assert
        Assert.Empty(_payouts);
        Assert.All(_earnings, earning => Assert.Equal(VendorEarningStatus.Available, earning.Status));
    }

    private static ServiceProvider CreateTaskServices(MarketplaceService service, MarketplaceSettings settings, params Vendor[] all)
    {
        var vendors = new Mock<IVendorStore>();
        vendors.Setup(store => store.ListAllAsync(It.IsAny<CancellationToken>())).ReturnsAsync([.. all]);
        vendors.Setup(store => store.FindByIdAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((string id, CancellationToken _) => all.FirstOrDefault(vendor => vendor.ItemId == id));

        var siteSettings = new Mock<ISite>();
        siteSettings.Setup(value => value.GetOrCreate<MarketplaceSettings>()).Returns(settings);

        var site = new Mock<ISiteService>();
        site.Setup(value => value.GetSiteSettingsAsync()).ReturnsAsync(siteSettings.Object);

        return new ServiceCollection()
            .AddLogging()
            .AddSingleton(service)
            .AddSingleton(vendors.Object)
            .AddSingleton(site.Object)
            .BuildServiceProvider();
    }
}

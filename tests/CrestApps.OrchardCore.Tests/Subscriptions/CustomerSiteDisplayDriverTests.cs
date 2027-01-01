using CrestApps.OrchardCore.Subscriptions.Drivers;
using CrestApps.OrchardCore.Subscriptions.Models;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.DisplayManagement.Views;

namespace CrestApps.OrchardCore.Tests.Subscriptions;

/// <summary>
/// A row of the customer's own sites.
/// </summary>
public sealed class CustomerSiteDisplayDriverTests
{
    /// <summary>
    /// The customer opens a site that was created, at its address.
    /// </summary>
    [Theory]
    [InlineData("https://store.example/bluebird", true)]
    [InlineData("/bluebird", true)]
    [InlineData("mailto:owner@example.com", false)]
    [InlineData(null, false)]
    public async Task ASite_CanBeOpenedAtItsAddress(string address, bool canBeOpened)
    {
        // Arrange
        var driver = new CustomerSiteDisplayDriver();

        // Act
        var results = await CountAsync(driver, address);

        // Assert
        Assert.Equal(canBeOpened ? 1 : 0, results - await CountAsync(driver, address: string.Empty));
    }

    private static async Task<int> CountAsync(CustomerSiteDisplayDriver driver, string address)
    {
        var site = new CustomerSite(new TenantProvisioningJob { TenantName = "bluebird", Status = TenantProvisioningStatus.Succeeded, SiteUrl = address });

        return Assert.IsType<CombinedResult>(await driver.DisplayAsync(site, new BuildDisplayContext(shape: null, "SummaryAdmin", groupId: string.Empty, shapeFactory: null, layout: null, updater: null))).GetResults().Count();
    }
}

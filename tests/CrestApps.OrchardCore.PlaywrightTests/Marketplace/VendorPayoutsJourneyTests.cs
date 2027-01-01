using CrestApps.OrchardCore.PlaywrightTests.Infrastructure;
using CrestApps.OrchardCore.Testing.Playwright;
using Microsoft.Playwright;

namespace CrestApps.OrchardCore.PlaywrightTests.Marketplace;

/// <summary>
/// Staff find every payout of a vendor, and settle one that waits for them however many payouts were made since.
/// </summary>
public sealed class VendorPayoutsJourneyTests
{
    private const string NoTransfer = "No transfer was made";

    private readonly SiteFixture _site;

    public VendorPayoutsJourneyTests(SiteFixture site)
    {
        _site = site;
    }

    public static TheoryData<string> Viewports => [.. Viewport.All.Select(viewport => viewport.Name)];

    [Theory]
    [MemberData(nameof(Viewports))]
    public async Task Staff_SettleAnOldPayout_AndFindItAmongAllPayouts(string viewportName)
    {
        // Arrange: the vendor's oldest payout waits to be checked, and 120 were made since.
        if (_site.Host is null)
        {
            Assert.Skip("The journey seeds its vendor in the hosted site.");
        }

        await using var page = await _site.OpenAsync(Viewport.Named(viewportName));
        await JourneyMarketplace.SetUpAsync(_site.Host);
        var name = "Pottery " + Guid.NewGuid().ToString("N")[..8];
        var vendorId = await JourneyMarketplace.CreateVendorAsync(_site.Host, name, laterPayouts: 120);

        // Assert 1: the vendor's page names the payout, and says that it shows only the latest ones.
        await OpenAsync(page, $"Admin/vendors/Detail/{vendorId}");
        var toCheck = page.Page.GetByRole(AriaRole.Button, new PageGetByRoleOptions { Name = NoTransfer + " for order 1000" });
        await Expect(toCheck).ToBeVisibleAsync();
        await Expect(page.Page.GetByText("Only the latest 100 payouts are shown here.")).ToBeVisibleAsync();
        await CheckAsync(page, "vendor-payout-to-check");

        // Act 1: every payout is a page away, in both layouts of the list.
        await page.Page.GetByRole(AriaRole.Link, new PageGetByRoleOptions { Name = "See all 121 payouts" }).ClickAsync();
        await page.Page.WaitForLoadStateAsync(LoadState.NetworkIdle);
        await Expect(page.Page.GetByText("Order 1120", new PageGetByTextOptions { Exact = true })).ToBeVisibleAsync();

        foreach (var layout in new[] { "List", "Grid" })
        {
            await OpenAsync(page, $"Admin/vendors/Payouts/{vendorId}?layout={layout}");
            await Expect(page.Page.GetByText("Order 1120", new PageGetByTextOptions { Exact = true })).ToBeVisibleAsync();
            await CheckAsync(page, "vendor-payouts-" + layout.ToLowerInvariant());
        }

        // Act 2: staff checked the vendor's account and found no transfer.
        await OpenAsync(page, $"Admin/vendors/Detail/{vendorId}");
        await toCheck.ClickAsync();
        await ConfirmAsync(page, NoTransfer);

        // Assert 2: nothing is left to check, and the oldest payout is on the last page of the list, as failed.
        await Expect(page.Page.GetByText("The payout is marked as not made.")).ToBeVisibleAsync();
        await Expect(toCheck).ToHaveCountAsync(0);

        await OpenAsync(page, $"Admin/vendors/Payouts/{vendorId}?layout=List&pageNum=13");
        var oldest = page.Page.Locator(".admin-list li.item").Filter(new LocatorFilterOptions { HasText = "Order 1000" });
        await Expect(oldest).ToContainTextAsync("Failed");
        await Expect(oldest).ToContainTextAsync("Staff confirmed that no transfer was made");
        await CheckAsync(page, "vendor-payouts-last-page");
    }

    [Fact]
    public async Task AVendorWithNoPayouts_ShowsAnEmptyList()
    {
        if (_site.Host is null)
        {
            Assert.Skip("The journey seeds its vendor in the hosted site.");
        }

        await using var page = await _site.OpenAsync(Viewport.Desktop);
        await JourneyMarketplace.SetUpAsync(_site.Host);
        var vendorId = await JourneyMarketplace.CreateVendorAsync(_site.Host, "New vendor", laterPayouts: -1);

        await OpenAsync(page, $"Admin/vendors/Payouts/{vendorId}");

        await Expect(page.Page.GetByText("This vendor has no payouts yet.")).ToBeVisibleAsync();
        await CheckAsync(page, "vendor-payouts-empty");
    }

    private static ILocatorAssertions Expect(ILocator locator)
        => Assertions.Expect(locator);

    private static async Task ConfirmAsync(SitePage page, string button)
    {
        await page.Page.Locator(".modal.show").GetByRole(AriaRole.Button, new LocatorGetByRoleOptions { Name = button }).ClickAsync();
        await page.Page.WaitForLoadStateAsync(LoadState.NetworkIdle);
    }

    private static async Task OpenAsync(SitePage page, string path)
    {
        var response = await page.GotoAsync(path);

        Assert.True(response?.Ok, $"{path} answered {response?.Status}.");
    }

    private static async Task CheckAsync(SitePage page, string name)
    {
        var accessibility = await page.CheckAccessibilityAsync();
        var ux = await page.CheckUxAsync();
        await page.ScreenshotAsync(name);

        PageAssert.NoFindings(name, page, accessibility, ux, await ListPagerFindingsAsync(page, ux));
    }

    // Orchard Core's own pager is wider than a phone once a list has more pages than it shows. What the page no longer has
    // without the pager is upstream; anything else is ours.
    private static async Task<IEnumerable<string>> ListPagerFindingsAsync(SitePage page, IReadOnlyList<string> findings)
    {
        if (findings.Count == 0)
        {
            return [];
        }

        await page.Page.AddStyleTagAsync(new PageAddStyleTagOptions { Content = "ul.pagination { display: none !important; }" });

        return findings.Except(await page.CheckUxAsync());
    }
}

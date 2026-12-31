using CrestApps.OrchardCore.PlaywrightTests.Infrastructure;
using CrestApps.OrchardCore.Testing.Playwright;
using Microsoft.Playwright;

namespace CrestApps.OrchardCore.PlaywrightTests.Shipping;

/// <summary>
/// Staff buy a label for a shipment being packed. One whose shipment can't be shipped is kept, and never sold twice.
/// </summary>
public sealed class ShipmentLabelJourneyTests
{
    private readonly SiteFixture _site;

    public ShipmentLabelJourneyTests(SiteFixture site)
    {
        _site = site;
    }

    public static TheoryData<string> Viewports => [.. Viewport.All.Select(viewport => viewport.Name)];

    [Theory]
    [MemberData(nameof(Viewports))]
    public async Task ALabelWhoseShipmentCantBeShipped_StaysOnTheShipment_AndIsNotOfferedAgain(string viewportName)
    {
        // Arrange
        await using var page = await OpenSiteAsync(viewportName);
        var (orderId, shipmentId) = await JourneyShipping.CreateOrderAsync(_site.Host, NewNumber() + JourneyShipping.FailsToShip);

        // Act: a label is bought, and the shipment then can't be marked shipped.
        await BuyLabelAsync(page, orderId);

        // Assert 1: staff are told, and the label and its tracking are on the shipment, which has none to buy.
        await Expect(page.Page.GetByText("the shipment couldn't be marked shipped")).ToBeVisibleAsync();
        await Expect(BuyLabelLink(page)).ToHaveCountAsync(0);
        await Expect(page.Page.Locator("a[title='Print label']")).ToHaveCountAsync(1);
        await Expect(page.Page.Locator("[name='Ship.Carrier']")).ToHaveValueAsync("USPS");
        await Expect(page.Page.Locator("[name='Ship.TrackingNumber']")).ToHaveValueAsync(new System.Text.RegularExpressions.Regex("^94"));
        await CheckAsync(page, "label-kept-not-shipped");

        // Assert 2: removing the shipment, which loses the label, asks first and names it.
        await page.Page.GetByRole(AriaRole.Button, new PageGetByRoleOptions { Name = "Remove", Exact = true }).ClickAsync();
        var dialog = page.Page.Locator(".modal.show");
        await Expect(dialog).ToContainTextAsync("a label that was paid for: USPS, tracking number 94");
        await dialog.GetByRole(AriaRole.Button, new LocatorGetByRoleOptions { Name = "Keep it" }).ClickAsync();
        await Expect(dialog).ToHaveCountAsync(0);

        // Assert 3: the label page, opened from a bookmark, sends them back rather than sell another.
        await page.GotoAsync($"Admin/shipping/shipments/{shipmentId}/label");
        await Expect(page.Page.GetByText("This shipment already has its label.")).ToBeVisibleAsync();
        await Expect(page.Page.GetByRole(AriaRole.Button, new PageGetByRoleOptions { Name = "Compare rates" })).ToHaveCountAsync(0);

        // Assert 4: staff who agree to lose the label can remove the shipment.
        await page.Page.GetByRole(AriaRole.Button, new PageGetByRoleOptions { Name = "Remove", Exact = true }).ClickAsync();
        await dialog.GetByRole(AriaRole.Button, new LocatorGetByRoleOptions { Name = "Remove shipment" }).ClickAsync();
        await Expect(page.Page.GetByText("was removed, and its items put back.")).ToBeVisibleAsync();
    }

    [Theory]
    [MemberData(nameof(Viewports))]
    public async Task ALabelBought_ShipsTheShipment(string viewportName)
    {
        // Arrange
        await using var page = await OpenSiteAsync(viewportName);
        var (orderId, _) = await JourneyShipping.CreateOrderAsync(_site.Host, NewNumber());

        // Act
        await BuyLabelAsync(page, orderId);

        // Assert
        await Expect(page.Page.GetByText("Print it from the shipment.")).ToBeVisibleAsync();
        await Expect(page.Page.GetByRole(AriaRole.Button, new PageGetByRoleOptions { Name = "Delivered" })).ToBeVisibleAsync();
        await CheckAsync(page, "label-bought-shipped");
    }

    [Theory]
    [MemberData(nameof(Viewports))]
    public async Task ALabelWithoutALink_ShowsOnTheShipment_WithWhereToPrintIt(string viewportName)
    {
        // Arrange
        await using var page = await OpenSiteAsync(viewportName);
        var (orderId, shipmentId) = await JourneyShipping.CreateOrderAsync(_site.Host, NewNumber() + JourneyShipping.LabelWithoutLink + JourneyShipping.FailsToShip);

        // Act: the label is bought, and a colleague opens the order later, without the notice.
        await BuyLabelAsync(page, orderId);
        await Expect(page.Page.GetByText("Print the label in the carrier account, then choose 'Mark shipped'")).ToBeVisibleAsync();
        await page.GotoAsync($"Admin/orders/{orderId}");

        // Assert: the shipment says that it has its label, and offers neither a print button nor another label.
        await Expect(page.Page.GetByText("Label bought. Print it in the carrier account.")).ToBeVisibleAsync();
        await Expect(page.Page.Locator("a[title='Print label']")).ToHaveCountAsync(0);
        await Expect(BuyLabelLink(page)).ToHaveCountAsync(0);
        await CheckAsync(page, "label-without-link");

        await page.GotoAsync($"Admin/shipping/shipments/{shipmentId}/label");
        await Expect(page.Page.GetByText("This shipment already has its label. Print it in the carrier account.")).ToBeVisibleAsync();
    }

    private static ILocatorAssertions Expect(ILocator locator)
        => Assertions.Expect(locator);

    private static ILocator BuyLabelLink(SitePage page)
        => page.Page.GetByRole(AriaRole.Link, new PageGetByRoleOptions { Name = "Buy label" });

    private static string NewNumber()
        => "J" + Guid.NewGuid().ToString("N")[..8].ToUpperInvariant();

    private async Task<SitePage> OpenSiteAsync(string viewportName)
    {
        if (_site.Host is null)
        {
            Assert.Skip("The journey seeds its order in the hosted site.");
        }

        var page = await _site.OpenAsync(Viewport.Named(viewportName));
        await JourneyShipping.SetUpAsync(_site.Host);

        return page;
    }

    // Weighs the parcel, compares the rates and buys the first one, from the order.
    private static async Task BuyLabelAsync(SitePage page, string orderId)
    {
        await page.GotoAsync($"Admin/orders/{orderId}");
        await BuyLabelLink(page).ClickAsync();
        await page.Page.FillAsync("[name='Weight']", "3");
        await page.Page.GetByRole(AriaRole.Button, new PageGetByRoleOptions { Name = "Compare rates" }).ClickAsync();
        await page.Page.GetByRole(AriaRole.Button, new PageGetByRoleOptions { Name = "Buy label and ship" }).ClickAsync();
        await page.Page.Locator(".modal.show").GetByRole(AriaRole.Button, new LocatorGetByRoleOptions { Name = "Buy label" }).ClickAsync();
        await page.Page.WaitForURLAsync($"**/orders/{orderId}");
        await page.Page.WaitForLoadStateAsync(LoadState.NetworkIdle);
    }

    private static async Task CheckAsync(SitePage page, string name)
    {
        var accessibility = await page.CheckAccessibilityAsync();
        var ux = await page.CheckUxAsync();
        await page.ScreenshotAsync(name);

        PageAssert.NoFindings(name, page, accessibility, ux);
    }
}

using System.Text.Json.Nodes;
using CrestApps.OrchardCore.Commerce.IntegrationTests;
using CrestApps.OrchardCore.PlaywrightTests.Infrastructure;
using CrestApps.OrchardCore.Testing.Playwright;
using Microsoft.Playwright;

namespace CrestApps.OrchardCore.PlaywrightTests.Subscriptions;

/// <summary>
/// A store made by the 'Training site seller store' recipe: a visitor compares its plans, and its owner decides the prices
/// that came with it as examples.
/// </summary>
public sealed class TrainingSellerStoreJourneyTests : IClassFixture<TrainingSellerStoreJourneyTests.TrainingSeller>
{
    // Orchard Core's editor of an HTML body has no name for its text box, and none for its shortcode button.
    private static readonly string[] _editorFindings = ["control-name: textarea: no label", "button-link-name: button.shortcode-modal-btn.btn: no accessible name"];

    private readonly TrainingSeller _seller;

    public TrainingSellerStoreJourneyTests(TrainingSeller seller)
    {
        _seller = seller;
    }

    public static TheoryData<string> Viewports
        => [.. Viewport.All.Select(viewport => viewport.Name)];

    [Theory]
    [MemberData(nameof(Viewports))]
    public async Task AVisitor_ComparesThePlans(string viewportName)
    {
        // Arrange
        await using var visitor = await _seller.OpenAsVisitorAsync(viewportName);

        // Act 1
        await visitor.GotoAsync("");

        // Assert 1: the plans are the home page, from the cheapest.
        await Assertions.Expect(visitor.Page.GetByRole(AriaRole.Heading, new() { Name = "Plans" })).ToBeVisibleAsync();
        await Assertions.Expect(visitor.Page.GetByRole(AriaRole.Link, new() { Name = "Starter" }).First).ToBeVisibleAsync();
        await CheckAsync(visitor, "seller-plans");
        await visitor.Page.EmulateMediaAsync(new() { ColorScheme = ColorScheme.Dark });
        await visitor.Page.ReloadAsync();
        await CheckAsync(visitor, "seller-plans-dark");
        await visitor.Page.EmulateMediaAsync(new() { ColorScheme = ColorScheme.Light });

        // Act 2
        await visitor.Page.GetByRole(AriaRole.Link, new() { Name = "Starter" }).First.ClickAsync();

        // Assert 2
        await Assertions.Expect(visitor.Page.GetByText("100 learners, 10 courses, 3 people on staff").First).ToBeVisibleAsync();
        await CheckAsync(visitor, "seller-plan");
        Assert.Empty(visitor.Problems);
    }

    [Theory]
    [MemberData(nameof(Viewports))]
    public async Task TheOwner_DecidesThePricesOfThePlans(string viewportName)
    {
        // Arrange: both widths start from the examples.
        await ((SellerRecipeFixture)_seller.Store).RunSellerRecipeAsync();
        await using var owner = await _seller.OpenAsync(viewportName, isCustomer: false);

        // Act 1: the setup guide says what is left.
        await OpenPricesStepAsync(owner);
        await Assertions.Expect(owner.Page.GetByText("3 plans still have an example price.")).ToBeVisibleAsync();
        await CheckAsync(owner, "seller-setup-guide");
        await owner.GotoAsync("Admin/Contents/ContentItems/SitePlan");
        await Assertions.Expect(owner.Page.GetByText("Example price")).ToHaveCountAsync(3);
        await CheckAsync(owner, "seller-plan-list");

        // Act 2: one price is kept, and another one changed.
        await owner.GotoAsync($"Admin/Contents/ContentItems/{SellerRecipeFixture.PlanIds[0]}/Edit");
        await Assertions.Expect(owner.Page.GetByText("The price of this plan is an example")).ToBeVisibleAsync();
        await owner.Page.GetByLabel("This is the price I sell it at").ScrollIntoViewIfNeededAsync();
        await CheckAsync(owner, "seller-plan-editor", _editorFindings);
        await owner.Page.GetByLabel("This is the price I sell it at").CheckAsync();
        await PublishAsync(owner);
        await owner.GotoAsync($"Admin/Contents/ContentItems/{SellerRecipeFixture.PlanIds[1]}/Edit");
        await owner.Page.GetByLabel("Price", new() { Exact = true }).FillAsync("120");
        await PublishAsync(owner);

        // Assert
        await owner.GotoAsync("Admin/Contents/ContentItems/SitePlan");
        await Assertions.Expect(owner.Page.GetByText("Example price")).ToHaveCountAsync(1);
        await OpenPricesStepAsync(owner);
        await Assertions.Expect(owner.Page.GetByText("1 plan still has an example price.")).ToBeVisibleAsync();
        await Assertions.Expect(owner.Page.GetByRole(AriaRole.Link, new() { Name = "Decide the price of 'Premium'" })).ToBeVisibleAsync();
        Assert.Empty(owner.Problems);
    }

    private static async Task OpenPricesStepAsync(SitePage page)
    {
        await page.GotoAsync("Admin/commerce/setup?step=plan-prices");
        await Assertions.Expect(page.Page.Locator("#setup-plan-prices-body")).ToBeVisibleAsync();
    }

    private static async Task PublishAsync(SitePage page)
    {
        await page.Page.Locator("button[name='submit.Publish'][value='submit.Publish']").ClickAsync();
        await Assertions.Expect(page.Page.Locator(".message-success, .alert-success").First).ToBeVisibleAsync();
    }

    private static async Task CheckAsync(SitePage page, string name, IEnumerable<string> upstreamFindings = null)
    {
        await page.ScreenshotAsync(name);
        PageAssert.NoFindings(name, page, await page.CheckAccessibilityAsync(), await page.CheckUxAsync(), upstreamFindings);
    }

    /// <summary>
    /// The store.
    /// </summary>
    public sealed class TrainingSeller(SiteFixture site) : SellerStoreFixture(site, new TrainingStore())
    {
        /// <inheritdoc/>
        protected override Task DressStoreAsync()
            => Store.Host.RunRecipeAsync(ParentStoreFixture.Store, new JsonObject
            {
                ["name"] = "Name",
                ["steps"] = new JsonArray(new JsonObject { ["name"] = "Settings", ["SiteName"] = "Course Sites" }),
            });
    }

    private sealed class TrainingStore() : SellerRecipeFixture("CrestApps.OrchardCore.Learning.Business", "TrainingSellerStore");
}

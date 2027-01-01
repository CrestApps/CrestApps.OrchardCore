using CrestApps.OrchardCore.Payments.Models;
using CrestApps.OrchardCore.PlaywrightTests.Infrastructure;
using CrestApps.OrchardCore.Products.Core.Listing;
using CrestApps.OrchardCore.Products.Core.Models;
using CrestApps.OrchardCore.Subscriptions.Core;
using CrestApps.OrchardCore.Subscriptions.Core.Models;
using CrestApps.OrchardCore.Testing;
using CrestApps.OrchardCore.Testing.Playwright;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Playwright;
using OrchardCore.ContentManagement;
using OrchardCore.ContentManagement.Metadata;
using OrchardCore.ContentManagement.Metadata.Settings;
using OrchardCore.Themes.Services;
using OrchardCore.Title.Models;

namespace CrestApps.OrchardCore.PlaywrightTests.Subscriptions;

/// <summary>
/// A visitor signs up for a plan with several prices: the amount, its limits and the quantity follow the price they pick,
/// and what they typed for another price neither reaches the checkout nor blocks the button.
/// </summary>
public sealed class SignupPriceJourneyTests
{
    private const string FrontTheme = "CrestApps.OrchardCore.CrestAppsTheme";
    private const string PlanType = "SupportPlan";

    private readonly SiteFixture _site;

    public SignupPriceJourneyTests(SiteFixture site)
    {
        _site = site;
    }

    [Fact]
    public async Task TheFields_FollowTheChosenPrice_AtEveryViewportAndInBothColorModes()
    {
        if (_site.Host is null)
        {
            Assert.Skip(_site.SkipReason ?? "The test sets up a tenant on the hosted site.");
        }

        // Arrange
        var tenant = await _site.Host.CreateTenantAsync(OrchardTestHost.BlankRecipe, SubscriptionConstants.Features.Area, "CrestApps.OrchardCore.Products.Listing", FrontTheme);
        var plan = $"Contents/ContentItems/{await AddPlanAsync(tenant,
            Monthly("team", "Team", 20m, price => (price.IsDefault, price.AllowQuantity, price.MaximumQuantity) = (true, true, 50)),
            Monthly("small", "Small team", 25m, price => (price.AllowQuantity, price.MaximumQuantity) = (true, 5)),
            Monthly("own", "Pay what you want", 40m, price => (price.AllowCustomAmount, price.MinimumAmount, price.MaximumAmount) = (true, 30m, 500m)),
            Monthly("any", "Any amount", 0m, price => price.AllowCustomAmount = true),
            Monthly("single", "Single", 9m))}";

        foreach (var viewport in Viewport.All)
        {
            foreach (var mode in new[] { ColorScheme.Light, ColorScheme.Dark })
            {
                await using var page = await _site.OpenAsync(tenant.BaseAddress, viewport);
                await page.Page.EmulateMediaAsync(new() { ColorScheme = mode });

                await BuyAsync(page, plan, mode.ToString().ToLowerInvariant());
            }
        }
    }

    private static async Task BuyAsync(SitePage page, string plan, string mode)
    {
        var price = page.Page.GetByLabel("Choose your plan");
        var amount = page.Page.GetByLabel("Amount");
        var quantity = page.Page.GetByLabel("Quantity");
        var signUp = page.Page.GetByRole(AriaRole.Button, new() { Name = "Sign up" });

        await OpenAsync(page, plan);
        await Assertions.Expect(page.Page.Locator("html")).ToHaveAttributeAsync("data-bs-theme", mode);
        await Assertions.Expect(amount).ToBeHiddenAsync();

        // Act and assert: the buyer's own amount starts at the price's amount, within its limits.
        await price.SelectOptionAsync("own");
        await Assertions.Expect(amount).ToHaveValueAsync("40");
        await Assertions.Expect(amount).ToHaveAttributeAsync("min", "30");
        await Assertions.Expect(amount).ToHaveAttributeAsync("max", "500");
        await Assertions.Expect(quantity).ToBeHiddenAsync();
        await CheckAsync(page, $"signup-own-amount-{mode}");

        // An amount under the minimum is refused by the browser, before anything is sent.
        await amount.FillAsync("5");
        await signUp.ClickAsync();
        Assert.EndsWith(plan, page.Page.Url, StringComparison.Ordinal);

        // The refused amount is hidden with its field, and does not keep the button from working.
        await price.SelectOptionAsync("team");
        await Assertions.Expect(quantity).ToHaveAttributeAsync("max", "50");
        await quantity.FillAsync("12");
        await price.SelectOptionAsync("small");
        await Assertions.Expect(quantity).ToHaveValueAsync("5");
        await CheckAsync(page, $"signup-quantity-{mode}");

        // A price without an amount of its own asks for one: nothing is filled in, and an empty amount or 0 isn't sent.
        await price.SelectOptionAsync("any");
        await ExpectAmountIsAskedForAsync(page, plan, amount, signUp);

        // A quantity typed for one price is not asked of a price that sells one at a time.
        await price.SelectOptionAsync("single");
        await Assertions.Expect(quantity).ToBeHiddenAsync();

        var post = await page.Page.RunAndWaitForRequestAsync(() => signUp.ClickAsync(), request => request.Method == "POST");
        Assert.StartsWith("priceId=single&__RequestVerificationToken=", post.PostData, StringComparison.Ordinal);
        await page.Page.WaitForURLAsync(url => url.Contains("/checkout/", StringComparison.OrdinalIgnoreCase));
        await page.Page.WaitForLoadStateAsync(LoadState.NetworkIdle);
        await Assertions.Expect(page.Page.GetByText("9.00").First).ToBeVisibleAsync();

        // Back on the plan, the browser shows the price the buyer had picked, and the fields are that price's.
        await page.Page.GoBackAsync();
        await page.Page.WaitForLoadStateAsync(LoadState.NetworkIdle);
        await Assertions.Expect(price).ToHaveValueAsync("single");
        await Assertions.Expect(quantity).ToBeHiddenAsync();
        await Assertions.Expect(quantity).ToBeDisabledAsync();
        Assert.Empty(page.Problems);
    }

    [Fact]
    public async Task TheOnlyPriceOfAPlan_AsksForItsAmount_WhenItHasNone()
    {
        if (_site.Host is null)
        {
            Assert.Skip(_site.SkipReason ?? "The test sets up a tenant on the hosted site.");
        }

        // Arrange
        var tenant = await _site.Host.CreateTenantAsync(OrchardTestHost.BlankRecipe, SubscriptionConstants.Features.Area, "CrestApps.OrchardCore.Products.Listing", FrontTheme);
        var plan = $"Contents/ContentItems/{await AddPlanAsync(tenant, Monthly("any", "Any amount", 0m, price => (price.IsDefault, price.AllowCustomAmount) = (true, true)))}";

        await using var page = await _site.OpenAsync(tenant.BaseAddress, Viewport.Phone);
        var amount = page.Page.GetByLabel("Amount");
        var signUp = page.Page.GetByRole(AriaRole.Button, new() { Name = "Sign up" });

        await OpenAsync(page, plan);
        await ExpectAmountIsAskedForAsync(page, plan, amount, signUp);

        // Act
        await amount.FillAsync("12.50");
        await signUp.ClickAsync();

        // Assert
        await page.Page.WaitForURLAsync(url => url.Contains("/checkout/", StringComparison.OrdinalIgnoreCase));
        await Assertions.Expect(page.Page.GetByText("12.50").First).ToBeVisibleAsync();
        Assert.Empty(page.Problems);
    }

    private static async Task ExpectAmountIsAskedForAsync(SitePage page, string plan, ILocator amount, ILocator signUp)
    {
        await Assertions.Expect(amount).ToHaveValueAsync(string.Empty);

        foreach (var refused in new[] { string.Empty, "0" })
        {
            await amount.FillAsync(refused);
            await signUp.ClickAsync();
            Assert.False(await amount.EvaluateAsync<bool>("input => input.validity.valid"), $"The browser accepts '{refused}' as an amount.");
            Assert.EndsWith(plan, page.Page.Url, StringComparison.Ordinal);
        }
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
        PageAssert.NoFindings(name, page, accessibility, ux);
    }

    private async Task<string> AddPlanAsync(TestTenant tenant, params ProductPrice[] prices)
    {
        await _site.Host.InTenantAsync(tenant.Name, async services =>
        {
            await services.GetRequiredService<ISiteThemeService>().SetSiteThemeAsync(FrontTheme);
            await services.GetRequiredService<IContentDefinitionManager>().AlterTypeDefinitionAsync(PlanType, type => type
                .WithDisplayName("Support plan")
                .Creatable()
                .Stereotype(SubscriptionConstants.Stereotype)
                .WithPart(nameof(TitlePart))
                .WithPart(nameof(ProductPart), part => part.WithSettings(new ProductPageSettings { ShowDetails = true }))
                .WithPart(nameof(ProductPricePart))
                .WithPart(nameof(SubscriptionPart)));
        });

        return await _site.Host.InTenantAsync(tenant.Name, async services =>
        {
            var contentManager = services.GetRequiredService<IContentManager>();
            var plan = await contentManager.NewAsync(PlanType);

            plan.DisplayText = "Support plan";
            plan.Alter<TitlePart>(part => part.Title = "Support plan");
            plan.Alter<ProductPart>(part =>
            {
                part.Price = 20m;
                part.Currency = "USD";
            });
            plan.Alter<SubscriptionPart>(part =>
            {
                part.BillingDuration = 1;
                part.DurationType = DurationType.Month;
            });
            plan.Alter<ProductPricePart>(part => part.Prices = [.. prices]);
            await contentManager.CreateAsync(plan, VersionOptions.Published);

            return plan.ContentItemId;
        });
    }

    private static ProductPrice Monthly(string priceId, string name, decimal amount, Action<ProductPrice> configure = null)
    {
        var price = new ProductPrice
        {
            PriceId = priceId,
            Name = name,
            Kind = PriceKind.Recurring,
            BillingDuration = 1,
            Interval = BillingInterval.Month,
            Amount = amount,
            Currency = "USD",
        };

        configure?.Invoke(price);

        return price;
    }
}

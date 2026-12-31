using CrestApps.OrchardCore.PlaywrightTests.Checkout;
using CrestApps.OrchardCore.PlaywrightTests.Infrastructure;
using CrestApps.OrchardCore.Testing.Playwright;
using Microsoft.Playwright;

namespace CrestApps.OrchardCore.PlaywrightTests.Subscriptions;

/// <summary>
/// Somebody who started too many checkouts in an hour keeps the plan's sign-up page, with when to try again, in place of a
/// JSON text (#1801).
/// </summary>
public sealed class RefusedSignupJourneyTests
{
    private readonly SiteFixture _site;

    public RefusedSignupJourneyTests(SiteFixture site)
    {
        _site = site;
    }

    public static TheoryData<string> Viewports => [.. Viewport.All.Select(viewport => viewport.Name)];

    [Theory]
    [MemberData(nameof(Viewports))]
    public async Task ASignupOverTheLimit_KeepsThePlansPage(string viewportName)
    {
        // Arrange
        var store = await CheckoutLimitStore.GetAsync(_site);
        var (customer, _) = await store.OpenAsCustomerAsync(Viewport.Named(viewportName));
        await using var closing = customer;
        await RefusedPage.StartTheOnlyCheckoutAsync(customer);
        await customer.GotoAsync(CheckoutLimitStore.PlanPath);

        // Act
        var answer = await RefusedPage.PostAsync(customer, RefusedPage.Button(customer, "Continue to checkout"));

        // Assert
        await RefusedPage.CheckAsync(customer, answer, "Your sign-up isn't started", "subscription-signup-refused");
        await Assertions.Expect(customer.Page.GetByRole(AriaRole.Heading, new() { Name = "Studio Plan" })).ToBeVisibleAsync();
        await Assertions.Expect(customer.Page.Locator("body")).ToContainTextAsync("29");
        await Assertions.Expect(RefusedPage.Button(customer, "Continue to checkout")).ToBeEnabledAsync();
    }
}

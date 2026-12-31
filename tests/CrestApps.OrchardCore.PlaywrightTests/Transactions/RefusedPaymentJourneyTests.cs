using CrestApps.OrchardCore.PlaywrightTests.Checkout;
using CrestApps.OrchardCore.PlaywrightTests.Infrastructure;
using CrestApps.OrchardCore.Testing.Playwright;
using Microsoft.Playwright;

namespace CrestApps.OrchardCore.PlaywrightTests.Transactions;

/// <summary>
/// Somebody who started too many checkouts in an hour keeps the page of their pay link, with the amount they typed and
/// when to try again, in place of a JSON text (#1801).
/// </summary>
public sealed class RefusedPaymentJourneyTests
{
    private readonly SiteFixture _site;

    public RefusedPaymentJourneyTests(SiteFixture site)
    {
        _site = site;
    }

    public static TheoryData<string> Viewports => [.. Viewport.All.Select(viewport => viewport.Name)];

    [Theory]
    [MemberData(nameof(Viewports))]
    public async Task APaymentOverTheLimit_KeepsThePayPageAndTheAmount(string viewportName)
    {
        // Arrange
        var store = await CheckoutLimitStore.GetAsync(_site);
        var (customer, _) = await store.OpenAsCustomerAsync(Viewport.Named(viewportName));
        await using var closing = customer;
        await RefusedPage.StartTheOnlyCheckoutAsync(customer);
        await customer.GotoAsync(await store.CreateTransactionPayLinkAsync());

        var amount = customer.Page.GetByLabel("Pay another amount (USD)");
        await amount.FillAsync("40.00");

        // Act
        var answer = await RefusedPage.PostAsync(customer, RefusedPage.Button(customer, "Pay this amount"));

        // Assert: nothing changed but the message, and both ways to pay are there for when the wait is over.
        await RefusedPage.CheckAsync(customer, answer, "Your payment isn't started", "transaction-pay-refused");
        await Assertions.Expect(customer.Page.GetByRole(AriaRole.Heading, new() { Name = "Workshop on 12 May" })).ToBeVisibleAsync();
        await Assertions.Expect(amount).ToHaveValueAsync("40.00");
        await Assertions.Expect(RefusedPage.Button(customer, "Pay USD 120.00")).ToBeVisibleAsync();
    }
}

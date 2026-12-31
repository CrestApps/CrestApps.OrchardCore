using CrestApps.OrchardCore.Checkout;
using CrestApps.OrchardCore.Checkout.Models;
using CrestApps.OrchardCore.Checkout.Services;
using CrestApps.OrchardCore.Orders.Core;
using CrestApps.OrchardCore.Orders.Core.Models;
using CrestApps.OrchardCore.Orders.Core.Services;
using CrestApps.OrchardCore.PlaywrightTests.Infrastructure;
using CrestApps.OrchardCore.Testing.Playwright;
using CrestApps.OrchardCore.Transactions;
using CrestApps.OrchardCore.Transactions.Models;
using CrestApps.OrchardCore.Transactions.Services;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Playwright;
using OrchardCore.Environment.Shell;

namespace CrestApps.OrchardCore.PlaywrightTests.Orders;

/// <summary>
/// The store cancels an order whose older checkout took the buyer's money and never completed (issue 1794): the order's page
/// knows only its newer checkout, so the money is listed under Payment issues for the store to refund.
/// </summary>
public sealed class CanceledOrderPaymentJourneyTests
{
    private static readonly string[] _features =
    [
        CheckoutConstants.Features.TestProvider,
        OrderConstants.Features.Orders,

        // It has the Payment issues page.
        TransactionsConstants.Features.Area,
    ];

    // The status filter of an admin list, whose select Orchard Core's bootstrap-select replaces with a button that shows no focus.
    private static readonly string[] _upstreamFindings = ["focus-visible: button \"Open\""];

    // What sticks out of its column in the Grid layout covers the field beside it, which no check of the whole page sees.
    private const string DetailsOutsideTheirColumn =
        """
        row => [...row.querySelectorAll('.admin-list-grid-cell .badge')]
            .filter(badge => badge.getBoundingClientRect().right > badge.closest('.admin-list-grid-cell').getBoundingClientRect().right + 1)
            .map(badge => badge.innerText.trim())
        """;

    private readonly SiteFixture _site;

    public CanceledOrderPaymentJourneyTests(SiteFixture site)
    {
        _site = site;
    }

    public static TheoryData<string> Viewports => [.. Viewport.All.Select(viewport => viewport.Name)];

    [Theory]
    [MemberData(nameof(Viewports))]
    public async Task CancelingAnOrder_ListsTheMoneyItsOlderCheckoutTook(string viewportName)
    {
        // Arrange
        if (_site.Host is null)
        {
            Assert.Skip("The journey seeds its order in the hosted site.");
        }

        await using var store = await _site.OpenAsync(Viewport.Named(viewportName));
        await _site.Host.EnableFeaturesAsync(ShellSettings.DefaultShellName, _features);

        var order = await CreateOrderAsync();
        var paidSessionId = await PayWithoutCompletingAsync(order.ItemId);
        await StartCheckoutAsync(order.ItemId);

        // Act: the page shows an unpaid order, with nothing to refund, and the store cancels it.
        await OpenAsync(store, $"Admin/orders/{order.ItemId}");
        await Expect(store.Page.Locator("body")).ToContainTextAsync("Awaiting payment");
        await Expect(store.Page.Locator("#cancel-refund")).ToHaveCountAsync(0);

        await store.Page.GetByRole(AriaRole.Button, new PageGetByRoleOptions { Name = "Cancel order" }).ClickAsync();
        await store.Page.GetByRole(AriaRole.Dialog).GetByRole(AriaRole.Button, new LocatorGetByRoleOptions { Name = "Cancel order" }).ClickAsync();
        await Expect(store.Page.Locator("body")).ToContainTextAsync("The order was canceled.");

        // Assert: one payment issue names the order, the amount and the payment, in both layouts of the list.
        var paymentReference = await GetPaymentReferenceAsync(paidSessionId);

        foreach (var layout in new[] { "List", "Grid" })
        {
            await OpenAsync(store, $"Admin/payment-issues?layout={layout}");

            var issues = store.Page.Locator(layout == "List" ? ".admin-list li" : ".admin-list-grid-row").Filter(new LocatorFilterOptions { HasText = order.OrderNumber });

            await Expect(issues).ToHaveCountAsync(1);
            await Expect(issues).ToContainTextAsync($"order {order.OrderNumber} had been canceled");
            await Expect(issues).ToContainTextAsync("USD 40.00");
            await Expect(issues).ToContainTextAsync(paymentReference);
            Assert.Empty(await issues.EvaluateAsync<string[]>(DetailsOutsideTheirColumn));
            await CheckAsync(store, $"canceled-order-payment-issue-{layout}");
        }
    }

    private static ILocatorAssertions Expect(ILocator locator)
        => Assertions.Expect(locator);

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

        PageAssert.NoFindings(name, page, accessibility, ux, _upstreamFindings);
    }

    // An order the store made and sent to the buyer to pay.
    private async Task<Order> CreateOrderAsync()
    {
        var suffix = Guid.NewGuid().ToString("N")[..6].ToUpperInvariant();
        var order = new Order
        {
            ItemId = "order-" + suffix,
            OrderNumber = "261231-" + suffix,
            Status = OrderStatus.Draft,
            Currency = "USD",
            Subtotal = 40m,
            CustomerName = "Dana Reyes",
            CustomerEmail = "dana@example.com",
            CreatedUtc = DateTime.UtcNow,
            ModifiedUtc = DateTime.UtcNow,
            Invoice = new OrderInvoice { CreatedBy = "admin", SentUtc = DateTime.UtcNow },
            Lines = [new OrderLine { LineId = "line-1", Title = "Enamel camp mug", Sku = "MUG-1", Quantity = 1, UnitPrice = 40m, LineTotal = 40m }],
        };

        await _site.Host.InTenantAsync(ShellSettings.DefaultShellName, async services => await services.GetRequiredService<IOrderStore>().CreateAsync(order, TestContext.Current.CancellationToken));

        return order;
    }

    private Task<string> StartCheckoutAsync(string orderId)
        => _site.Host.InTenantAsync(ShellSettings.DefaultShellName, async services => (await services.GetRequiredService<ICheckoutEngine>().StartAsync(
            new StartCheckoutRequest { ReferenceType = CheckoutReferenceTypes.Order, ReferenceId = orderId },
            TestContext.Current.CancellationToken)).SessionId);

    // The buyer pays on one device, and the server stops before the checkout completes.
    private async Task<string> PayWithoutCompletingAsync(string orderId)
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var sessionId = await StartCheckoutAsync(orderId);

        InterruptedCheckouts.Interrupt(sessionId);

        await _site.Host.InTenantAsync(ShellSettings.DefaultShellName, async services =>
        {
            var begun = await services.GetRequiredService<ICheckoutEngine>().BeginPaymentAsync(sessionId, new BeginPaymentOptions { ProviderKey = "test" }, cancellationToken);
            Assert.True(begun.Succeeded, begun.ErrorMessage);
        });

        var result = await _site.Host.InTenantAsync(ShellSettings.DefaultShellName, services => services.GetRequiredService<ICheckoutEngine>().TryCompleteAsync(sessionId, cancellationToken));
        Assert.Equal(CheckoutCompletionStatus.Pending, result.Status);

        return sessionId;
    }

    private Task<string> GetPaymentReferenceAsync(string sessionId)
        => _site.Host.InTenantAsync(ShellSettings.DefaultShellName, async services =>
        {
            var payment = Assert.Single(await services.GetRequiredService<IPaymentAttemptStore>().GetBySessionAsync(sessionId, TestContext.Current.CancellationToken));
            Assert.Equal(PaymentAttemptState.Succeeded, payment.State);

            return payment.TransactionId;
        });
}

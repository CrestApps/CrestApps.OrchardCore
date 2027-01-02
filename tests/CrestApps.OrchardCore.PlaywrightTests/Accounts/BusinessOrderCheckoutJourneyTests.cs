using System.Text.Json.Nodes;
using CrestApps.OrchardCore.Accounts.B2B;
using CrestApps.OrchardCore.Checkout;
using CrestApps.OrchardCore.Orders.Core.Models;
using CrestApps.OrchardCore.Orders.Core.Services;
using CrestApps.OrchardCore.PlaywrightTests.Infrastructure;
using CrestApps.OrchardCore.Products.Core;
using CrestApps.OrchardCore.Testing;
using CrestApps.OrchardCore.Testing.Playwright;
using CrestApps.OrchardCore.Users;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Playwright;
using OrchardCore.Environment.Shell;
using IClock = OrchardCore.Modules.IClock;

namespace CrestApps.OrchardCore.PlaywrightTests.Accounts;

/// <summary>
/// The checkout of a business account's order: its 'Business account' step, for the account's buyer and for someone who opens
/// the order's pay link, and what the account's admin then sees.
/// </summary>
public sealed class BusinessOrderCheckoutJourneyTests
{
    private readonly SiteFixture _site;

    /// <summary>
    /// Initializes a new instance of the <see cref="BusinessOrderCheckoutJourneyTests"/> class.
    /// </summary>
    /// <param name="site">The site.</param>
    public BusinessOrderCheckoutJourneyTests(SiteFixture site)
    {
        _site = site;
    }

    /// <summary>
    /// Gets the viewports each journey runs at.
    /// </summary>
    public static TheoryData<string> Viewports => [.. Viewport.All.Select(viewport => viewport.Name)];

    /// <summary>
    /// An order within the account's budget is paid from its link as before, past the step that says who it is for.
    /// </summary>
    /// <param name="viewportName">The viewport.</param>
    [Theory]
    [MemberData(nameof(Viewports))]
    public async Task APayLink_SaysWhichAccountTheOrderIsFor_AndPaysIt(string viewportName)
    {
        // Arrange
        await using var guest = await OpenAsync(viewportName);
        var account = await BusinessAccount.CreateAsync(_site, monthlyBudget: 500m);
        var order = await AddOrderToPayAsync(account, "FAB-300", 90m);

        // Act 1
        await OpenPayLinkAsync(guest, order.ItemId);

        // Assert
        await Expect(guest.Page.GetByText("This order is for Fabrikam Ltd.")).ToBeVisibleAsync();
        await Expect(guest.Page.Locator("main")).Not.ToContainTextAsync("$500");
        await CheckAsync(guest, "business-pay-link");

        // Act 2
        await ContinueAsync(guest);
        await guest.Page.GetByRole(AriaRole.Button, new PageGetByRoleOptions { Name = "Pay now" }).ClickAsync();

        // Assert
        await guest.Page.WaitForURLAsync(url => url.Contains("/Confirmation/", StringComparison.OrdinalIgnoreCase));
        await CheckAsync(guest, "business-pay-link-paid");
        Assert.Equal(OrderStatus.Paid, (await FindOrderAsync(order.ItemId)).Status);
    }

    /// <summary>
    /// An order past the account's budget waits for its admin, whoever pays it: the payer asks for the approval, the admin
    /// is told why it needs one, and the link then pays it.
    /// </summary>
    /// <param name="viewportName">The viewport.</param>
    [Theory]
    [MemberData(nameof(Viewports))]
    public async Task APayLink_AsksForTheApprovalTheOrderNeeds_AndPaysItOnceApproved(string viewportName)
    {
        // Arrange
        await using var guest = await OpenAsync(viewportName);
        var account = await BusinessAccount.CreateAsync(_site, monthlyBudget: 500m);
        var order = await AddOrderToPayAsync(account, "FAB-301", 640m, purchaseOrderNumber: "PO-7781");

        // Act 1: the payer can't go on without the approval.
        await OpenPayLinkAsync(guest, order.ItemId);
        await Expect(guest.Page.Locator(".alert-warning")).ToContainTextAsync("An account admin has to approve this order first: Fabrikam Ltd asks for it on orders like this one.");
        await Expect(guest.Page.GetByText("Purchase order PO-7781")).ToBeVisibleAsync();
        await CheckAsync(guest, "business-pay-link-approval");
        await ContinueAsync(guest);
        await Expect(guest.Page.Locator("main")).ToContainTextAsync("This order needs an account admin's approval");
        await Expect(guest.Page.Locator("main")).Not.ToContainTextAsync("$500");

        // Act 2: they ask for it.
        await guest.Page.GetByLabel("Ask for approval").CheckAsync();
        await ContinueAsync(guest);

        // Assert
        await Expect(guest.Page.Locator("main")).ToContainTextAsync("Sent for approval. The order's buyer is emailed when it's decided; open its pay link again then.");
        await CheckAsync(guest, "business-pay-link-asked");

        // The link shows the order until then, without the account's figures.
        await OpenPayLinkAsync(guest, order.ItemId);
        await Expect(guest.Page.GetByText("Waiting for approval. We'll email you when it's decided.")).ToBeVisibleAsync();
        await CheckAsync(guest, "business-order-waiting");

        // Act 3: the admin sees why, and approves it.
        await using (var admin = await _site.OpenAsync(Viewport.Named(viewportName), signedIn: false))
        {
            await admin.SignInAsync(account.AdminName, TestSiteLogin.Password);
            await admin.GotoAsync("account/business");

            var waiting = admin.Page.Locator(".card.border-warning");

            await Expect(waiting).ToContainTextAsync("Someone with the order's pay link asked");
            await Expect(waiting).ToContainTextAsync("monthly budget of $500");
            await CheckAsync(admin, "business-account-asked-by-link");
            await waiting.GetByRole(AriaRole.Button, new LocatorGetByRoleOptions { Name = "Approve" }).ClickAsync();
            await Expect(admin.Page.GetByText("The buyer can pay it now.")).ToBeVisibleAsync();
        }

        // Act 4: the same link pays it.
        await OpenPayLinkAsync(guest, order.ItemId);
        await ContinueAsync(guest);
        await guest.Page.GetByRole(AriaRole.Button, new PageGetByRoleOptions { Name = "Pay now" }).ClickAsync();

        // Assert
        await guest.Page.WaitForURLAsync(url => url.Contains("/Confirmation/", StringComparison.OrdinalIgnoreCase));
        await CheckAsync(guest, "business-pay-link-approved-paid");
        Assert.Equal(OrderStatus.Paid, (await FindOrderAsync(order.ItemId)).Status);
    }

    /// <summary>
    /// An order the account approved for a smaller total: who opens its link is told that, and has no box to ask for an approval.
    /// </summary>
    /// <param name="viewportName">The viewport.</param>
    [Theory]
    [MemberData(nameof(Viewports))]
    public async Task APayLink_OfAnOrderApprovedForLess_LeavesAskingAgainToTheAccountsBuyers(string viewportName)
    {
        // Arrange
        await using var guest = await OpenAsync(viewportName);
        var account = await BusinessAccount.CreateAsync(_site, monthlyBudget: 500m);
        var order = await AddOrderAsync(account, "FAB-302", OrderStatus.Draft, 640m, "USD", (order, now) =>
        {
            order.Invoice = new OrderInvoice { CreatedBy = "Store", SentUtc = now };
            order.Approval = new OrderApproval { Status = OrderApprovalStatus.Approved, Amount = 600m, Currency = "USD", RequestedUtc = now, DecidedUtc = now };
        });

        // Act
        await OpenPayLinkAsync(guest, order.ItemId);

        // Assert
        await Expect(guest.Page.Locator(".alert-warning")).ToContainTextAsync("An account admin approved this order for another total.");
        await Expect(guest.Page.GetByLabel("Ask for approval")).ToHaveCountAsync(0);
        await CheckAsync(guest, "business-pay-link-approved-for-less");

        await ContinueAsync(guest);
        await Expect(guest.Page.Locator("main")).ToContainTextAsync("sign in as a buyer of Fabrikam Ltd to ask for the new total");
        Assert.Equal((OrderApprovalStatus.Approved, 600m), ((await FindOrderAsync(order.ItemId)).Approval.Status, (await FindOrderAsync(order.ItemId)).Approval.Amount));
    }

    /// <summary>
    /// The budget is in USD and the store has no rate for euros: the step says so to the buyer, and the account page lists
    /// what was spent in euros apart.
    /// </summary>
    /// <param name="viewportName">The viewport.</param>
    [Theory]
    [MemberData(nameof(Viewports))]
    public async Task AnOrderInACurrencyWithoutARate_NeedsApproval_AndTheAccountPageListsItApart(string viewportName)
    {
        // Arrange: 60 euros, and 120 dollars and 80 euros spent.
        await using var buyer = await OpenAsync(viewportName);
        var account = await BusinessAccount.CreateAsync(_site, monthlyBudget: 500m);
        var order = await AddOrderToPayAsync(account, "FAB-302", 60m, "EUR");

        await AddPaidOrderAsync(account, "FAB-303", 120m, "USD");
        await AddPaidOrderAsync(account, "FAB-304", 80m, "EUR");
        await buyer.SignInAsync(account.BuyerName, TestSiteLogin.Password);

        // Act 1
        await buyer.GotoAsync($"account/orders/{order.ItemId}/pay");
        await PassContactStepAsync(buyer);

        // Assert
        await Expect(buyer.Page.GetByText("You're ordering for Fabrikam Ltd.")).ToBeVisibleAsync();
        await Expect(buyer.Page.Locator(".alert-warning")).ToContainTextAsync("its total is in EUR, which can't be converted to USD, the currency of the account's limits");
        await CheckAsync(buyer, "business-step-currency");

        // Act 2
        await buyer.GotoAsync("account/business");

        // Assert
        await Expect(buyer.Page.GetByText("Monthly budget: $500, $120 spent or committed this month.")).ToBeVisibleAsync();
        await Expect(buyer.Page.GetByText("Also spent or committed: €80. It can't be converted to USD, so buyers' orders need an admin's approval this month.")).ToBeVisibleAsync();
        await CheckAsync(buyer, "business-account-currencies");
    }

    private static ILocatorAssertions Expect(ILocator locator)
        => Assertions.Expect(locator);

    private static async Task ContinueAsync(SitePage page)
    {
        await page.Page.Locator("#checkout-submit").ClickAsync();
        await page.Page.WaitForLoadStateAsync(LoadState.NetworkIdle);
    }

    private static async Task CheckAsync(SitePage page, string name)
    {
        var accessibility = await page.CheckAccessibilityAsync();
        var ux = await page.CheckUxAsync();
        await page.ScreenshotAsync(name);

        PageAssert.NoFindings(name, page, accessibility, ux);
    }

    private async Task<SitePage> OpenAsync(string viewportName)
    {
        if (_site.Host is null)
        {
            Assert.Skip("The journey seeds its account in the hosted site.");
        }

        var page = await _site.OpenAsync(Viewport.Named(viewportName), signedIn: false);

        await _site.Host.EnableFeaturesAsync(ShellSettings.DefaultShellName, UsersConstants.Feature.Account, B2BAccountsConstants.Feature, CheckoutConstants.Features.TestProvider, ProductConstants.Feature.Listing, "CrestApps.OrchardCore.Customers");

        // The pay link is made outside a request, from the site's own address.
        await _site.Host.RunRecipeAsync(ShellSettings.DefaultShellName, new JsonObject
        {
            ["name"] = "SiteAddress",
            ["steps"] = new JsonArray(new JsonObject { ["name"] = "Settings", ["BaseUrl"] = _site.SiteUrl.ToString().TrimEnd('/') }),
        });

        // The site makes its links once it has answered a request.
        await page.GotoAsync("orders/track");

        return page;
    }

    private async Task OpenPayLinkAsync(SitePage page, string orderId)
    {
        var link = await _site.Host.InTenantAsync(ShellSettings.DefaultShellName, async services =>
            await services.GetRequiredService<IOrderLinkService>().CreatePayUrlAsync(await services.GetRequiredService<IOrderStore>().FindByIdAsync(orderId, TestContext.Current.CancellationToken)));

        await page.GotoAsync(link);
        await PassContactStepAsync(page);
    }

    // The checkout of an order opens at its 'Contact' step, already filled in from the order, when Customers is on.
    private static async Task PassContactStepAsync(SitePage page)
    {
        if (await page.Page.GetByRole(AriaRole.Textbox, new PageGetByRoleOptions { Name = "Full name" }).CountAsync() > 0)
        {
            await ContinueAsync(page);
        }
    }

    private Task<Order> FindOrderAsync(string orderId)
        => _site.Host.InTenantAsync(ShellSettings.DefaultShellName, async services => await services.GetRequiredService<IOrderStore>().FindByIdAsync(orderId, TestContext.Current.CancellationToken));

    // An order the store sent the account's buyer to pay.
    private Task<Order> AddOrderToPayAsync(BusinessAccount account, string number, decimal total, string currency = "USD", string purchaseOrderNumber = null)
        => AddOrderAsync(account, number, OrderStatus.Draft, total, currency, (order, now) =>
        {
            order.PurchaseOrderNumber = purchaseOrderNumber;
            order.Invoice = new OrderInvoice { CreatedBy = "Store", SentUtc = now };
        });

    private Task<Order> AddPaidOrderAsync(BusinessAccount account, string number, decimal total, string currency)
        => AddOrderAsync(account, number, OrderStatus.Paid, total, currency, (order, now) =>
        {
            order.Total = total;
            order.PaidUtc = now;
        });

    private Task<Order> AddOrderAsync(BusinessAccount account, string number, OrderStatus status, decimal total, string currency, Action<Order, DateTime> configure)
        => _site.Host.InTenantAsync(ShellSettings.DefaultShellName, async services =>
        {
            var now = services.GetRequiredService<IClock>().UtcNow;
            var order = account.CreateOrder(number, status, total, now, currency);

            configure(order, now);
            await services.GetRequiredService<IOrderStore>().CreateAsync(order, TestContext.Current.CancellationToken);

            return order;
        });
}

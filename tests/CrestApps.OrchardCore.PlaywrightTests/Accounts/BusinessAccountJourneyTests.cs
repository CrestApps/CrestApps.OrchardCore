using CrestApps.OrchardCore.Accounts.B2B;
using CrestApps.OrchardCore.Accounts.B2B.Models;
using CrestApps.OrchardCore.Accounts.Models;
using CrestApps.OrchardCore.Checkout;
using CrestApps.OrchardCore.Checkout.Models;
using CrestApps.OrchardCore.Checkout.Services;
using CrestApps.OrchardCore.Orders.Core.Models;
using CrestApps.OrchardCore.Orders.Core.Services;
using CrestApps.OrchardCore.PlaywrightTests.Infrastructure;
using CrestApps.OrchardCore.Testing;
using CrestApps.OrchardCore.Testing.Playwright;
using CrestApps.OrchardCore.Users;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Playwright;
using OrchardCore.ContentManagement;
using OrchardCore.Environment.Shell;
using IClock = OrchardCore.Modules.IClock;

namespace CrestApps.OrchardCore.PlaywrightTests.Accounts;

/// <summary>
/// The Business account page of an account's admin: what the account's monthly budget says it spent or committed, and
/// the orders waiting for approval, however many orders the account has.
/// </summary>
public sealed class BusinessAccountJourneyTests
{
    private const string AccountPath = "account/business";

    private static readonly string[] _features =
    [
        UsersConstants.Feature.Account,
        B2BAccountsConstants.Feature,
        CheckoutConstants.Features.TestProvider,
    ];

    private static readonly SemaphoreSlim _setUp = new(1, 1);
    private static bool _isSetUp;

    private readonly SiteFixture _site;

    /// <summary>
    /// Initializes a new instance of the <see cref="BusinessAccountJourneyTests"/> class.
    /// </summary>
    /// <param name="site">The site.</param>
    public BusinessAccountJourneyTests(SiteFixture site)
    {
        _site = site;
    }

    /// <summary>
    /// Gets the viewports each journey runs at.
    /// </summary>
    public static TheoryData<string> Viewports => [.. Viewport.All.Select(viewport => viewport.Name)];

    /// <summary>
    /// Issue 1798: an order the store sent to pay went back to unpaid when its checkout expired, and kept counting
    /// against the account's budget for the rest of the month.
    /// </summary>
    /// <param name="viewportName">The viewport.</param>
    [Theory]
    [MemberData(nameof(Viewports))]
    public async Task TheBudget_CountsAPaymentThatBegan_AndLetsItGoWhenItsCheckoutExpires(string viewportName)
    {
        // Arrange: a buyer's order of 60.02, an amount the test provider declines.
        await using var page = await OpenAsync(viewportName);
        var account = await CreateAccountAsync();
        var sessionId = await BeginPaymentAsync(account, 60.02m);

        await page.SignInAsync(account.AdminName, TestSiteLogin.Password);

        // Act 1: the payment began and was declined, and its checkout is still open.
        await OpenAccountAsync(page);
        await Expect(page.Page.GetByText("$60.02 spent or committed this month")).ToBeVisibleAsync();
        await CheckAsync(page, "business-account-budget-held");

        // Act 2: the checkout expires, as the sweep does with one nobody finished.
        await _site.Host.InTenantAsync(ShellSettings.DefaultShellName, services =>
            services.GetRequiredService<ICheckoutEngine>().ExpireAsync(sessionId, TestContext.Current.CancellationToken));
        await OpenAccountAsync(page);

        // Assert
        await CheckAsync(page, "business-account-budget-expired");
        await Expect(page.Page.GetByText("$0 spent or committed this month")).ToBeVisibleAsync();
    }

    /// <summary>
    /// Issue 1798: the approvals were looked for in the 200 newest unpaid orders, and the budget read 1,000 paid orders.
    /// </summary>
    /// <param name="viewportName">The viewport.</param>
    [Theory]
    [MemberData(nameof(Viewports))]
    public async Task AnAdmin_ApprovesAnOrderBehindManyOthers_AndTheBudgetCountsEveryPaidOrder(string viewportName)
    {
        // Arrange: 1,001 paid orders of 1.00, and an order waiting for approval behind 201 newer checkouts.
        await using var page = await OpenAsync(viewportName);
        var account = await CreateAccountAsync();

        await AddManyOrdersAsync(account);
        await page.SignInAsync(account.AdminName, TestSiteLogin.Password);

        // Act 1
        await OpenAccountAsync(page);
        await CheckAsync(page, "business-account-approvals");

        // Assert: 1,001 paid and 40 waiting.
        var waiting = page.Page.Locator(".card.border-warning");

        await Expect(waiting).ToContainTextAsync("1 order waiting for your approval");
        await Expect(page.Page.GetByText("$1,041 spent or committed this month")).ToBeVisibleAsync();

        // Act 2: the admin approves it.
        await waiting.GetByRole(AriaRole.Button, new LocatorGetByRoleOptions { Name = "Approve" }).ClickAsync();
        await page.Page.WaitForLoadStateAsync(LoadState.NetworkIdle);

        // Assert
        await Expect(waiting).ToHaveCountAsync(0);
        await Expect(page.Page.GetByText("The buyer can pay it now.")).ToBeVisibleAsync();
        await CheckAsync(page, "business-account-approved");
    }

    private static ILocatorAssertions Expect(ILocator locator)
        => Assertions.Expect(locator);

    private static async Task OpenAccountAsync(SitePage page)
    {
        var response = await page.GotoAsync(AccountPath);

        Assert.True(response?.Ok, $"{AccountPath} answered {response?.Status}.");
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

        await _setUp.WaitAsync(TestContext.Current.CancellationToken);

        try
        {
            if (!_isSetUp)
            {
                await _site.Host.EnableFeaturesAsync(ShellSettings.DefaultShellName, _features);
                _isSetUp = true;
            }
        }
        finally
        {
            _setUp.Release();
        }

        return page;
    }

    // An account of this test only, with a monthly budget of 5,000, an admin and a buyer.
    private async Task<BusinessAccount> CreateAccountAsync()
    {
        var suffix = Guid.NewGuid().ToString("N")[..8];
        var adminName = "owner" + suffix;
        var buyerName = "buyer" + suffix;

        return await _site.Host.InTenantAsync(ShellSettings.DefaultShellName, async services =>
        {
            var adminId = await OrchardTestHost.CreateUserAsync(services, adminName);
            var buyerId = await OrchardTestHost.CreateUserAsync(services, buyerName);
            var contentManager = services.GetRequiredService<IContentManager>();
            var account = await contentManager.NewAsync("Account");

            account.DisplayText = "Fabrikam Ltd";
            account.Apply(new AccountMembersPart
            {
                Members =
                [
                    new AccountMember { UserId = adminId, UserName = adminName, Email = "admin@fabrikam.example", Role = AccountMemberRole.Admin },
                    new AccountMember { UserId = buyerId, UserName = buyerName, Email = "ana@fabrikam.example", Role = AccountMemberRole.Member },
                ],
            });
            account.Apply(new B2BAccountPart { Enabled = true, MonthlyBudget = 5000m });

            await contentManager.CreateAsync(account, VersionOptions.Published);

            return new BusinessAccount(account.ContentItemId, adminName, buyerId);
        });
    }

    // An order the store sent the buyer to pay, whose payment the buyer began and the test provider declined.
    private async Task<string> BeginPaymentAsync(BusinessAccount account, decimal total)
        => await _site.Host.InTenantAsync(ShellSettings.DefaultShellName, async services =>
        {
            var cancellationToken = TestContext.Current.CancellationToken;
            var now = services.GetRequiredService<IClock>().UtcNow;
            var order = CreateOrder(account, "FAB-100", OrderStatus.Draft, total, now);

            order.Invoice = new OrderInvoice { CreatedBy = "Store", SentUtc = now };
            await services.GetRequiredService<IOrderStore>().CreateAsync(order, cancellationToken);

            var engine = services.GetRequiredService<ICheckoutEngine>();
            var session = await engine.StartAsync(new StartCheckoutRequest
            {
                ReferenceType = CheckoutReferenceTypes.Order,
                ReferenceId = order.ItemId,
                OwnerId = account.BuyerId,
            }, cancellationToken);
            var outcome = await engine.BeginPaymentAsync(session.SessionId, new BeginPaymentOptions { ProviderKey = "test" }, cancellationToken);

            Assert.True(outcome.Declined, $"The payment was not declined: {outcome.ErrorMessage}");

            return session.SessionId;
        });

    private async Task AddManyOrdersAsync(BusinessAccount account)
        => await _site.Host.InTenantAsync(ShellSettings.DefaultShellName, async services =>
        {
            var cancellationToken = TestContext.Current.CancellationToken;
            var orders = services.GetRequiredService<IOrderStore>();
            var now = services.GetRequiredService<IClock>().UtcNow;

            for (var i = 0; i < 1001; i++)
            {
                var paid = CreateOrder(account, $"FAB-P{i}", OrderStatus.Paid, 1m, now.AddSeconds(-1000 - i));

                paid.Total = 1m;
                paid.PaidUtc = now;
                await orders.CreateAsync(paid, cancellationToken);
            }

            var waiting = CreateOrder(account, "FAB-200", OrderStatus.Draft, 40m, now.AddSeconds(-900));

            waiting.Invoice = new OrderInvoice { CreatedBy = "Ana" };
            waiting.Approval = new OrderApproval
            {
                Status = OrderApprovalStatus.Pending,
                Reason = "it's over your order limit of $25.00",
                Amount = 40m,
                Currency = "USD",
                RequestedUtc = now,
                RequestedBy = "Ana",
            };
            await orders.CreateAsync(waiting, cancellationToken);

            for (var i = 0; i < 201; i++)
            {
                await orders.CreateAsync(CreateOrder(account, $"FAB-D{i}", OrderStatus.Draft, 5m, now.AddSeconds(-i)), cancellationToken);
            }
        });

    private static Order CreateOrder(BusinessAccount account, string number, OrderStatus status, decimal price, DateTime createdUtc)
        => new()
        {
            ItemId = Guid.NewGuid().ToString("N")[..26],
            OrderNumber = $"{number}-{account.AccountId[..4]}",
            Status = status,
            AccountId = account.AccountId,
            UserId = account.BuyerId,
            CustomerName = "Ana Buyer",
            CustomerEmail = "ana@fabrikam.example",
            Currency = "USD",
            CreatedUtc = createdUtc,
            Subtotal = price,
            Lines = [new OrderLine { LineId = "line-1", Title = "Office chair", Quantity = 1, UnitPrice = price, LineTotal = price }],
        };

    private sealed record BusinessAccount(string AccountId, string AdminName, string BuyerId);
}

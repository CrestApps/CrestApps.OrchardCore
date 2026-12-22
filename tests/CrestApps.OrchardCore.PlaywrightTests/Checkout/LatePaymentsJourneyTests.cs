using System.Text.Json.Nodes;
using CrestApps.OrchardCore.Accounts;
using CrestApps.OrchardCore.Accounts.Models;
using CrestApps.OrchardCore.Addresses.Models;
using CrestApps.OrchardCore.Checkout;
using CrestApps.OrchardCore.Checkout.Services;
using CrestApps.OrchardCore.Invoicing;
using CrestApps.OrchardCore.Invoicing.Models;
using CrestApps.OrchardCore.Invoicing.Services;
using CrestApps.OrchardCore.Parties.Models;
using CrestApps.OrchardCore.Payments;
using CrestApps.OrchardCore.PlaywrightTests.Infrastructure;
using CrestApps.OrchardCore.Testing;
using CrestApps.OrchardCore.Testing.Playwright;
using CrestApps.OrchardCore.Transactions;
using CrestApps.OrchardCore.Transactions.Services;
using CrestApps.OrchardCore.Users;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Playwright;
using OrchardCore.ContentManagement;
using OrchardCore.Environment.Shell;

namespace CrestApps.OrchardCore.PlaywrightTests.Checkout;

/// <summary>
/// An invoice charged to a payment method that takes days: the customer and the store see that the payment is being
/// processed, then that it is paid, then that the customer's bank took it back.
/// </summary>
public sealed class LatePaymentsJourneyTests
{
    private const string StorefrontTheme = "CrestApps.OrchardCore.StorefrontTheme";

    // The test provider keeps a charge that ends in .06 processing until it is two minutes old.
    private const decimal ProcessingAmount = 100.06m;

    private static readonly string[] _features =
    [
        UsersConstants.Feature.Account,
        AccountsConstants.MembersFeature,
        CheckoutConstants.Features.TestProvider,
        InvoicingConstants.Features.Area,
        StorefrontTheme,
    ];

    // The close button of a notification: TheTheme's Bootstrap toast, which the storefront theme shows as it is. And the
    // status filter of an admin list, whose select Orchard Core's bootstrap-select replaces with a button that shows no focus.
    private static readonly string[] _upstreamFindings =
    [
        "target-size: button.btn-close.btn-close-white",
        "focus-visible: button \"Open\"",
    ];

    private static readonly SemaphoreSlim _setUp = new(1, 1);
    private static bool _isSetUp;

    private readonly SiteFixture _site;

    public LatePaymentsJourneyTests(SiteFixture site)
    {
        _site = site;
    }

    public static TheoryData<string> Viewports => [.. Viewport.All.Select(viewport => viewport.Name)];

    [Theory]
    [MemberData(nameof(Viewports))]
    public async Task AnInvoicePaidByASlowPayment_ShowsItProcessing_ThenPaid_ThenReturned(string viewportName)
    {
        // Arrange: an account's invoice is charged to its payment method when it is issued.
        if (_site.Host is null)
        {
            Assert.Skip("The journey seeds its invoice in the hosted site.");
        }

        var viewport = Viewport.Named(viewportName);

        await using var customer = await _site.OpenAsync(viewport, signedIn: false);
        await SetUpAsync();

        var (account, accountName, customerName) = await CreateAccountAsync();
        var invoice = await IssueInvoiceAsync(account, accountName);
        await customer.SignInAsync(customerName, TestSiteLogin.Password);

        await using var store = await _site.OpenAsync(viewport);

        // Assert 1: the customer sees the payment is on its way, and can't pay again.
        var row = customer.Page.Locator("tr").Filter(new LocatorFilterOptions { HasText = invoice.Number });
        await OpenAsync(customer, "my-invoices");
        await Expect(row).ToContainTextAsync("Processing");
        await CheckAsync(customer, "late-payment-my-invoices-processing");

        await OpenAsync(customer, $"my-invoices/{invoice.ItemId}");
        await Expect(customer.Page.Locator("body")).ToContainTextAsync("is being processed");
        await Expect(PayButton(customer)).ToHaveCountAsync(0);
        await CheckAsync(customer, "late-payment-my-invoice-processing");

        // Assert 2: so does the store, on the invoice and on its transaction.
        await OpenAsync(store, $"Admin/invoices/detail/{invoice.ItemId}");
        await Expect(store.Page.Locator("body")).ToContainTextAsync("Payment processing");
        await CheckAsync(store, "late-payment-admin-invoice-processing");

        await OpenAsync(store, $"Admin/transactions/detail/{invoice.TransactionId}");
        await Expect(store.Page.Locator("body")).ToContainTextAsync("being processed");
        await CheckAsync(store, "late-payment-admin-transaction-processing");

        // Act 1: the payment clears.
        await ClearAsync(invoice.TransactionId);

        // Assert 3
        await OpenAsync(customer, "my-invoices");
        await Expect(row).ToContainTextAsync("Paid");
        await CheckAsync(customer, "late-payment-my-invoices-paid");

        // Act 2: days later the customer's bank takes the payment back.
        await ReturnAsync(invoice.TransactionId);

        // Assert 4: the customer is told, and can pay again.
        await OpenAsync(customer, $"my-invoices/{invoice.ItemId}");
        await Expect(customer.Page.Locator("body")).ToContainTextAsync("Your bank returned your payment");
        await Expect(PayButton(customer)).ToHaveCountAsync(1);
        await CheckAsync(customer, "late-payment-my-invoice-returned");

        // Assert 5: the store sees it on the invoice, and in the payment issues that wait for a person.
        await OpenAsync(store, $"Admin/invoices/detail/{invoice.ItemId}");
        await Expect(store.Page.Locator("body")).ToContainTextAsync("Payment returned");
        await CheckAsync(store, "late-payment-admin-invoice-returned");

        await OpenAsync(store, "Admin/payment-issues");
        await Expect(store.Page.Locator("body")).ToContainTextAsync("A payment was returned by the bank");

        // The row's note field and button leave the text room to be read, on a phone too.
        var issue = store.Page.Locator(".admin-list li").Filter(new LocatorFilterOptions { HasText = "A payment was returned by the bank" }).First;
        var description = await issue.Locator(".admin-list-secondary").First.BoundingBoxAsync();
        Assert.True(description.Width >= 200, $"What to do about a payment issue is {description.Width} px wide.");
        await CheckAsync(store, "late-payment-admin-payment-issue");
    }

    private static ILocatorAssertions Expect(ILocator locator)
        => Assertions.Expect(locator);

    private static ILocator PayButton(SitePage page)
        => page.Page.GetByRole(AriaRole.Button, new PageGetByRoleOptions { Name = "Pay this invoice" });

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

    // The features the journey needs, enabled once for the run, with the storefront theme as the site's theme.
    private async Task SetUpAsync()
    {
        await _setUp.WaitAsync(TestContext.Current.CancellationToken);

        try
        {
            if (_isSetUp)
            {
                return;
            }

            await _site.Host.EnableFeaturesAsync(ShellSettings.DefaultShellName, _features);
            await _site.Host.RunRecipeAsync(ShellSettings.DefaultShellName, new JsonObject
            {
                ["name"] = "LatePaymentsJourney",
                ["steps"] = new JsonArray(new JsonObject
                {
                    ["name"] = "Themes",
                    ["Site"] = StorefrontTheme,
                }),
            });

            _isSetUp = true;
        }
        finally
        {
            _setUp.Release();
        }
    }

    // An account of this test only, whose admin sees its invoices, with a payment method of the test provider.
    private async Task<(PartyRef Account, string AccountName, string CustomerName)> CreateAccountAsync()
    {
        var suffix = Guid.NewGuid().ToString("N")[..8];
        var customerName = "payer" + suffix;
        var accountName = "Contoso " + suffix;

        var account = await _site.Host.InTenantAsync(ShellSettings.DefaultShellName, async services =>
        {
            var userId = await OrchardTestHost.CreateUserAsync(services, customerName);
            var contentManager = services.GetRequiredService<IContentManager>();
            var contentItem = await contentManager.NewAsync("Account");

            contentItem.DisplayText = accountName;
            contentItem.Apply(new AccountMembersPart
            {
                Members =
                [
                    new AccountMember { UserId = userId, UserName = customerName, Email = customerName + "@example.com", Role = AccountMemberRole.Admin },
                ],
            });

            await contentManager.CreateAsync(contentItem, VersionOptions.Published);

            var party = new PartyRef(PartyKinds.Account, contentItem.ContentItemId);

            await services.GetRequiredService<ISavedPaymentMethodStore>().SaveAsync(
                party,
                new SavedPaymentMethod
                {
                    ProviderKey = "test",
                    CustomerReference = "test_cus_" + suffix,
                    PaymentMethodReference = "test_pm_" + suffix,
                    Brand = "visa",
                    Last4 = "4242",
                    ExpirationMonth = 12,
                    ExpirationYear = 2040,
                },
                cancellationToken: TestContext.Current.CancellationToken);

            return party;
        });

        return (account, accountName, customerName);
    }

    // Issues an invoice billed to the account, which charges it.
    private async Task<Invoice> IssueInvoiceAsync(PartyRef account, string accountName)
    {
        var cancellationToken = TestContext.Current.CancellationToken;

        var draftId = await _site.Host.InTenantAsync(ShellSettings.DefaultShellName, async services =>
        {
            var manager = services.GetRequiredService<IInvoiceManager>();
            var invoice = await manager.NewAsync(cancellationToken: cancellationToken);

            invoice.Currency = "USD";
            invoice.AutoCharge = true;
            invoice.BillTo = new DocumentParty
            {
                Party = account,
                Contact = new ContactInfo { Name = accountName, Email = "ap@example.com" },
            };
            invoice.Lines.Add(new DocumentLine { Id = "line-1", Name = "Hosting", Quantity = 1m, UnitPrice = ProcessingAmount });

            await manager.CreateAsync(invoice, cancellationToken);

            return invoice.ItemId;
        });

        return await _site.Host.InTenantAsync(ShellSettings.DefaultShellName, async services =>
        {
            var issued = await services.GetRequiredService<IInvoiceCommandService>().IssueAsync(draftId, cancellationToken);
            Assert.True(issued.Succeeded, string.Join(" ", issued.Errors));

            return issued.Invoice;
        });
    }

    // Makes the payment old enough for the test provider to have settled it, and reports that it did.
    private async Task ClearAsync(string transactionId)
    {
        var cancellationToken = TestContext.Current.CancellationToken;

        var attemptId = await _site.Host.InTenantAsync(ShellSettings.DefaultShellName, async services =>
        {
            var attempts = services.GetRequiredService<IPaymentAttemptStore>();
            var attempt = Assert.Single(await attempts.GetByReferenceAsync(TransactionsConstants.ReferenceTypes.Transaction, transactionId, cancellationToken));

            attempt.CreatedUtc = attempt.CreatedUtc.AddMinutes(-3);
            await attempts.UpdateAsync(attempt, cancellationToken);

            return attempt.ItemId;
        });

        var result = await _site.Host.InTenantAsync(ShellSettings.DefaultShellName, services => services.GetRequiredService<IPaymentResolutionService>()
            .ClearedAsync(new PaymentResolutionContext { PaymentAttemptId = attemptId }, cancellationToken));

        Assert.Equal(PaymentResolutionStatus.Applied, result.Status);
    }

    private async Task ReturnAsync(string transactionId)
    {
        var cancellationToken = TestContext.Current.CancellationToken;

        var result = await _site.Host.InTenantAsync(ShellSettings.DefaultShellName, async services =>
        {
            var attempt = Assert.Single(await services.GetRequiredService<IPaymentAttemptStore>().GetByReferenceAsync(TransactionsConstants.ReferenceTypes.Transaction, transactionId, cancellationToken));

            return await services.GetRequiredService<IPaymentResolutionService>().ReturnedAsync(new PaymentResolutionContext
            {
                PaymentAttemptId = attempt.ItemId,
                FailureKind = PaymentFailureKinds.Retryable,
                ReasonCode = "R01",
                Reason = "Insufficient funds",
            }, cancellationToken);
        });

        Assert.Equal(PaymentResolutionStatus.Applied, result.Status);
    }
}

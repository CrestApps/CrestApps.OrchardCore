using System.Text.Json.Nodes;
using CrestApps.OrchardCore.Accounts;
using CrestApps.OrchardCore.Accounts.Models;
using CrestApps.OrchardCore.Addresses.Models;
using CrestApps.OrchardCore.BusinessDocuments.Models;
using CrestApps.OrchardCore.Checkout;
using CrestApps.OrchardCore.Invoicing;
using CrestApps.OrchardCore.Invoicing.Models;
using CrestApps.OrchardCore.Invoicing.Services;
using CrestApps.OrchardCore.Parties.Models;
using CrestApps.OrchardCore.PlaywrightTests.Infrastructure;
using CrestApps.OrchardCore.Testing;
using CrestApps.OrchardCore.Testing.Playwright;
using CrestApps.OrchardCore.Users;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Playwright;
using OrchardCore.ContentManagement;
using OrchardCore.Environment.Shell;

namespace CrestApps.OrchardCore.PlaywrightTests.Checkout;

/// <summary>
/// An account's billing admin keeps a payment method for the account on its payment methods page, and an invoice billed
/// to the account is charged to it when it is issued.
/// </summary>
public sealed class AccountPaymentMethodsJourneyTests
{
    private const string StorefrontTheme = "CrestApps.OrchardCore.StorefrontTheme";

    private static readonly string[] _features =
    [
        UsersConstants.Feature.Account,
        AccountsConstants.MembersFeature,
        CheckoutConstants.Features.TestProvider,
        InvoicingConstants.Features.Area,
        StorefrontTheme,
    ];

    // The close button of a notification: TheTheme's Bootstrap toast, which the storefront theme shows as it is.
    private static readonly string[] _upstreamFindings = ["target-size: button.btn-close.btn-close-white"];

    private static readonly SemaphoreSlim _setUp = new(1, 1);
    private static bool _isSetUp;

    private readonly SiteFixture _site;

    public AccountPaymentMethodsJourneyTests(SiteFixture site)
    {
        _site = site;
    }

    public static TheoryData<string> Viewports => [.. Viewport.All.Select(viewport => viewport.Name)];

    [Theory]
    [MemberData(nameof(Viewports))]
    public async Task AnAccountsBillingAdmin_KeepsAPaymentMethod_AndTheAccountsInvoiceIsChargedToIt(string viewportName)
    {
        // Arrange: an account whose billing admin signs in.
        if (_site.Host is null)
        {
            Assert.Skip("The journey seeds its account in the hosted site.");
        }

        await using var page = await _site.OpenAsync(Viewport.Named(viewportName), signedIn: false);
        await SetUpAsync();

        var (accountId, accountName, adminName) = await CreateAccountAsync();
        await page.SignInAsync(adminName, TestSiteLogin.Password);

        // Act 1: the account menu leads to the account's payment methods, which has none yet.
        await page.GotoAsync("account");
        // The account menu is on the page twice: beside the page, and in the menu a phone opens.
        var links = page.Page.Locator($"a[href*='/{accountId}/payment-methods']").Filter(new LocatorFilterOptions { HasText = "Account payment methods" });
        Assert.True(await links.CountAsync() > 0, "The account menu has no payment methods page for the account.");

        var path = await links.First.GetAttributeAsync("href");
        var response = await page.GotoAsync(path.TrimStart('/'));

        Assert.True(response?.Ok, $"{path} answered {response?.Status}.");
        await Expect(page.Page.GetByRole(AriaRole.Heading, new PageGetByRoleOptions { Name = $"Payment methods for {accountName}" })).ToBeVisibleAsync();
        Assert.Equal(0, await page.Page.Locator("[data-payment-method]").CountAsync());
        await CheckAsync(page, "account-payment-methods-empty");

        // Act 2: the admin adds a payment method through the test provider.
        await page.Page.Locator("[data-add-payment-method] button[type='submit']").First.ClickAsync();
        await page.Page.WaitForLoadStateAsync(LoadState.NetworkIdle);

        var method = page.Page.Locator("[data-payment-method]");
        await Expect(method).ToHaveCountAsync(1);
        await Expect(method).ToContainTextAsync("4242");
        await Expect(method).ToContainTextAsync("Default");
        await CheckAsync(page, "account-payment-methods-added");

        // Act 3: an invoice billed to the account, charged automatically, is issued.
        var invoiceNumber = await IssueInvoiceAsync(accountId, accountName);

        // Assert: the invoice is paid, and the payment method shows it was charged.
        response = await page.GotoAsync("my-invoices");
        Assert.True(response?.Ok, $"The invoices page answered {response?.Status}.");

        var row = page.Page.Locator("tr").Filter(new LocatorFilterOptions { HasText = invoiceNumber });
        await Expect(row).ToContainTextAsync("Paid");
        await CheckAsync(page, "account-invoices-paid");

        // A phone widens its layout to fit a page that overflows, so the page is measured against the screen it was given.
        Assert.InRange(await page.Page.EvaluateAsync<int>("document.documentElement.scrollWidth"), 1, page.Viewport.Width);

        await page.GotoAsync(path.TrimStart('/'));
        await Expect(page.Page.Locator("[data-payment-method]")).ToContainTextAsync("Last charged");
        await CheckAsync(page, "account-payment-methods-charged");

        // Act 4: the admin adds another one, makes it the default, and removes the first.
        var first = await method.GetAttributeAsync("data-payment-method");
        await page.Page.Locator("[data-add-payment-method] button[type='submit']").First.ClickAsync();
        await Expect(method).ToHaveCountAsync(2);
        await CheckAsync(page, "account-payment-methods-two");

        await method.GetByRole(AriaRole.Button, new LocatorGetByRoleOptions { Name = "Make default" }).ClickAsync();
        await Expect(page.Page.Locator($"[data-payment-method='{first}']").GetByRole(AriaRole.Button, new LocatorGetByRoleOptions { Name = "Make default" })).ToBeVisibleAsync();

        await page.Page.Locator($"[data-payment-method='{first}']").GetByRole(AriaRole.Button, new LocatorGetByRoleOptions { Name = "Remove" }).ClickAsync();

        // Assert: the other one is left, as the default.
        await Expect(method).ToHaveCountAsync(1);
        await Expect(page.Page.Locator($"[data-payment-method='{first}']")).ToHaveCountAsync(0);
        await Expect(method).ToContainTextAsync("Default");
    }

    private static ILocatorAssertions Expect(ILocator locator)
        => Assertions.Expect(locator);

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
                ["name"] = "AccountPaymentMethodsJourney",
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

    // An account of this test only, whose admin manages its billing.
    private async Task<(string AccountId, string AccountName, string AdminName)> CreateAccountAsync()
    {
        var suffix = Guid.NewGuid().ToString("N")[..8];
        var adminName = "billing" + suffix;
        var accountName = "Fabrikam " + suffix;

        var accountId = await _site.Host.InTenantAsync(ShellSettings.DefaultShellName, async services =>
        {
            var adminId = await OrchardTestHost.CreateUserAsync(services, adminName);
            var contentManager = services.GetRequiredService<IContentManager>();
            var account = await contentManager.NewAsync("Account");

            account.DisplayText = accountName;
            account.Apply(new AccountMembersPart
            {
                Members =
                [
                    new AccountMember { UserId = adminId, UserName = adminName, Email = adminName + "@example.com", Role = AccountMemberRole.Admin },
                ],
            });

            await contentManager.CreateAsync(account, VersionOptions.Published);

            return account.ContentItemId;
        });

        return (accountId, accountName, adminName);
    }

    // Creates and issues an invoice billed to the account and charged automatically; returns its number.
    private async Task<string> IssueInvoiceAsync(string accountId, string accountName)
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
                Party = new PartyRef(PartyKinds.Account, accountId),
                Contact = new ContactInfo { Name = accountName, Email = "ap@example.com" },
            };
            invoice.Lines.Add(new DocumentLine { Id = "line-1", Name = "Consulting", Quantity = 2m, UnitPrice = 50m });

            var validation = await manager.ValidateAsync(invoice, cancellationToken);
            Assert.True(validation.Succeeded, string.Join(" ", validation.Errors.Select(error => error.ErrorMessage)));

            await manager.CreateAsync(invoice, cancellationToken);

            return invoice.ItemId;
        });

        return await _site.Host.InTenantAsync(ShellSettings.DefaultShellName, async services =>
        {
            var issued = await services.GetRequiredService<IInvoiceCommandService>().IssueAsync(draftId, cancellationToken);
            Assert.True(issued.Succeeded, string.Join(" ", issued.Errors));

            return issued.Invoice.Number;
        });
    }
}

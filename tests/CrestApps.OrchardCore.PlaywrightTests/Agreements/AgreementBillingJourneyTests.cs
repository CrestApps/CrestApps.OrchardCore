using CrestApps.OrchardCore.Accounts;
using CrestApps.OrchardCore.Accounts.Models;
using CrestApps.OrchardCore.Agreements;
using CrestApps.OrchardCore.Agreements.Invoicing;
using CrestApps.OrchardCore.Agreements.Models;
using CrestApps.OrchardCore.Agreements.Services;
using CrestApps.OrchardCore.Checkout;
using CrestApps.OrchardCore.PlaywrightTests.Infrastructure;
using CrestApps.OrchardCore.Testing;
using CrestApps.OrchardCore.Testing.Playwright;
using CrestApps.OrchardCore.Users;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Playwright;
using OrchardCore.ContentManagement;
using OrchardCore.Environment.Shell;

namespace CrestApps.OrchardCore.PlaywrightTests.Agreements;

/// <summary>
/// The billing of an agreement: an administrator looks at the billing settings, sets an agreement to be charged
/// automatically and bills it, is told that its account has no payment method, and once the account's billing admin adds
/// one, the open invoice is charged.
/// </summary>
public sealed class AgreementBillingJourneyTests
{
    // The time zone of the hosted site.
    private const string TimeZoneId = "America/Los_Angeles";

    private static readonly string[] _features =
    [
        UsersConstants.Feature.Account,
        AccountsConstants.MembersFeature,
        CheckoutConstants.Features.TestProvider,
        AgreementInvoicingConstants.Features.Area,
    ];

    private readonly SiteFixture _site;

    public AgreementBillingJourneyTests(SiteFixture site)
    {
        _site = site;
    }

    public static TheoryData<string> Viewports => [.. Viewport.All.Select(viewport => viewport.Name)];

    [Theory]
    [MemberData(nameof(Viewports))]
    public async Task AnAgreementChargedAutomatically_AsksForAPaymentMethod_AndIsChargedOnceThereIsOne(string viewportName)
    {
        // Arrange
        var viewport = Viewport.Named(viewportName);
        await using var admin = await _site.OpenAsync(viewport);

        if (_site.Host is null)
        {
            Assert.Skip("The journey makes its account and agreement on the hosted site.");
        }

        await _site.Host.EnableFeaturesAsync(ShellSettings.DefaultShellName, _features);

        var (accountId, billingAdmin) = await CreateAccountAsync();
        var agreementId = await CreateAgreementAsync(accountId);

        // Act 1: the settings.
        var settingsPath = $"Admin/Settings/{AgreementInvoicingConstants.SettingsGroupId}";
        await OpenAsync(admin, settingsPath);
        await Assertions.Expect(admin.Page.GetByLabel("New agreements are collected")).ToBeVisibleAsync();
        await Assertions.Expect(admin.Page.GetByLabel("Credit unused days")).ToBeCheckedAsync();
        await CheckAsync(admin, settingsPath, "agreement-billing-settings");

        // Act 2: the agreement is charged automatically from now on.
        var editPath = $"Admin/agreements/edit/{agreementId}";
        await OpenAsync(admin, editPath);
        await admin.Page.Locator("select[name='AgreementBilling.CollectionMode']").SelectOptionAsync("AutoPay");
        await admin.Page.Locator(".action-bar-bottom button[type='submit']").ClickAsync();
        await admin.Page.WaitForLoadStateAsync(LoadState.NetworkIdle);

        await OpenAsync(admin, editPath);
        await Assertions.Expect(admin.Page.Locator("select[name='AgreementBilling.CollectionMode']")).ToHaveValueAsync("AutoPay");

        // Act 3: it is billed. The save may already have made the invoice, and billing again makes no other.
        await BillNowAsync(admin);
        await OpenAsync(admin, editPath);

        // Assert: the invoice waits, and the page says what is missing.
        var invoices = admin.Page.Locator("[data-agreement-invoice]");
        await Assertions.Expect(invoices).ToHaveCountAsync(1);
        await Assertions.Expect(invoices).ToContainTextAsync("Unpaid");
        await Assertions.Expect(admin.Page.Locator("[data-agreement-next-invoice]")).Not.ToHaveTextAsync("None planned");

        var missing = admin.Page.Locator("[data-agreement-payment-missing]");
        await Assertions.Expect(missing).ToBeVisibleAsync();
        var link = await missing.GetByRole(AriaRole.Link, new() { Name = "Account payment methods" }).GetAttributeAsync("href");
        await missing.ScrollIntoViewIfNeededAsync();
        await CheckAsync(admin, "Admin/agreements/edit", "agreement-billing-payment-missing");

        // Act 4: the account's billing admin follows the link and adds a payment method.
        await using var member = await _site.OpenAsync(viewport, signedIn: false);
        await member.SignInAsync(billingAdmin, TestSiteLogin.Password);
        await OpenAsync(member, new Uri(link).PathAndQuery.TrimStart('/'));
        await member.Page.Locator("[data-add-payment-method] button[type='submit']").First.ClickAsync();
        await Assertions.Expect(member.Page.Locator("[data-payment-method]")).ToHaveCountAsync(1);

        // Act 5: the agreement is billed again.
        await OpenAsync(admin, editPath);
        await Assertions.Expect(missing).ToHaveCountAsync(0);
        await BillNowAsync(admin);
        await OpenAsync(admin, editPath);

        // Assert: the same invoice, paid.
        await Assertions.Expect(invoices).ToHaveCountAsync(1);
        await Assertions.Expect(invoices.Locator(".badge")).ToHaveTextAsync("Paid");
        await invoices.ScrollIntoViewIfNeededAsync();
        await CheckAsync(admin, "Admin/agreements/edit", "agreement-billing-paid");

        // Act 6: the member finds the invoice among the account's own.
        await OpenAsync(member, "my-invoices");
        await Assertions.Expect(member.Page.Locator("tr").Filter(new() { HasText = "Paid" })).ToHaveCountAsync(1);
    }

    private static async Task BillNowAsync(SitePage page)
    {
        var button = page.Page.Locator("[data-agreement-billing] a[data-title='Bill now']");
        await button.ScrollIntoViewIfNeededAsync();
        await button.ClickAsync();
        await page.Page.Locator(".modal.show").GetByRole(AriaRole.Button, new() { Name = "Bill now", Exact = true }).ClickAsync();
        await Assertions.Expect(page.Page.Locator(".modal.show")).ToHaveCountAsync(0);
        await page.Page.WaitForLoadStateAsync(LoadState.NetworkIdle);
    }

    private static async Task OpenAsync(SitePage page, string path)
    {
        var response = await page.GotoAsync(path);
        Assert.True(response?.Ok, $"{path} answered {response?.Status}.");
    }

    private static async Task CheckAsync(SitePage page, string name, string screenshot)
    {
        var accessibility = await page.CheckAccessibilityAsync();
        var ux = await page.CheckUxAsync();
        await page.ScreenshotAsync(screenshot);

        PageAssert.NoFindings(name, page, accessibility, ux);
    }

    // An account of this test only, whose admin manages its billing.
    private async Task<(string AccountId, string BillingAdmin)> CreateAccountAsync()
    {
        var suffix = Guid.NewGuid().ToString("N")[..8];
        var userName = "billing" + suffix;
        var userId = await _site.Host.InTenantAsync(ShellSettings.DefaultShellName, services => OrchardTestHost.CreateUserAsync(services, userName));

        var accountId = await _site.Host.InTenantAsync(ShellSettings.DefaultShellName, async services =>
        {
            var contentManager = services.GetRequiredService<IContentManager>();
            var account = await contentManager.NewAsync(AccountsConstants.ContentTypes.Account);

            account.DisplayText = "Fabrikam " + suffix;
            account.Apply(new AccountMembersPart
            {
                Members = [new AccountMember { UserId = userId, UserName = userName, Email = userName + "@example.com", Role = AccountMemberRole.Admin }],
            });

            await contentManager.CreateAsync(account, VersionOptions.Published);

            return account.ContentItemId;
        });

        return (accountId, userName);
    }

    // An agreement in force since the first of this month, with a monthly line.
    private Task<string> CreateAgreementAsync(string accountId)
        => _site.Host.InTenantAsync(ShellSettings.DefaultShellName, async services =>
        {
            var manager = services.GetRequiredService<IAgreementManager>();
            var agreement = await manager.NewAsync(cancellationToken: TestContext.Current.CancellationToken);
            // The agreement's own day: on the evening before a new month UTC is already in the next one, and the agreement
            // would not have started.
            var today = TimeZoneInfo.ConvertTimeFromUtc(DateTime.UtcNow, TimeZoneInfo.FindSystemTimeZoneById(TimeZoneId));

            agreement.Name = "Managed services";
            agreement.AccountId = accountId;
            agreement.Currency = "USD";
            agreement.TimeZoneId = TimeZoneId;
            agreement.Status = AgreementStatus.Active;
            agreement.StartDate = new DateOnly(today.Year, today.Month, 1);
            agreement.Additions = [new AgreementAddition { Id = "support", Description = "Support", Quantity = 1, UnitPrice = 300m, ProRata = AdditionProRata.Daily }];

            var validation = await manager.ValidateAsync(agreement, TestContext.Current.CancellationToken);
            Assert.True(validation.Succeeded, string.Join(" ", validation.Errors.Select(error => error.ErrorMessage)));
            await manager.CreateAsync(agreement, TestContext.Current.CancellationToken);

            return agreement.ItemId;
        });
}

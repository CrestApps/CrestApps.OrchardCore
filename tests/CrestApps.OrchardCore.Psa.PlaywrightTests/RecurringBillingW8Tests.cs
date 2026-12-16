using CrestApps.Core;
using CrestApps.OrchardCore.Agreements;
using CrestApps.OrchardCore.Agreements.Billing;
using CrestApps.OrchardCore.Agreements.Models;
using CrestApps.OrchardCore.Agreements.Services;
using CrestApps.OrchardCore.Invoicing.Core.Services;
using CrestApps.OrchardCore.Psa.PlaywrightTests.Infrastructure;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Playwright;
using OrchardCore.ContentManagement;

namespace CrestApps.OrchardCore.Psa.PlaywrightTests;

/// <summary>
/// Workflow W8 in the browser (WP16-T10): recurring agreement → invoice creation → payment tracking. The administrator
/// activates a managed-services agreement with two recurring lines, runs what is due on the recurring plan the agreement
/// made, finds the issued invoice and records the customer's payment against it, which leaves nothing due.
/// </summary>
public sealed class RecurringBillingW8Tests
{
    private readonly PsaSiteFixture _site;

    public RecurringBillingW8Tests(PsaSiteFixture site)
    {
        _site = site;
    }

    [Fact]
    public async Task RecurringAgreement_Invoiced_PaymentRecorded()
    {
        _site.SkipWhenUnavailable();

        if (!_site.IsHosted)
        {
            Assert.Skip("W8 sets up a draft agreement inside the site, so it runs on the site the run hosts, not on " + PsaSiteFixture.SiteUrlVariable + ".");
        }

        // Arrange: an account's draft managed-services agreement, from the first of this month, with two recurring lines.
        var suffix = Guid.NewGuid().ToString("n")[..6];
        var agreementId = await _site.InSiteAsync(async services =>
        {
            var contentManager = services.GetRequiredService<IContentManager>();
            var account = await contentManager.NewAsync("Account");

            account.DisplayText = "W8 Account " + suffix;
            account.Alter<global::OrchardCore.Title.Models.TitlePart>("TitlePart", part => part.Title = account.DisplayText);
            await contentManager.CreateAsync(account, VersionOptions.Published);

            var manager = services.GetRequiredService<IAgreementManager>();
            var today = DateOnly.FromDateTime(services.GetRequiredService<global::OrchardCore.Modules.IClock>().UtcNow);
            var agreement = await manager.NewAsync(cancellationToken: TestContext.Current.CancellationToken);

            agreement.Name = "W8 Managed Services " + suffix;
            agreement.AccountId = account.ContentItemId;
            agreement.Kind = AgreementKinds.RecurringService;
            agreement.Currency = "USD";
            agreement.TimeZoneId = "UTC";
            agreement.StartDate = new DateOnly(today.Year, today.Month, 1);
            agreement.Additions =
            [
                new AgreementAddition { Id = "ws", Description = "Workstations", Quantity = 10, UnitPrice = 75m },
                new AgreementAddition { Id = "srv", Description = "Servers", Quantity = 2, UnitPrice = 225m },
            ];
            await manager.CreateAsync(agreement, TestContext.Current.CancellationToken);

            return agreement.ItemId;
        });

        await using var context = await _site.Browser.NewContextAsync(new BrowserNewContextOptions { BaseURL = _site.SiteUrl.ToString() });
        var page = await context.NewPageAsync();
        await SignInAsync(page);

        // Act 1: activate the agreement from its editor; the bridge makes its recurring plan.
        await page.GotoAsync($"Admin/agreements/edit/{agreementId}");
        await page.Locator("a[href*='move=Activate']").ClickAsync();
        await ConfirmAsync(page);

        var planId = await _site.InSiteAsync(async services =>
        {
            var agreement = await services.GetRequiredService<IAgreementManager>().FindByIdAsync(agreementId, TestContext.Current.CancellationToken);

            Assert.True(agreement.Status == AgreementStatus.Active, $"The agreement is {agreement.Status}: {await page.Locator("body").InnerTextAsync()}");

            return agreement.TryGet<AgreementBillingState>(out var state) ? state.RecurringPlans.Values.FirstOrDefault() : null;
        });

        Assert.False(string.IsNullOrEmpty(planId), "Activating the agreement made no recurring plan.");

        // Act 2: run what is due on the plan: this month's invoice is made and issued.
        await page.GotoAsync($"Admin/recurring-invoices/Detail/{planId}");
        await page.Locator("button:has-text('Run What Is Due Now')").ClickAsync();
        await page.WaitForLoadStateAsync(LoadState.NetworkIdle);
        var ran = await page.Locator("body").InnerTextAsync();

        var invoice = await _site.InSiteAsync(async services => (await services.GetRequiredService<IInvoiceStore>().GetAllAsync(TestContext.Current.CancellationToken))
            .SingleOrDefault(item => item.SourceType == global::CrestApps.OrchardCore.Invoicing.InvoicingConstants.RecurringPlanReferenceType && item.SourceId?.StartsWith(planId + ":", StringComparison.Ordinal) == true));

        Assert.True(invoice is not null, $"Running the plan made no invoice: {ran}");
        Assert.Equal(1200m, invoice.Totals.Total);
        Assert.False(string.IsNullOrEmpty(invoice.TransactionId), "The invoice was not issued.");

        // Act 3: the invoice is in the list, and the customer's payment is recorded on what it posted.
        await page.GotoAsync("Admin/invoices");
        var list = await page.Locator("body").InnerTextAsync();
        await page.GotoAsync($"Admin/transactions/Detail/{invoice.TransactionId}");
        await page.Locator("#PaymentMethod").FillAsync("Bank transfer");
        await page.Locator("#Reference").FillAsync("W8-" + suffix);
        await page.Locator("form:has(#PaymentMethod) button[type='submit']").ClickAsync();
        await ConfirmAsync(page);
        var paidPage = await page.Locator("body").InnerTextAsync();

        // Assert: nothing is due.
        var paid = await _site.InSiteAsync(services => services.GetRequiredService<IInvoiceStore>().FindByIdAsync(invoice.ItemId, TestContext.Current.CancellationToken).AsTask());

        Assert.Contains(invoice.Number, list, StringComparison.Ordinal);
        Assert.True(paid.AmountDue == 0m, $"{paid.AmountDue} is still due after the payment: {paidPage}");
    }

    // The admin's confirmation dialog of a control that posts.
    private static async Task ConfirmAsync(IPage page)
    {
        var confirm = page.Locator(".modal.show .modal-footer button.btn-primary, .modal.show .modal-footer button.btn-danger, .modal.show .modal-footer button.btn-success, .modal.show #modalOkButton").First;

        await confirm.WaitForAsync(new LocatorWaitForOptions { Timeout = 10_000 });
        await confirm.ClickAsync();
        await page.WaitForLoadStateAsync(LoadState.NetworkIdle);
    }

    private async Task SignInAsync(IPage page)
    {
        await page.GotoAsync("Login");
        await page.Locator("input[name='LoginForm.UserName']").FillAsync(_site.UserName);
        await page.Locator("input[name='LoginForm.Password']").FillAsync(_site.Password);
        await page.Locator("form:has(input[name='LoginForm.UserName']) button[type='submit']").First.ClickAsync();
        await page.WaitForURLAsync(url => !url.Contains("/Login", StringComparison.OrdinalIgnoreCase));
    }
}

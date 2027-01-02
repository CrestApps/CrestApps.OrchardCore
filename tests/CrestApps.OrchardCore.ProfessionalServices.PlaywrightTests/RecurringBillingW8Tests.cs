using CrestApps.OrchardCore.Agreements;
using CrestApps.OrchardCore.Agreements.Invoicing.Services;
using CrestApps.OrchardCore.Agreements.Models;
using CrestApps.OrchardCore.Agreements.Services;
using CrestApps.OrchardCore.Invoicing.Core.Services;
using CrestApps.OrchardCore.Invoicing.Models;
using CrestApps.OrchardCore.ProfessionalServices.PlaywrightTests.Infrastructure;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Playwright;
using OrchardCore.ContentManagement;

namespace CrestApps.OrchardCore.ProfessionalServices.PlaywrightTests;

/// <summary>
/// From a recurring agreement to a paid invoice in the browser: the administrator activates a managed-services agreement
/// with two recurring lines and bills it, finds the one issued invoice and records the customer's payment against it,
/// which leaves nothing due.
/// </summary>
public sealed class RecurringBillingW8Tests
{
    private readonly ProfessionalServicesSiteFixture _site;

    public RecurringBillingW8Tests(ProfessionalServicesSiteFixture site)
    {
        _site = site;
    }

    [Fact]
    public async Task RecurringAgreement_Invoiced_PaymentRecorded()
    {
        _site.SkipWhenUnavailable();

        if (!_site.IsHosted)
        {
            Assert.Skip("This test sets up a draft agreement inside the site, so it runs on the site the run hosts, not on " + ProfessionalServicesSiteFixture.SiteUrlVariable + ".");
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
            var today = DateOnly.FromDateTime((await services.GetRequiredService<global::OrchardCore.Modules.ILocalClock>().GetLocalNowAsync()).DateTime);
            var agreement = await manager.NewAsync(cancellationToken: TestContext.Current.CancellationToken);

            agreement.Name = "W8 Managed Services " + suffix;
            agreement.AccountId = account.ContentItemId;
            agreement.Kind = AgreementKinds.RecurringService;
            agreement.Currency = "USD";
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

        // Act 1: activate the agreement from its editor.
        await page.GotoAsync($"Admin/agreements/edit/{agreementId}");
        await page.Locator("a[href*='move=Activate']").ClickAsync();
        await ConfirmAsync(page);

        var status = await _site.InSiteAsync(async services => (await services.GetRequiredService<IAgreementManager>().FindByIdAsync(agreementId, TestContext.Current.CancellationToken)).Status);
        Assert.True(status == AgreementStatus.Active, $"The agreement is {status}: {await page.Locator("body").InnerTextAsync()}");

        // Act 2: bill it from its editor. Activating it may have made the invoice already, and billing again makes no other.
        for (var run = 0; run < 2; run++)
        {
            await page.GotoAsync($"Admin/agreements/edit/{agreementId}");
            await page.Locator("[data-agreement-billing] a[data-title='Bill now']").ClickAsync();
            await ConfirmAsync(page);
        }

        await page.GotoAsync($"Admin/agreements/edit/{agreementId}");
        var listed = await page.Locator("[data-agreement-invoice]").CountAsync();
        var billed = await page.Locator("[data-agreement-billing]").InnerTextAsync();
        var invoices = await _site.InSiteAsync(async services =>
        {
            var record = await services.GetRequiredService<IAgreementBillingService>().FindAsync(agreementId, TestContext.Current.CancellationToken);
            var store = services.GetRequiredService<IInvoiceStore>();
            var found = new List<Invoice>();

            foreach (var item in record?.Invoices ?? [])
            {
                found.Add(await store.FindByIdAsync(item.InvoiceId, TestContext.Current.CancellationToken));
            }

            return found;
        });

        Assert.True(invoices.Count == 1, $"Billing the agreement made {invoices.Count} invoices: {billed}");
        var invoice = invoices[0];
        Assert.Equal(1, listed);
        Assert.Equal(1200m, invoice.Totals.Total);
        Assert.Equal(2, invoice.Lines.Count);
        Assert.False(string.IsNullOrEmpty(invoice.TransactionId), "The invoice was not issued.");

        // Act 2: the invoice is in the list, and the customer's payment is recorded on what it posted.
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
        await Assertions.Expect(page.Locator(".modal.show")).ToHaveCountAsync(0);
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

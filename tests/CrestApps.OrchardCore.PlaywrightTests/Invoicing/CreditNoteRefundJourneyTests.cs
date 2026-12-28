using CrestApps.OrchardCore.Addresses.Models;
using CrestApps.OrchardCore.Checkout;
using CrestApps.OrchardCore.Checkout.Models;
using CrestApps.OrchardCore.Checkout.Services;
using CrestApps.OrchardCore.Invoicing;
using CrestApps.OrchardCore.Invoicing.Core.Services;
using CrestApps.OrchardCore.Invoicing.Models;
using CrestApps.OrchardCore.Invoicing.Services;
using CrestApps.OrchardCore.PlaywrightTests.Infrastructure;
using CrestApps.OrchardCore.Testing.Playwright;
using CrestApps.OrchardCore.Transactions;
using CrestApps.OrchardCore.Transactions.Models;
using CrestApps.OrchardCore.Transactions.Services;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Playwright;
using OrchardCore.Environment.Shell;

namespace CrestApps.OrchardCore.PlaywrightTests.Invoicing;

/// <summary>
/// A credit note of 50 whose refund stopped after 30 went back: its page says so and offers no delete, its editor keeps it
/// a refund, and issuing it again refunds only the other 20.
/// </summary>
public sealed class CreditNoteRefundJourneyTests
{
    private static readonly string[] _features =
    [
        CheckoutConstants.Features.TestProvider,
        InvoicingConstants.Features.Area,
    ];

    private readonly SiteFixture _site;

    public CreditNoteRefundJourneyTests(SiteFixture site)
    {
        _site = site;
    }

    public static TheoryData<string> Viewports => [.. Viewport.All.Select(viewport => viewport.Name)];

    [Theory]
    [MemberData(nameof(Viewports))]
    public async Task ACreditNoteWhoseRefundStopped_ShowsWhatWentBack_AndRefundsOnlyTheRest(string viewportName)
    {
        // Arrange
        if (_site.Host is null)
        {
            Assert.Skip("The journey seeds its credit note in the hosted site.");
        }

        await using var store = await _site.OpenAsync(Viewport.Named(viewportName));

        await _site.Host.EnableFeaturesAsync(ShellSettings.DefaultShellName, _features);

        var invoice = await IssuePaidInvoiceAsync();
        var creditNoteId = await StopRefundAsync(invoice);
        var body = store.Page.Locator("body");

        // Assert 1: the draft says what went back and what is left, and can't be deleted.
        await OpenAsync(store, $"Admin/credit-notes/Detail/{creditNoteId}");
        await Expect(body).ToContainTextAsync("The refund of this credit note stopped part way.");
        await Expect(Value(store, "Already refunded")).ToHaveTextAsync("$30.00");
        await Expect(Value(store, "Still to refund")).ToHaveTextAsync("$20.00");
        await Expect(store.Page.GetByRole(AriaRole.Button, new PageGetByRoleOptions { Name = "Delete draft" })).ToHaveCountAsync(0);
        await CheckAsync(store, "credit-note-refund-stopped");

        // Assert 2: its editor offers no other way to give the credit.
        await store.Page.GetByRole(AriaRole.Link, new PageGetByRoleOptions { Name = "Edit draft" }).ClickAsync();
        await Expect(store.Page.Locator("select[name='Disposition'] option")).ToHaveTextAsync(["Refund what was paid"]);
        await CheckAsync(store, "credit-note-refund-stopped-edit");

        // Act: it is issued again, after the confirmation says what is refunded now.
        await OpenAsync(store, $"Admin/credit-notes/Detail/{creditNoteId}");
        await store.Page.GetByRole(AriaRole.Button, new PageGetByRoleOptions { Name = "Issue", Exact = true }).ClickAsync();

        var dialog = store.Page.Locator(".modal.show");
        await Expect(dialog).ToContainTextAsync("$30.00 was already refunded, so $20.00 is refunded now.");
        await dialog.GetByRole(AriaRole.Button, new LocatorGetByRoleOptions { Name = "Issue", Exact = true }).ClickAsync();

        // Assert 3: 50 went back in all, not 80.
        await Expect(body).ToContainTextAsync("20.00 USD refunded.");
        await Expect(Value(store, "Still to refund")).ToHaveCountAsync(0);
        await CheckAsync(store, "credit-note-refund-finished");

        var transaction = await _site.Host.InTenantAsync(ShellSettings.DefaultShellName, services => services.GetRequiredService<ITransactionStore>()
            .FindByIdAsync(invoice.TransactionId, TestContext.Current.CancellationToken).AsTask());

        Assert.Equal(50m, transaction.AmountRefunded);
    }

    private static ILocatorAssertions Expect(ILocator locator)
        => Assertions.Expect(locator);

    // The value a details list shows after a label.
    private static ILocator Value(SitePage page, string label)
        => page.Page.Locator($"dt:text-is('{label}') + dd");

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

        PageAssert.NoFindings(name, page, accessibility, ux);
    }

    // An invoice of 100 paid through the test provider.
    private async Task<Invoice> IssuePaidInvoiceAsync()
    {
        var cancellationToken = TestContext.Current.CancellationToken;

        var draftId = await _site.Host.InTenantAsync(ShellSettings.DefaultShellName, async services =>
        {
            var manager = services.GetRequiredService<IInvoiceManager>();
            var invoice = await manager.NewAsync(cancellationToken: cancellationToken);

            invoice.Currency = "USD";
            invoice.BillTo = new DocumentParty { Contact = new ContactInfo { Name = "Alex Buyer", Email = "alex@example.com" } };
            invoice.Lines.Add(new DocumentLine { Id = "line-1", Name = "Consulting", Quantity = 1m, UnitPrice = 100m });

            await manager.CreateAsync(invoice, cancellationToken);

            return invoice.ItemId;
        });

        var issuedInvoice = await _site.Host.InTenantAsync(ShellSettings.DefaultShellName, async services =>
        {
            var issued = await services.GetRequiredService<IInvoiceCommandService>().IssueAsync(draftId, cancellationToken);
            Assert.True(issued.Succeeded, string.Join(" ", issued.Errors));

            return issued.Invoice;
        });

        await _site.Host.InTenantAsync(ShellSettings.DefaultShellName, async services =>
        {
            var sessions = services.GetRequiredService<ICheckoutSessionStore>();
            var session = await sessions.NewAsync(TransactionsConstants.ReferenceTypes.Transaction, issuedInvoice.TransactionId, configure: value =>
            {
                value.Currency = "USD";
                value.Status = CheckoutSessionStatus.Completed;
            }, cancellationToken: cancellationToken);

            await sessions.SaveAsync(session, cancellationToken);
            await services.GetRequiredService<IPaymentAttemptStore>().CreateAsync(new PaymentAttempt
            {
                ReferenceType = TransactionsConstants.ReferenceTypes.Transaction,
                ReferenceId = issuedInvoice.TransactionId,
                SessionId = session.SessionId,
                State = PaymentAttemptState.Succeeded,
                TransactionId = "test_pay_" + issuedInvoice.TransactionId,
                ProviderKey = "test",
                ConfirmedAmount = 100m,
                Currency = "USD",
                CreatedUtc = DateTime.UtcNow,
            }, cancellationToken);

            var paid = await services.GetRequiredService<ITransactionCommandService>()
                .RecordPaymentAsync(issuedInvoice.TransactionId, new TransactionPaymentRequest { Amount = 100m }, cancellationToken);
            Assert.True(paid.Succeeded, string.Join(" ", paid.Errors));

            return true;
        });

        return issuedInvoice;
    }

    // Drafts a credit note of 50 and leaves it as a refund that stopped after 30 does: the test provider declines none.
    private async Task<string> StopRefundAsync(Invoice invoice)
    {
        var cancellationToken = TestContext.Current.CancellationToken;

        await _site.Host.InTenantAsync(ShellSettings.DefaultShellName, async services =>
        {
            var refunded = await services.GetRequiredService<ITransactionCommandService>().RefundAsync(invoice.TransactionId, 30m, "Half the work was not done", cancellationToken);
            Assert.True(refunded.Succeeded, string.Join(" ", refunded.Errors));

            return true;
        });

        return await _site.Host.InTenantAsync(ShellSettings.DefaultShellName, async services =>
        {
            var drafted = await services.GetRequiredService<ICreditNoteCommandService>().CreateDraftAsync(
                invoice.ItemId,
                new Dictionary<string, decimal> { ["line-1"] = 50m },
                "Half the work was not done",
                cancellationToken: cancellationToken);
            Assert.True(drafted.Succeeded, string.Join(" ", drafted.Errors));

            drafted.CreditNote.Disposition = CreditNoteDisposition.Refund;
            drafted.CreditNote.AmountRefunded = 30m;
            await services.GetRequiredService<ICreditNoteStore>().UpdateAsync(drafted.CreditNote, cancellationToken);

            return drafted.CreditNote.ItemId;
        });
    }
}

using System.Text.Json;
using CrestApps.OrchardCore.Checkout.Models;
using CrestApps.OrchardCore.Checkout.Services;
using CrestApps.OrchardCore.Invoicing.AI;
using CrestApps.OrchardCore.Invoicing.Core.Services;
using CrestApps.OrchardCore.Invoicing.Models;
using CrestApps.OrchardCore.Invoicing.Services;
using CrestApps.OrchardCore.Tests.Checkout;
using CrestApps.OrchardCore.Tests.Invoicing.AI;
using CrestApps.OrchardCore.Transactions;
using CrestApps.OrchardCore.Transactions.Models;
using CrestApps.OrchardCore.Transactions.Services;
using Microsoft.Extensions.DependencyInjection;
using Moq;
using ISession = YesSql.ISession;

namespace CrestApps.OrchardCore.Tests.Invoicing;

/// <summary>
/// A credit note that refunds an invoice paid with two cards, 70 on the older and 30 on the newer: what went back before a
/// card declined is kept on the draft, so issuing it again refunds only the rest.
/// </summary>
public sealed class CreditNoteRefundTests
{
    private readonly InMemoryPaymentRefundStore _refunds = new();
    private readonly InMemoryPaymentAttemptStore _attempts = new();
    private readonly List<(string TransactionId, decimal Amount)> _given = [];
    private string _declines;
    private Func<IServiceProvider, Task> _whileRefunding;

    [Fact]
    public async Task ARefundThatStops_KeepsWhatWentBack_AndIssuingAgainRefundsOnlyTheRest()
    {
        // Arrange: the newer card gives back its 30, and the older one declines the other 20.
        await using var harness = await CreateHarnessAsync();
        var invoice = await PaidInvoiceAsync(harness);
        var draft = await DraftAsync(harness, invoice, 50m);
        _declines = "pi_old";

        // Act
        var stopped = await IssueAsync(harness, draft);
        var kept = await FindAsync(harness, draft.ItemId);

        _declines = null;

        var issued = await IssueAsync(harness, draft);
        var repeated = await IssueAsync(harness, draft);

        // Assert
        Assert.False(stopped.Succeeded);
        Assert.Contains(stopped.Errors, error => error.StartsWith("30.00 USD went back before the refund stopped", StringComparison.Ordinal) && error.EndsWith("refund the other 20.00 USD.", StringComparison.Ordinal));
        Assert.Equal((CreditNoteStatus.Draft, 30m, true), (kept.Status, kept.AmountRefunded, string.IsNullOrEmpty(kept.Number)));
        Assert.Contains(kept.History, entry => entry.Kind == DocumentEventKinds.Refunded && entry.Amount == 30m);
        Assert.False(CreditNoteLifecycle.CanDelete(kept));

        Assert.True(issued.Succeeded, string.Join(" ", issued.Errors));
        Assert.True(repeated.AlreadyDone);
        Assert.Equal([("pi_new", 30m), ("pi_old", 20m)], _given);

        // The refund that stopped took no number.
        var stored = await FindAsync(harness, draft.ItemId);
        Assert.Equal((CreditNoteStatus.Issued, 50m, "CN-1001"), (stored.Status, stored.AmountRefunded, stored.Number));

        var credited = await harness.FindInvoiceAsync(invoice.ItemId);
        Assert.Equal((50m, 50m), (credited.AmountPaid, credited.AmountCredited));
        Assert.Equal(1, await harness.CountInvoiceDocumentsAsync(invoice.ItemId));
    }

    [Fact]
    public async Task ARefundThatGaveNothingBack_LeavesTheDraftAsItWas()
    {
        // Arrange
        await using var harness = await CreateHarnessAsync();
        var draft = await DraftAsync(harness, await PaidInvoiceAsync(harness), 50m);
        _declines = "pi_new";

        // Act
        var stopped = await IssueAsync(harness, draft);

        // Assert
        Assert.Equal("A refund of 30.00 USD failed: Card declined.", Assert.Single(stopped.Errors));

        var kept = await FindAsync(harness, draft.ItemId);
        Assert.Equal((CreditNoteStatus.Draft, 0m, true), (kept.Status, kept.AmountRefunded, string.IsNullOrEmpty(kept.Number)));
        Assert.True(CreditNoteLifecycle.CanDelete(kept));
        Assert.Empty(_given);
    }

    [Fact]
    public async Task WhenTheRestCantBeRefunded_TheDraftIsIssuedForWhatWentBack_ButForNothingElse()
    {
        // Arrange
        await using var harness = await CreateHarnessAsync();
        var draft = await DraftAsync(harness, await PaidInvoiceAsync(harness), 50m);
        _declines = "pi_old";
        await IssueAsync(harness, draft);

        // Act
        await ChangeAsync(harness, draft, creditNote => creditNote.Disposition = CreditNoteDisposition.CustomerCredit);
        var otherWay = await IssueAsync(harness, draft);
        await ChangeAsync(harness, draft, creditNote => (creditNote.Disposition, creditNote.Lines[0].UnitPrice) = (CreditNoteDisposition.Refund, 20m));
        var tooLittle = await IssueAsync(harness, draft);
        await ChangeAsync(harness, draft, creditNote => creditNote.Lines[0].UnitPrice = 30m);
        var issued = await IssueAsync(harness, draft);

        // Assert
        Assert.Equal("30.00 USD of this credit note was already refunded, so the rest can only be refunded too.", Assert.Single(otherWay.Errors));
        Assert.Equal("30.00 USD was already refunded for this credit note, so it can't be issued for less.", Assert.Single(tooLittle.Errors));
        Assert.True(issued.Succeeded, string.Join(" ", issued.Errors));
        Assert.Equal((30m, 30m), (issued.CreditNote.Totals.Total, issued.CreditNote.AmountRefunded));
        Assert.Equal([("pi_new", 30m)], _given);
    }

    [Fact]
    public async Task ADraftChangedWhileItIsRefunded_KeepsWhatWentBack()
    {
        // Arrange: someone raises the draft to 60 while its 50 goes back.
        await using var harness = await CreateHarnessAsync();
        var draft = await DraftAsync(harness, await PaidInvoiceAsync(harness), 50m);
        _whileRefunding = async services =>
        {
            _whileRefunding = null;

            await using var scope = services.CreateAsyncScope();
            var store = scope.ServiceProvider.GetRequiredService<ICreditNoteStore>();
            var other = await store.FindByIdAsync(draft.ItemId, TestContext.Current.CancellationToken);

            other.Lines[0].UnitPrice = 60m;
            await store.UpdateAsync(other, TestContext.Current.CancellationToken);
            await scope.ServiceProvider.GetRequiredService<ISession>().SaveChangesAsync(TestContext.Current.CancellationToken);
        };

        // Act
        var changed = await IssueAsync(harness, draft);
        var issued = await IssueAsync(harness, draft);

        // Assert
        Assert.StartsWith("The credit note was changed while it was being refunded.", Assert.Single(changed.Errors), StringComparison.Ordinal);
        Assert.True(issued.Succeeded, string.Join(" ", issued.Errors));
        Assert.Equal((60m, 60m), (issued.CreditNote.Totals.Total, issued.CreditNote.AmountRefunded));
        Assert.Equal(60m, _given.Sum(refund => refund.Amount));
    }

    [Fact]
    public async Task TheTools_SayWhatWentBack_AndPreviewOnlyTheRest()
    {
        // Arrange
        var context = new InvoicingCreditToolContext();
        await using var harness = await CreateHarnessAsync();
        var invoice = await PaidInvoiceAsync(harness);
        _declines = "pi_old";

        async Task<(string Answer, string Id, string Token)> PreviewAsync()
        {
            var answer = await context.InvokeAsync(harness, new PreviewCreditNoteTool(), new()
            {
                ["invoice"] = invoice.Number,
                ["currency"] = "USD",
                ["disposition"] = "refund",
                ["lines"] = JsonSerializer.SerializeToElement(new[] { new { invoiceLineId = "line-1", amount = 50m } }),
            });

            using var json = JsonDocument.Parse(answer);

            return (answer, json.RootElement.GetProperty("creditNote").GetProperty("id").GetString(), json.RootElement.GetProperty("previewToken").GetString());
        }

        Task<string> IssueWithToolAsync(string id, string token)
            => context.InvokeAsync(harness, new IssueCreditNoteTool(), new()
            {
                ["creditNoteId"] = id,
                ["total"] = 50m,
                ["currency"] = "USD",
                ["disposition"] = "refund",
                ["previewToken"] = token,
            });

        // Act
        var first = await PreviewAsync();
        var stopped = await IssueWithToolAsync(first.Id, first.Token);

        _declines = null;

        var second = await PreviewAsync();
        var issued = await IssueWithToolAsync(second.Id, second.Token);

        // Assert
        using var stoppedJson = JsonDocument.Parse(stopped);
        Assert.Equal(30m, stoppedJson.RootElement.GetProperty("refunded").GetDecimal());
        Assert.Contains("issuing it later refunds only the rest", stopped, StringComparison.Ordinal);
        Assert.Contains("Gives 50.00 USD back", first.Answer, StringComparison.Ordinal);
        Assert.Contains("Gives 20.00 USD back", second.Answer, StringComparison.Ordinal);
        Assert.Contains("30.00 USD of the 50.00 USD was already refunded.", second.Answer, StringComparison.Ordinal);

        using var issuedJson = JsonDocument.Parse(issued);
        Assert.Equal(50m, issuedJson.RootElement.GetProperty("refunded").GetDecimal());
        Assert.Equal([("pi_new", 30m), ("pi_old", 20m)], _given);
    }

    // The checkout's refunds, each saved as it is made and recorded on the transaction in a scope of its own.
    private Task<InvoicingTestHarness> CreateHarnessAsync()
        => InvoicingTestHarness.CreateAsync(realNumbers: true, configureServices: services =>
        {
            services.AddSingleton<IPaymentAttemptStore>(_attempts);
            services.AddSingleton<IPaymentRefundStore>(_refunds);
            services.AddScoped(provider =>
            {
                var checkout = new Mock<ICheckoutRefundService>();

                checkout
                    .Setup(service => service.RequestRefundAsync(It.IsAny<RequestPaymentRefundContext>(), It.IsAny<CancellationToken>()))
                    .Returns((RequestPaymentRefundContext context, CancellationToken _) => RefundAsync(provider, context));

                return checkout.Object;
            });
        });

    private async Task<PaymentRefund> RefundAsync(IServiceProvider services, RequestPaymentRefundContext context)
    {
        await services.GetRequiredService<ISession>().SaveChangesAsync(TestContext.Current.CancellationToken);

        var declined = context.OriginalTransactionId == _declines;
        var refund = new PaymentRefund
        {
            OriginalTransactionId = context.OriginalTransactionId,
            RefundGrossAmount = context.Amount.Value,
            Currency = "USD",
            Status = declined ? RefundStatus.Failed : RefundStatus.Succeeded,
            FailureReason = declined ? "Card declined." : null,
        };

        await _refunds.CreateAsync(refund, TestContext.Current.CancellationToken);

        if (_whileRefunding is not null)
        {
            await _whileRefunding(services);
        }

        if (declined)
        {
            return refund;
        }

        _given.Add((context.OriginalTransactionId, context.Amount.Value));

        await using var scope = services.CreateAsyncScope();
        var transactions = scope.ServiceProvider.GetRequiredService<ITransactionStore>();
        var attempt = (await _attempts.GetAllAsync(TestContext.Current.CancellationToken)).First(entry => entry.TransactionId == context.OriginalTransactionId);
        var transaction = await transactions.FindByIdAsync(attempt.ReferenceId, TestContext.Current.CancellationToken);

        transaction.AmountRefunded += context.Amount.Value;
        await transactions.UpdateAsync(transaction, TestContext.Current.CancellationToken);
        await scope.ServiceProvider.GetRequiredService<ISession>().SaveChangesAsync(TestContext.Current.CancellationToken);

        return refund;
    }

    private async Task<Invoice> PaidInvoiceAsync(InvoicingTestHarness harness)
    {
        var draft = await harness.CreateDraftAsync();
        var issued = await harness.RunAsync(commands => commands.IssueAsync(draft.ItemId, TestContext.Current.CancellationToken));

        Assert.True(issued.Succeeded, string.Join(" ", issued.Errors));

        await harness.OnLedgerAsync(ledger => ledger.RecordPaymentAsync(issued.Invoice.TransactionId, new TransactionPaymentRequest { Amount = 100m }, TestContext.Current.CancellationToken));

        foreach (var (id, amount, minutes) in new[] { ("pi_old", 70m, 0), ("pi_new", 30m, 5) })
        {
            await _attempts.CreateAsync(new PaymentAttempt
            {
                ItemId = "attempt-" + id,
                SessionId = "session-" + id,
                ReferenceType = TransactionsConstants.ReferenceTypes.Transaction,
                ReferenceId = issued.Invoice.TransactionId,
                State = PaymentAttemptState.Succeeded,
                TransactionId = id,
                ProviderKey = "test",
                ConfirmedAmount = amount,
                Currency = "USD",
                CreatedUtc = InvoicingTestHarness.Now.AddMinutes(minutes),
            }, TestContext.Current.CancellationToken);
        }

        return issued.Invoice;
    }

    private static async Task<CreditNote> DraftAsync(InvoicingTestHarness harness, Invoice invoice, decimal amount)
    {
        var drafted = await harness.InScopeAsync(services => services.GetRequiredService<ICreditNoteCommandService>().CreateDraftAsync(
            invoice.ItemId,
            new Dictionary<string, decimal> { ["line-1"] = amount },
            "Half the work was not done",
            cancellationToken: TestContext.Current.CancellationToken));

        Assert.True(drafted.Succeeded, string.Join(" ", drafted.Errors));

        await ChangeAsync(harness, drafted.CreditNote, creditNote => creditNote.Disposition = CreditNoteDisposition.Refund);

        return drafted.CreditNote;
    }

    private static Task<bool> ChangeAsync(InvoicingTestHarness harness, CreditNote draft, Action<CreditNote> change)
        => harness.InScopeAsync(async services =>
        {
            var store = services.GetRequiredService<ICreditNoteStore>();
            var creditNote = await store.FindByIdAsync(draft.ItemId, TestContext.Current.CancellationToken);

            change(creditNote);
            await store.UpdateAsync(creditNote, TestContext.Current.CancellationToken);

            return true;
        });

    private static Task<CreditNoteCommandResult> IssueAsync(InvoicingTestHarness harness, CreditNote draft)
        => harness.InRequestAsync(services => services.GetRequiredService<ICreditNoteCommandService>().IssueAsync(draft.ItemId, TestContext.Current.CancellationToken));

    private static Task<CreditNote> FindAsync(InvoicingTestHarness harness, string id)
        => harness.InScopeAsync(services => services.GetRequiredService<ICreditNoteStore>().FindByIdAsync(id, TestContext.Current.CancellationToken).AsTask());
}

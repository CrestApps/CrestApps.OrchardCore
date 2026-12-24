using CrestApps.OrchardCore.Addresses.Models;
using CrestApps.OrchardCore.Invoicing.Core.Services;
using CrestApps.OrchardCore.Invoicing.Models;
using CrestApps.OrchardCore.Invoicing.Services;
using CrestApps.OrchardCore.Parties.Models;
using CrestApps.OrchardCore.Signatures.Models;
using Microsoft.Extensions.DependencyInjection;

namespace CrestApps.OrchardCore.Tests.Invoicing;

/// <summary>
/// An estimate a client signs: nothing but the signature accepts or invoices it, a module can refuse to send or close it,
/// a signature counts from the day it was made, and the first invoice takes off the prepayments the offer named.
/// </summary>
public sealed class EstimateSignatureTests
{
    private static readonly DateOnly _today = DateOnly.FromDateTime(InvoicingTestHarness.Now);
    private static readonly PartyRef _client = new(PartyKinds.User, "user-1");

    [Fact]
    public async Task OnlyTheSignature_AcceptsOrInvoicesIt()
    {
        // Arrange
        await using var harness = await CreateAsync(new Handler());
        var estimate = await SendAsync(harness);

        // Act
        var typed = await RunAsync(harness, commands => commands.AcceptAsync(estimate.ItemId, new EstimateAcceptanceRequest { Name = "Pat Doe", Today = _today }, TestContext.Current.CancellationToken));
        var invoiced = await RunAsync(harness, commands => commands.ConvertAsync(estimate.ItemId, EstimateConversion.Full, TestContext.Current.CancellationToken));
        var inPart = await RunAsync(harness, commands => commands.InvoiceProgressAsync(estimate.ItemId, new Dictionary<string, decimal> { ["hw"] = 50m }, TestContext.Current.CancellationToken));
        var signed = await SignAsync(harness, estimate, InvoicingTestHarness.Now);
        var again = await SignAsync(harness, estimate, InvoicingTestHarness.Now);

        // Assert
        Assert.False(typed.Succeeded);
        Assert.False(invoiced.Succeeded);
        Assert.False(inPart.Succeeded);
        Assert.True(signed.Succeeded, string.Join(" ", signed.Errors));
        Assert.Equal((EstimateStatus.Invoiced, "hash"), (signed.Estimate.Status, signed.Estimate.AcceptanceEvidence.DocumentSha256));
        Assert.True(again.AlreadyDone);
        Assert.Single(signed.Estimate.InvoiceIds);
    }

    [Fact]
    public async Task ASignatureMadeInTime_CountsAfterTheExpiry_AndALateOneDoesNot()
    {
        // Arrange: it expires today.
        await using var harness = await CreateAsync(new Handler());
        var inTime = await SendAsync(harness, expiry: _today.AddDays(-1));
        var late = await SendAsync(harness, expiry: _today.AddDays(-1));

        // Act: one was signed the day before, but is only recorded now.
        var recorded = await SignAsync(harness, inTime, InvoicingTestHarness.Now.AddDays(-1));
        var refused = await SignAsync(harness, late, InvoicingTestHarness.Now);

        // Assert
        Assert.True(recorded.Succeeded, string.Join(" ", recorded.Errors));
        Assert.False(refused.Succeeded);
    }

    [Fact]
    public async Task AModule_RefusesToSendIt_AndTheDraftStays()
    {
        // Arrange
        await using var harness = await CreateAsync(new Handler { SendingError = "Choose who signs it." });
        var estimate = await EstimateQuoteTests.Kit.CreateAsync(harness, Quote());

        // Act
        var sent = await RunAsync(harness, commands => commands.SendAsync(estimate.ItemId, TestContext.Current.CancellationToken));
        var stored = await FindAsync(harness, estimate.ItemId);

        // Assert
        Assert.Equal(["Choose who signs it."], sent.Errors);
        Assert.Equal((EstimateStatus.Draft, null, null), (stored.Status, stored.Number, stored.SentUtc));
    }

    [Fact]
    public async Task AModule_KeepsASignedOne_FromBeingClosedOrRevised()
    {
        // Arrange
        await using var harness = await CreateAsync(new Handler { ClosingError = "The client signed it." });
        var estimate = await SendAsync(harness, expiry: _today.AddDays(-1));

        // Act
        var declined = await RunAsync(harness, commands => commands.DeclineAsync(estimate.ItemId, null, TestContext.Current.CancellationToken));
        var canceled = await RunAsync(harness, commands => commands.CancelAsync(estimate.ItemId, null, TestContext.Current.CancellationToken));
        var revised = await RunAsync(harness, commands => commands.ReviseAsync(estimate.ItemId, TestContext.Current.CancellationToken));
        await harness.InScopeAsync(services => services.GetRequiredService<IEstimateCommandService>().ExpireDueAsync(_today, TestContext.Current.CancellationToken));
        var stored = await FindAsync(harness, estimate.ItemId);

        // Assert
        Assert.All(new[] { declined, canceled, revised }, result => Assert.Equal(["The client signed it."], result.Errors));
        Assert.Equal((EstimateStatus.Sent, null), (stored.Status, stored.ReplacedById));
    }

    [Fact]
    public async Task TheFirstInvoice_TakesOffThePrepaymentsTheOfferNamed_AndNoOther()
    {
        // Arrange: two paid audits of 80 and 40; the offer names the first one only.
        var handler = new Handler();
        await using var harness = await CreateAsync(handler);
        var audit = await PayPrepaymentAsync(harness, 80m);
        var other = await PayPrepaymentAsync(harness, 40m);
        var available = await harness.InScopeAsync(services => services.GetRequiredService<IInvoicePrepaymentService>().ListAvailableAsync(_client, "usd", TestContext.Current.CancellationToken));
        handler.Credits = [new EstimatePrepaymentCredit { InvoiceId = audit.ItemId, InvoiceNumber = audit.Number, Amount = 80m }];
        var estimate = await SendAsync(harness);

        // Act
        var signed = await SignAsync(harness, estimate, InvoicingTestHarness.Now);
        var invoice = await harness.FindInvoiceAsync(signed.Invoice.ItemId);
        var left = await harness.InScopeAsync(services => services.GetRequiredService<IInvoicePrepaymentService>().ListAvailableAsync(_client, "USD", TestContext.Current.CancellationToken));

        // Assert: 230 less 80.
        Assert.Equal(new[] { audit.ItemId, other.ItemId }.Order(), available.Select(prepayment => prepayment.ItemId).Order());
        Assert.Equal(150m, invoice.Totals.Total);
        Assert.Equal(audit.ItemId, Assert.Single(invoice.Lines, line => line.Kind == DocumentLineKind.Deposit).SourceId);
        Assert.Equal([other.ItemId], left.Select(prepayment => prepayment.ItemId));
    }

    private static Task<InvoicingTestHarness> CreateAsync(Handler handler)
        => InvoicingTestHarness.CreateAsync(configureServices: services => services.AddSingleton<IEstimateLifecycleHandler>(handler));

    private static Estimate Quote()
    {
        var quote = EstimateQuoteTests.Kit.Quote();

        quote.BillTo = new DocumentParty { Party = _client, Contact = new ContactInfo { Name = "Fabrikam Ltd.", Email = "ap@fabrikam.example" } };
        quote.Lines.Single(line => line.Id == "services").EstimateOptions = null;

        return quote;
    }

    private static async Task<Estimate> SendAsync(InvoicingTestHarness harness, DateOnly? expiry = null)
    {
        var estimate = await EstimateQuoteTests.Kit.CreateAsync(harness, Quote());

        if (expiry is not null)
        {
            await harness.InScopeAsync(async services =>
            {
                var store = services.GetRequiredService<IEstimateStore>();
                var stored = await store.FindByIdAsync(estimate.ItemId, TestContext.Current.CancellationToken);

                stored.ExpiryDate = expiry;
                await store.UpdateAsync(stored, TestContext.Current.CancellationToken);

                return true;
            });
        }

        var sent = await RunAsync(harness, commands => commands.SendAsync(estimate.ItemId, TestContext.Current.CancellationToken));

        Assert.True(sent.Succeeded, string.Join(" ", sent.Errors));

        return sent.Estimate;
    }

    private static Task<EstimateCommandResult> SignAsync(InvoicingTestHarness harness, Estimate estimate, DateTime signedUtc)
        => RunAsync(harness, commands => commands.AcceptAsync(estimate.ItemId, new EstimateAcceptanceRequest
        {
            Evidence = new AssentEvidence { SignerName = "Pat Doe", SignedUtc = signedUtc, DocumentSha256 = "hash" },
        }, TestContext.Current.CancellationToken));

    private static async Task<Invoice> PayPrepaymentAsync(InvoicingTestHarness harness, decimal amount)
    {
        var draft = await harness.CreateDraftAsync(invoice =>
        {
            invoice.Kind = InvoiceKind.Prepayment;
            invoice.BillTo = new DocumentParty { Party = _client, Contact = new ContactInfo { Name = "Fabrikam Ltd.", Email = "ap@fabrikam.example" } };
            invoice.Lines = [new DocumentLine { Id = "audit", Name = "Audit", Quantity = 1m, UnitPrice = amount }];
        });
        var issued = await harness.RunAsync(commands => commands.IssueAsync(draft.ItemId, TestContext.Current.CancellationToken));

        Assert.True(issued.Succeeded, string.Join(" ", issued.Errors));

        var paid = await harness.OnLedgerAsync(ledger => ledger.RecordOfflinePaymentAsync(issued.Invoice.TransactionId, amount, "check", null, TestContext.Current.CancellationToken));

        Assert.True(paid.Succeeded, string.Join(" ", paid.Errors));

        return await harness.FindInvoiceAsync(draft.ItemId);
    }

    private static Task<EstimateCommandResult> RunAsync(InvoicingTestHarness harness, Func<IEstimateCommandService, Task<EstimateCommandResult>> command)
        => EstimateQuoteTests.Kit.RunAsync(harness, command);

    private static Task<Estimate> FindAsync(InvoicingTestHarness harness, string id)
        => harness.InScopeAsync(services => services.GetRequiredService<IEstimateStore>().FindByIdAsync(id, TestContext.Current.CancellationToken).AsTask());

    private sealed class Handler : IEstimateLifecycleHandler
    {
        public string SendingError { get; init; }

        public string ClosingError { get; init; }

        public IList<EstimatePrepaymentCredit> Credits { get; set; } = [];

        public Task<IReadOnlyList<string>> SendingAsync(Estimate estimate, CancellationToken cancellationToken = default)
        {
            estimate.RequiresSignature = true;
            estimate.OnAcceptance = EstimateConversion.Full;
            estimate.PrepaymentCredits = [.. Credits];

            return Task.FromResult<IReadOnlyList<string>>(SendingError is null ? [] : [SendingError]);
        }

        public Task<IReadOnlyList<string>> ClosingAsync(Estimate estimate, EstimateStatus status, CancellationToken cancellationToken = default)
            => Task.FromResult<IReadOnlyList<string>>(ClosingError is null ? [] : [ClosingError]);
    }
}

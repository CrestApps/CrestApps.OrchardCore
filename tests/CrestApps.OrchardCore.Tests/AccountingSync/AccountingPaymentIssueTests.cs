using CrestApps.OrchardCore.AccountingSync;
using CrestApps.OrchardCore.AccountingSync.Models;
using CrestApps.OrchardCore.AccountingSync.Services;
using CrestApps.OrchardCore.Invoicing.Models;
using CrestApps.OrchardCore.Transactions;
using CrestApps.OrchardCore.Transactions.Models;
using CrestApps.OrchardCore.WorkQueues;
using Microsoft.Extensions.DependencyInjection;

namespace CrestApps.OrchardCore.Tests.AccountingSync;

/// <summary>
/// Money of the accounting package that an invoice can't show becomes a payment issue, once per payment: a payment that
/// could not be recorded, the part of one that was more than the invoice owed, and one the package voided after it was
/// recorded here.
/// </summary>
public sealed class AccountingPaymentIssueTests
{
    private int _changes;

    [Fact]
    public async Task APaymentOnAClosedInvoice_IsReportedOnce_HoweverOftenItIsChecked()
    {
        // Arrange: invoice INV-0020 of 900 was sent, then voided here, and the customer paid it in the package.
        await using var harness = await AccountingSyncHarness.CreateAsync();
        var (invoice, externalId) = await SendInvoiceAsync(harness, "inv-20", "INV-0020", 900m);
        invoice.Status = InvoiceStatus.Void;
        harness.Provider.Payments["pay-1"] = Payment("pay-1", externalId, 900m);

        // Act: the payment changes twice, and the invoice once.
        await CheckAsync(harness, AccountingSyncConstants.ChangeKinds.Payment, "pay-1");
        await CheckAsync(harness, AccountingSyncConstants.ChangeKinds.Payment, "pay-1");
        var last = await CheckAsync(harness, AccountingSyncConstants.ChangeKinds.Invoice, externalId);

        // Assert
        var issue = Assert.Single(harness.PaymentIssues.Issues);
        Assert.Equal(PaymentIssueKinds.PaymentNotApplied, issue.Kind);
        Assert.Equal(900m, issue.Amount);
        Assert.Equal("USD", issue.Currency);
        Assert.Equal(TransactionsConstants.ReferenceTypes.Transaction, issue.ReferenceType);
        Assert.Equal("tx-inv-20", issue.ReferenceId);
        Assert.Equal(AccountingSyncHarness.ProviderName, issue.ProviderKey);
        Assert.Equal("pay-1", issue.ProviderReference);
        Assert.Contains("INV-0020", issue.Message, StringComparison.Ordinal);
        Assert.Equal(0, harness.Ledger.RecordPaymentCalls);
        Assert.Equal(LeasedWorkItemStatus.Completed, last.Status);
        Assert.Contains("is not open", last.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task APaymentOfMoreThanTheInvoiceOwes_ReportsTheRest()
    {
        // Arrange: 100 of the 900 is owed when the payment of 250 comes.
        await using var harness = await AccountingSyncHarness.CreateAsync();
        var (_, externalId) = await SendInvoiceAsync(harness, "inv-21", "INV-0021", 900m);
        harness.Ledger.Owed = 100m;
        harness.Provider.Payments["pay-2"] = Payment("pay-2", externalId, 250m);

        // Act
        await CheckAsync(harness, AccountingSyncConstants.ChangeKinds.Payment, "pay-2");
        await CheckAsync(harness, AccountingSyncConstants.ChangeKinds.Payment, "pay-2");

        // Assert
        Assert.Equal(100m, Assert.Single(harness.Transactions["tx-inv-21"].Events).Amount);
        var issue = Assert.Single(harness.PaymentIssues.Issues);
        Assert.Equal(PaymentIssueKinds.PaymentNotApplied, issue.Kind);
        Assert.Equal(150m, issue.Amount);
    }

    [Fact]
    public async Task ARecordedPaymentThePackageVoids_IsReportedOnce_AndStaysOnTheLedger()
    {
        // Arrange: a voided payment names no invoice any more, so the invoice is known from the check that recorded it.
        await using var harness = await AccountingSyncHarness.CreateAsync();
        var (_, externalId) = await SendInvoiceAsync(harness, "inv-22", "INV-0022", 400m);
        harness.Provider.Payments["pay-3"] = Payment("pay-3", externalId, 400m);
        await CheckAsync(harness, AccountingSyncConstants.ChangeKinds.Payment, "pay-3");
        harness.Provider.Payments["pay-3"] = new AccountingPayment { ExternalId = "pay-3", Currency = "USD", Voided = true };

        // Act
        var check = await CheckAsync(harness, AccountingSyncConstants.ChangeKinds.Payment, "pay-3");
        await CheckAsync(harness, AccountingSyncConstants.ChangeKinds.Payment, "pay-3");

        // Assert
        var issue = Assert.Single(harness.PaymentIssues.Issues);
        Assert.Equal(PaymentIssueKinds.PaymentReturned, issue.Kind);
        Assert.Equal(400m, issue.Amount);
        Assert.Equal("tx-inv-22", issue.ReferenceId);
        Assert.Equal("pay-3", issue.ProviderReference);
        Assert.Single(harness.Transactions["tx-inv-22"].Events);
        Assert.Contains("1 recorded before and voided or removed", check.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(AccountingSyncConstants.ChangeKinds.Payment)]
    [InlineData(AccountingSyncConstants.ChangeKinds.Invoice)]
    public async Task ARecordedPaymentThePackageDeleted_IsReported_FromItsOwnChangeOrTheInvoices(string kind)
    {
        // Arrange
        await using var harness = await AccountingSyncHarness.CreateAsync();
        var (_, externalId) = await SendInvoiceAsync(harness, "inv-23", "INV-0023", 400m);
        harness.Provider.Payments["pay-4"] = Payment("pay-4", externalId, 400m);
        await CheckAsync(harness, AccountingSyncConstants.ChangeKinds.Payment, "pay-4");
        harness.Provider.Payments.Clear();

        // Act
        await CheckAsync(harness, kind, kind == AccountingSyncConstants.ChangeKinds.Payment ? "pay-4" : externalId);

        // Assert
        Assert.Equal(PaymentIssueKinds.PaymentReturned, Assert.Single(harness.PaymentIssues.Issues).Kind);
    }

    [Fact]
    public async Task AVoidedPaymentAPersonReversed_OrThatWasNeverRecorded_IsNotReported()
    {
        // Arrange
        await using var harness = await AccountingSyncHarness.CreateAsync();
        var (_, externalId) = await SendInvoiceAsync(harness, "inv-24", "INV-0024", 400m);
        harness.Provider.Payments["pay-5"] = Payment("pay-5", externalId, 400m);
        await CheckAsync(harness, AccountingSyncConstants.ChangeKinds.Payment, "pay-5");

        var ledger = harness.Transactions["tx-inv-24"];
        ledger.Events.Add(new TransactionEvent { Id = "reversal", Type = TransactionEventType.Reversed, ReversesEventId = Assert.Single(ledger.Events).Id, Amount = 400m });

        harness.Provider.Payments["pay-5"] = new AccountingPayment { ExternalId = "pay-5", Voided = true, Applications = { new AccountingPaymentApplication(externalId, 400m) } };
        harness.Provider.Payments["pay-6"] = new AccountingPayment { ExternalId = "pay-6", Voided = true, Applications = { new AccountingPaymentApplication(externalId, 400m) } };

        // Act
        await CheckAsync(harness, AccountingSyncConstants.ChangeKinds.Payment, "pay-5");
        await CheckAsync(harness, AccountingSyncConstants.ChangeKinds.Payment, "pay-6");

        // Assert
        Assert.Empty(harness.PaymentIssues.Issues);
    }

    [Fact]
    public async Task AnIssueThatCouldNotBeSaved_IsRecordedByTheNextCheck()
    {
        // Arrange
        await using var harness = await AccountingSyncHarness.CreateAsync();
        var (invoice, externalId) = await SendInvoiceAsync(harness, "inv-25", "INV-0025", 60m);
        invoice.Status = InvoiceStatus.Void;
        harness.Provider.Payments["pay-7"] = Payment("pay-7", externalId, 60m);
        harness.PaymentIssues.Fails = true;
        await CheckAsync(harness, AccountingSyncConstants.ChangeKinds.Payment, "pay-7");
        harness.PaymentIssues.Fails = false;

        // Act
        await CheckAsync(harness, AccountingSyncConstants.ChangeKinds.Payment, "pay-7");

        // Assert
        Assert.Single(harness.PaymentIssues.Issues);
    }

    [Fact]
    public async Task WithoutPaymentIssues_TheSyncLogStillTells()
    {
        // Arrange: Checkout, which brings the payment issues, is off.
        await using var harness = await AccountingSyncHarness.CreateAsync(withPaymentIssues: false);
        var (invoice, externalId) = await SendInvoiceAsync(harness, "inv-26", "INV-0026", 60m);
        invoice.Status = InvoiceStatus.Void;
        harness.Provider.Payments["pay-8"] = Payment("pay-8", externalId, 60m);

        // Act
        var check = await CheckAsync(harness, AccountingSyncConstants.ChangeKinds.Payment, "pay-8");

        // Assert
        Assert.Equal(LeasedWorkItemStatus.Completed, check.Status);
        Assert.Contains("pay-8 was not recorded", check.Message, StringComparison.Ordinal);
    }

    private static AccountingPayment Payment(string id, string externalInvoiceId, decimal amount)
        => new()
        {
            ExternalId = id,
            Currency = "USD",
            Applications = { new AccountingPaymentApplication(externalInvoiceId, amount) },
        };

    private static async Task<(Invoice Invoice, string ExternalId)> SendInvoiceAsync(AccountingSyncHarness harness, string id, string number, decimal total)
    {
        var invoice = harness.AddIssuedInvoice(id, number, total);
        var queued = await harness.RunAsync(services => services.GetRequiredService<IAccountingSyncService>().ExportInvoiceAsync(id, TestContext.Current.CancellationToken));

        return (invoice, (await harness.RunEntryAsync(queued.ItemId)).ExternalId);
    }

    private async Task<AccountingSyncEntry> CheckAsync(AccountingSyncHarness harness, string kind, string externalId)
    {
        var changeId = $"change-{++_changes}";
        var queued = await harness.RunAsync(services => services.GetRequiredService<IAccountingSyncService>().ImportPaymentsAsync(
            AccountingSyncHarness.ProviderName,
            new AccountingWebhookChange(kind, externalId, changeId),
            TestContext.Current.CancellationToken));

        return await harness.RunEntryAsync(queued.ItemId);
    }
}

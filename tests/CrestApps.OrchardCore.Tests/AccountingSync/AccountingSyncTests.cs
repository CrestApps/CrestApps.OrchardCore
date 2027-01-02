using CrestApps.OrchardCore.AccountingSync;
using CrestApps.OrchardCore.AccountingSync.Core.Services;
using CrestApps.OrchardCore.AccountingSync.Models;
using CrestApps.OrchardCore.AccountingSync.Services;
using CrestApps.OrchardCore.Invoicing.Models;
using CrestApps.OrchardCore.Invoicing.Services;
using CrestApps.OrchardCore.Transactions.Models;
using CrestApps.OrchardCore.WorkQueues;
using Microsoft.Extensions.DependencyInjection;
using YesSql;

namespace CrestApps.OrchardCore.Tests.AccountingSync;

/// <summary>
/// The accounting sync: an issued invoice goes to the accounting package once, however often and however concurrently
/// it is asked for; a payment recorded in the package is recorded on its invoice once, however often its webhook comes;
/// a package that is down is tried again with a growing delay, and given up after the queue's attempts.
/// </summary>
public sealed class AccountingSyncTests
{
    [Fact]
    public async Task IssuedInvoice_ExportsOnce()
    {
        // Arrange
        await using var harness = await AccountingSyncHarness.CreateAsync();
        harness.AddIssuedInvoice("inv-1", "INV-0001", 1250m);

        // Act: the invoice is asked for three times, the queue runs twice.
        var first = await harness.RunAsync(services => services.GetRequiredService<IAccountingSyncService>().ExportInvoiceAsync("inv-1", TestContext.Current.CancellationToken));
        var second = await harness.RunAsync(services => services.GetRequiredService<IAccountingSyncService>().ExportInvoiceAsync("inv-1", TestContext.Current.CancellationToken));
        await harness.RunDueAsync();
        var third = await harness.RunAsync(services => services.GetRequiredService<IAccountingSyncService>().ExportInvoiceAsync("inv-1", TestContext.Current.CancellationToken));
        var claimedAgain = await harness.RunDueAsync();

        // Assert
        Assert.Equal(first.ItemId, second.ItemId);
        Assert.Equal(first.ItemId, third.ItemId);
        Assert.Equal(0, claimedAgain);

        var entry = Assert.Single(await harness.ListEntriesAsync());
        Assert.Equal(LeasedWorkItemStatus.Completed, entry.Status);
        Assert.Equal("ext-1", entry.ExternalId);
        Assert.Equal(1250m, entry.Amount);

        var sent = Assert.Single(harness.Provider.CreateCalls);
        Assert.Equal(AccountingSyncConstants.EntryKinds.Invoice, sent.Kind);
        Assert.Equal("INV-0001", sent.Number);
        Assert.Equal(entry.ItemId, sent.IdempotencyKey);
        Assert.Equal("cust-Account:acme", sent.CustomerExternalId);
        Assert.Equal("item-default", Assert.Single(sent.Lines).ItemExternalId);
        Assert.Single(harness.Observer.Completed);

        // The customer the package created is mapped, so the next invoice of the customer uses it.
        var mapping = Assert.Single(await harness.ListMappingsAsync());
        Assert.Equal(AccountingSyncConstants.MappingKinds.Customer, mapping.Kind);
        Assert.Equal("Account:acme", mapping.LocalId);
        Assert.Equal("cust-Account:acme", mapping.ExternalId);
    }

    [Fact]
    public async Task AVoidedOrReplacedInvoice_IsVoidedAtThePackage_Once()
    {
        // Arrange: invoice INV-0010 of 1,000 was sent, then replaced by another invoice, which voids it.
        await using var harness = await AccountingSyncHarness.CreateAsync();
        var invoice = harness.AddIssuedInvoice("inv-10", "INV-0010", 1000m);
        await harness.RunAsync(services => services.GetRequiredService<IAccountingSyncService>().ExportInvoiceAsync("inv-10", TestContext.Current.CancellationToken));
        await harness.RunDueAsync();
        invoice.Status = InvoiceStatus.Void;
        invoice.VoidReason = "Replaced by INV-0011.";

        // Act: the invoicing observers hear the void (twice, as a retried request would).
        for (var i = 0; i < 2; i++)
        {
            await harness.RunAsync(async services =>
            {
                foreach (var observer in services.GetServices<IInvoiceObserver>())
                {
                    await observer.VoidedAsync(invoice, TestContext.Current.CancellationToken);
                }

                return true;
            });
        }

        await harness.RunDueAsync();

        // Assert
        var (externalId, idempotencyKey) = Assert.Single(harness.Provider.Voids);
        Assert.Equal("ext-1", externalId);

        var entries = await harness.ListEntriesAsync();
        var voidEntry = Assert.Single(entries, entry => entry.Kind == AccountingSyncConstants.EntryKinds.InvoiceVoid);
        Assert.Equal(LeasedWorkItemStatus.Completed, voidEntry.Status);
        Assert.Equal(voidEntry.ItemId, idempotencyKey);
        Assert.Equal("ext-1", voidEntry.ExternalId);
    }

    [Fact]
    public async Task AVoidedInvoiceThatWasNeverSent_HasNothingToVoid()
    {
        // Arrange: the sync was off when the invoice was issued; it is voided once the sync is on.
        await using var harness = await AccountingSyncHarness.CreateAsync();
        var invoice = harness.AddIssuedInvoice("inv-11", "INV-0011", 500m);
        invoice.Status = InvoiceStatus.Void;

        // Act
        var queued = await harness.RunAsync(services => services.GetRequiredService<IAccountingSyncService>().ExportInvoiceVoidAsync("inv-11", TestContext.Current.CancellationToken));
        await harness.RunDueAsync();

        // Assert
        Assert.NotNull(queued);
        Assert.Empty(harness.Provider.Voids);
        Assert.Equal(LeasedWorkItemStatus.Completed, Assert.Single(await harness.ListEntriesAsync()).Status);
    }

    [Fact]
    public async Task IssuedInvoice_AskedForConcurrently_IsQueuedAndSentOnce()
    {
        // Arrange
        await using var harness = await AccountingSyncHarness.CreateAsync();
        harness.AddIssuedInvoice("inv-2", "INV-0002", 400m);

        // Act: eight requests queue the invoice at once while two workers drain the queue.
        var queued = await Task.WhenAll(Enumerable.Range(0, 8).Select(_ => Task.Run(() =>
            harness.RunAsync(services => services.GetRequiredService<IAccountingSyncService>().ExportInvoiceAsync("inv-2", TestContext.Current.CancellationToken)))));
        await Task.WhenAll(Enumerable.Range(0, 2).Select(_ => Task.Run(harness.RunDueAsync)));
        await harness.RunDueAsync();

        // Assert
        Assert.Single(queued.Select(entry => entry.ItemId).Distinct(StringComparer.Ordinal));
        var entry = Assert.Single(await harness.ListEntriesAsync());
        Assert.Equal(LeasedWorkItemStatus.Completed, entry.Status);
        Assert.Single(harness.Provider.CreateCalls);
    }

    [Fact]
    public async Task DraftAndPreSyncInvoices_AreNotQueued()
    {
        // Arrange
        await using var harness = await AccountingSyncHarness.CreateAsync(settings => settings.ExportFrom = new DateOnly(2026, 11, 1));
        harness.AddIssuedInvoice("old", "INV-OLD", 10m, new DateOnly(2026, 10, 30));
        harness.AddIssuedInvoice("draft", null, 10m).Status = InvoiceStatus.Draft;

        // Act
        var old = await harness.RunAsync(services => services.GetRequiredService<IAccountingSyncService>().ExportInvoiceAsync("old", TestContext.Current.CancellationToken));
        var draft = await harness.RunAsync(services => services.GetRequiredService<IAccountingSyncService>().ExportInvoiceAsync("draft", TestContext.Current.CancellationToken));

        // Assert
        Assert.Null(old);
        Assert.Null(draft);
        Assert.Empty(await harness.ListEntriesAsync());
    }

    [Fact]
    public async Task Payment_ImportsOnce()
    {
        // Arrange: the invoice went to the package, and the customer paid it there.
        await using var harness = await AccountingSyncHarness.CreateAsync();
        harness.AddIssuedInvoice("inv-3", "INV-0003", 900m);
        await harness.RunAsync(services => services.GetRequiredService<IAccountingSyncService>().ExportInvoiceAsync("inv-3", TestContext.Current.CancellationToken));
        await harness.RunDueAsync();
        var externalInvoiceId = Assert.Single(await harness.ListEntriesAsync()).ExternalId;

        harness.Provider.Payments["pay-77"] = new AccountingPayment
        {
            ExternalId = "pay-77",
            Currency = "USD",
            ReceivedDate = new DateOnly(2026, 11, 15),
            Reference = "CHK-1001",
            Applications = { new AccountingPaymentApplication(externalInvoiceId, 900m) },
        };

        // Act: the payment's webhook comes twice, the invoice's change tells of it too, and the queue runs each time.
        foreach (var body in new[] { "Payment|pay-77|v1", "Payment|pay-77|v1", $"Invoice|{externalInvoiceId}|v2" })
        {
            await harness.RunAsync(async services =>
            {
                var handler = services.GetServices<global::CrestApps.OrchardCore.Webhooks.IProviderWebhookInboxHandler>().OfType<AccountingWebhookInboxHandler>().Single();
                await handler.HandleAsync($$"""{"provider":"{{AccountingSyncHarness.ProviderName}}","body":"{{body}}"}""", TestContext.Current.CancellationToken);

                return 0;
            });
            await harness.RunDueAsync();
        }

        // Assert
        var payments = harness.Transactions["tx-inv-3"].Events.Where(change => change.Type == TransactionEventType.PaymentRecorded).ToList();
        var payment = Assert.Single(payments);
        Assert.Equal(900m, payment.Amount);
        Assert.Equal(AccountingSyncKeys.PaymentReference(AccountingSyncHarness.ProviderName, "pay-77"), payment.Reference);
        Assert.Equal(new DateTime(2026, 11, 15, 12, 0, 0, DateTimeKind.Utc), payment.ReceivedUtc);
        Assert.Equal(1, harness.Ledger.RecordPaymentCalls);
        Assert.Single(harness.Observer.PaymentsImported);

        // Two payment checks: the duplicate delivery of the first change queued nothing new.
        var checks = (await harness.ListEntriesAsync()).Where(entry => entry.Kind == AccountingSyncConstants.EntryKinds.Payment).ToList();
        Assert.Equal(2, checks.Count);
        Assert.All(checks, check => Assert.Equal(LeasedWorkItemStatus.Completed, check.Status));
    }

    [Fact]
    public async Task Payment_CheckedConcurrently_IsRecordedOnce()
    {
        // Arrange
        await using var harness = await AccountingSyncHarness.CreateAsync();
        harness.AddIssuedInvoice("inv-4", "INV-0004", 300m);
        await harness.RunAsync(services => services.GetRequiredService<IAccountingSyncService>().ExportInvoiceAsync("inv-4", TestContext.Current.CancellationToken));
        await harness.RunDueAsync();
        var externalInvoiceId = Assert.Single(await harness.ListEntriesAsync()).ExternalId;

        harness.Provider.Payments["pay-88"] = new AccountingPayment
        {
            ExternalId = "pay-88",
            Currency = "USD",
            Applications = { new AccountingPaymentApplication(externalInvoiceId, 300m) },
        };

        // Act: six different changes all tell of the same payment, and their checks run at the same time.
        var entries = await Task.WhenAll(Enumerable.Range(0, 6).Select(index =>
            harness.RunAsync(services => services.GetRequiredService<IAccountingSyncService>().ImportPaymentsAsync(
                AccountingSyncHarness.ProviderName,
                new AccountingWebhookChange(AccountingSyncConstants.ChangeKinds.Payment, "pay-88", $"change-{index}"),
                TestContext.Current.CancellationToken))));
        await Task.WhenAll(entries.Select(entry => Task.Run(() => harness.RunEntryAsync(entry.ItemId))));

        // Assert
        Assert.Single(harness.Transactions["tx-inv-4"].Events, change => change.Type == TransactionEventType.PaymentRecorded);
        Assert.Equal(1, harness.Ledger.RecordPaymentCalls);
    }

    [Fact]
    public async Task Payment_OnAnInvoiceTheSyncDidNotSend_IsLeftAlone()
    {
        // Arrange
        await using var harness = await AccountingSyncHarness.CreateAsync();
        harness.AddIssuedInvoice("inv-5", "INV-0005", 50m);
        harness.Provider.Payments["pay-99"] = new AccountingPayment
        {
            ExternalId = "pay-99",
            Applications = { new AccountingPaymentApplication("someone-elses-invoice", 50m) },
        };

        // Act
        var entry = await harness.RunAsync(services => services.GetRequiredService<IAccountingSyncService>().ImportPaymentsAsync(
            AccountingSyncHarness.ProviderName,
            new AccountingWebhookChange(AccountingSyncConstants.ChangeKinds.Payment, "pay-99", "v1"),
            TestContext.Current.CancellationToken));
        await harness.RunEntryAsync(entry.ItemId);

        // Assert
        Assert.Equal(0, harness.Ledger.RecordPaymentCalls);
        Assert.Contains("1 not on an invoice the sync sent", Assert.Single(await harness.ListEntriesAsync()).Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ProviderDown_Retries()
    {
        // Arrange: the package is down for the first two tries.
        await using var harness = await AccountingSyncHarness.CreateAsync();
        harness.AddIssuedInvoice("inv-6", "INV-0006", 75m);
        harness.Provider.FailNextCalls = 2;
        var queued = await harness.RunAsync(services => services.GetRequiredService<IAccountingSyncService>().ExportInvoiceAsync("inv-6", TestContext.Current.CancellationToken));
        var start = harness.Clock.UtcNow;

        // Act and assert: the first try fails and waits a minute.
        var waiting = await harness.RunEntryAsync(queued.ItemId);
        Assert.Equal(LeasedWorkItemStatus.Pending, waiting.Status);
        Assert.Equal(1, waiting.AttemptCount);
        Assert.Equal(start.AddMinutes(1), waiting.NextAttemptUtc);
        Assert.Contains("503", waiting.LastError, StringComparison.Ordinal);

        // Not due yet: nothing is sent.
        Assert.Equal(0, await harness.RunDueAsync());

        // The second try, a minute later, fails and waits two minutes.
        harness.Clock.UtcNow = start.AddMinutes(1);
        Assert.Equal(1, await harness.RunDueAsync());
        waiting = Assert.Single(await harness.ListEntriesAsync());
        Assert.Equal(2, waiting.AttemptCount);
        Assert.Equal(start.AddMinutes(3), waiting.NextAttemptUtc);

        // The package is back: the third try sends the invoice.
        harness.Clock.UtcNow = start.AddMinutes(3);
        Assert.Equal(1, await harness.RunDueAsync());
        var done = Assert.Single(await harness.ListEntriesAsync());
        Assert.Equal(LeasedWorkItemStatus.Completed, done.Status);
        Assert.Null(done.LastError);
        Assert.Single(harness.Provider.Documents);
        Assert.Empty(harness.Observer.Failed);
    }

    [Fact]
    public async Task ProviderDown_AfterTheLastAttempt_GivesUp_AndCanBeRetried()
    {
        // Arrange
        await using var harness = await AccountingSyncHarness.CreateAsync();
        harness.AddIssuedInvoice("inv-7", "INV-0007", 20m);
        harness.Provider.FailNextCalls = int.MaxValue;
        var queued = await harness.RunAsync(services => services.GetRequiredService<IAccountingSyncService>().ExportInvoiceAsync("inv-7", TestContext.Current.CancellationToken));

        // Act: ten tries, each when it is due.
        for (var attempt = 0; attempt < 10; attempt++)
        {
            harness.Clock.UtcNow = harness.Clock.UtcNow.AddHours(7);
            await harness.RunDueAsync();
        }

        // Assert
        var failed = Assert.Single(await harness.ListEntriesAsync());
        Assert.Equal(LeasedWorkItemStatus.DeadLettered, failed.Status);
        Assert.Single(harness.Observer.Failed);

        // A person retries it once the package is back.
        harness.Provider.FailNextCalls = 0;
        Assert.True(await harness.RunAsync(services => services.GetRequiredService<IAccountingSyncService>().RetryAsync(queued.ItemId, TestContext.Current.CancellationToken)));
        await harness.RunDueAsync();
        Assert.Equal(LeasedWorkItemStatus.Completed, Assert.Single(await harness.ListEntriesAsync()).Status);
    }

    [Fact]
    public async Task AFailedTry_KeepsTheCustomerItMapped()
    {
        // Arrange: the package makes the customer, then goes down before the invoice.
        await using var harness = await AccountingSyncHarness.CreateAsync();
        harness.AddIssuedInvoice("inv-12", "INV-0012", 80m);
        harness.Provider.FailNextDocuments = 1;
        var queued = await harness.RunAsync(services => services.GetRequiredService<IAccountingSyncService>().ExportInvoiceAsync("inv-12", TestContext.Current.CancellationToken));

        // Act
        var failed = await harness.RunEntryAsync(queued.ItemId);

        // Assert
        Assert.Equal(1, failed.AttemptCount);
        Assert.Equal("cust-Account:acme", Assert.Single(await harness.ListMappingsAsync()).ExternalId);
        Assert.Empty(harness.Observer.Completed);
        Assert.Empty(harness.Observer.Failed);
    }

    [Fact]
    public async Task Retry_OfAnEntryAWorkerHolds_IsRefused()
    {
        // Arrange
        await using var harness = await AccountingSyncHarness.CreateAsync();
        harness.AddIssuedInvoice("inv-13", "INV-0013", 80m);
        var queued = await harness.RunAsync(services => services.GetRequiredService<IAccountingSyncService>().ExportInvoiceAsync("inv-13", TestContext.Current.CancellationToken));
        var claim = await harness.RunAsync(services => services.GetRequiredService<ILeasedWorkQueue<AccountingSyncEntry>>().TryClaimAsync(queued.ItemId, TimeSpan.FromMinutes(10), TestContext.Current.CancellationToken));

        // Act
        var retried = await harness.RunAsync(services => services.GetRequiredService<IAccountingSyncService>().RetryAsync(queued.ItemId, TestContext.Current.CancellationToken));

        // Assert: the claim still holds.
        Assert.False(retried);
        var entry = Assert.Single(await harness.ListEntriesAsync());
        Assert.Equal(LeasedWorkItemStatus.Claimed, entry.Status);
        Assert.Equal(claim.OwnerToken, entry.OwnerToken);
    }

    [Fact]
    public async Task ALineWithNoItem_Waits_WithoutUsingAnAttempt()
    {
        // Arrange: no default item, and nothing mapped to the line's kind.
        await using var harness = await AccountingSyncHarness.CreateAsync(settings => settings.DefaultItemId = null);
        harness.AddIssuedInvoice("inv-8", "INV-0008", 60m);
        var queued = await harness.RunAsync(services => services.GetRequiredService<IAccountingSyncService>().ExportInvoiceAsync("inv-8", TestContext.Current.CancellationToken));

        // Act
        var waiting = await harness.RunEntryAsync(queued.ItemId);

        // Assert
        Assert.Equal(LeasedWorkItemStatus.Pending, waiting.Status);
        Assert.Equal(0, waiting.AttemptCount);
        Assert.Contains("Map the 'Service' lines", waiting.LastError, StringComparison.Ordinal);
        Assert.Empty(harness.Provider.CreateCalls);
    }

    [Fact]
    public async Task ACreditNote_WaitsForItsInvoice_ThenIsLinkedToIt()
    {
        // Arrange
        await using var harness = await AccountingSyncHarness.CreateAsync();
        var invoice = harness.AddIssuedInvoice("inv-9", "INV-0009", 100m);
        harness.CreditNotes["cn-1"] = new CreditNote
        {
            ItemId = "cn-1",
            Number = "CN-0001",
            InvoiceId = invoice.ItemId,
            InvoiceNumber = invoice.Number,
            Status = CreditNoteStatus.Issued,
            Currency = "USD",
            IssueDate = new DateOnly(2026, 11, 16),
            BillTo = invoice.BillTo,
            Lines = [new DocumentLine { Id = "c1", Kind = DocumentLineKind.Service, Name = "Refund", Quantity = 1m, UnitPrice = 40m, Net = 40m }],
            Totals = new DocumentTotals { Subtotal = 40m, Total = 40m },
        };

        var invoiceEntry = await harness.RunAsync(services => services.GetRequiredService<IAccountingSyncService>().ExportInvoiceAsync("inv-9", TestContext.Current.CancellationToken));
        var creditEntry = await harness.RunAsync(services => services.GetRequiredService<IAccountingSyncService>().ExportCreditNoteAsync("cn-1", TestContext.Current.CancellationToken));

        // Act
        var first = await harness.RunEntryAsync(creditEntry.ItemId);
        await harness.RunEntryAsync(invoiceEntry.ItemId);
        harness.Clock.UtcNow = harness.Clock.UtcNow.AddMinutes(5);
        await harness.RunDueAsync();

        // Assert
        Assert.Equal(LeasedWorkItemStatus.Pending, first.Status);
        Assert.Equal(0, first.AttemptCount);
        var credit = harness.Provider.Documents.Values.Single(document => document.Kind == AccountingSyncConstants.EntryKinds.CreditNote);
        Assert.Equal("ext-1", credit.RelatedExternalId);
    }

    [Fact]
    public async Task AMappingOfARecordMappedAlready_IsRefused()
    {
        // Arrange
        await using var harness = await AccountingSyncHarness.CreateAsync();

        // Act
        var results = await harness.RunAsync(async services =>
        {
            var manager = services.GetRequiredService<IAccountingMappingManager>();
            var outcomes = new List<bool>();

            foreach (var externalId in new[] { "tax-1", "tax-2" })
            {
                var mapping = await manager.NewAsync(cancellationToken: TestContext.Current.CancellationToken);
                mapping.ProviderName = AccountingSyncHarness.ProviderName;
                mapping.Kind = AccountingSyncConstants.MappingKinds.TaxCode;
                mapping.LocalId = " standard ";
                mapping.ExternalId = externalId;

                var validation = await manager.ValidateAsync(mapping, TestContext.Current.CancellationToken);
                outcomes.Add(validation.Succeeded);

                if (validation.Succeeded)
                {
                    await manager.CreateAsync(mapping, TestContext.Current.CancellationToken);
                    await services.GetRequiredService<ISession>().SaveChangesAsync(TestContext.Current.CancellationToken);
                }
            }

            return outcomes;
        });

        // Assert
        Assert.Equal([true, false], results);
        Assert.Equal("standard", Assert.Single(await harness.ListMappingsAsync()).LocalId);
    }
}

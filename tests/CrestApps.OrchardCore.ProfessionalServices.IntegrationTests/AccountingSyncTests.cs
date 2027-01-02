using CrestApps.OrchardCore.AccountingSync;
using CrestApps.OrchardCore.AccountingSync.Core.Services;
using CrestApps.OrchardCore.AccountingSync.Models;
using CrestApps.OrchardCore.AccountingSync.Services;
using CrestApps.OrchardCore.Addresses.Models;
using CrestApps.OrchardCore.Invoicing.Core.Services;
using CrestApps.OrchardCore.Invoicing.Models;
using CrestApps.OrchardCore.Invoicing.Services;
using CrestApps.OrchardCore.Parties.Models;
using CrestApps.OrchardCore.Testing;
using CrestApps.OrchardCore.Transactions.Models;
using CrestApps.OrchardCore.Transactions.Services;
using CrestApps.OrchardCore.WorkQueues;
using CrestApps.OrchardCore.YesSql.Core.WorkQueues;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Entities;
using OrchardCore.Settings;
using YesSql;

namespace CrestApps.OrchardCore.ProfessionalServices.IntegrationTests;

/// <summary>
/// The accounting sync on a real tenant and database: an issued invoice reaches the accounting package once
/// and a payment recorded there reaches the ledger once, however many requests and workers ask at the same time.
/// </summary>
[Collection(ProfessionalServicesCollection.Name)]
public sealed class AccountingSyncTests
{
    private readonly ProfessionalServicesTestHost _host;

    public AccountingSyncTests(ProfessionalServicesTestHost host)
    {
        _host = host;
    }

    [Fact]
    public async Task IssuedInvoice_AndItsPayment_AreSyncedExactlyOnce_UnderConcurrency()
    {
        // Arrange: a tenant synced with the test package, and an invoice issued in it.
        var tenant = await _host.CreateTenantAsync(AccountingSyncConstants.Features.AccountingSync);
        var books = IntegrationAccountingProvider.For(tenant.Name);

        await _host.InTenantAsync(tenant, async services =>
        {
            var siteService = services.GetRequiredService<ISiteService>();
            var site = await siteService.LoadSiteSettingsAsync();
            site.Put(new AccountingSyncSettings { ProviderName = IntegrationAccountingProvider.TechnicalName, DefaultItemId = "item-services" });
            await siteService.UpdateSiteSettingsAsync(site);
        });

        var invoiceId = await _host.InTenantAsync(tenant, async services =>
        {
            var invoices = services.GetRequiredService<IInvoiceManager>();
            var invoice = await invoices.NewAsync(cancellationToken: TestContext.Current.CancellationToken);
            invoice.Currency = "USD";
            invoice.BillTo = new DocumentParty
            {
                Party = new PartyRef(PartyKinds.Account, "acme"),
                Contact = ContactInfo.From("Acme Corporation", "billing@acme.test", null),
            };
            invoice.Lines.Add(new DocumentLine { Id = "line-1", Kind = DocumentLineKind.Service, Name = "Managed services", Quantity = 1m, UnitPrice = 900m });
            await invoices.CreateAsync(invoice, TestContext.Current.CancellationToken);

            return invoice.ItemId;
        });

        var issued = await _host.InTenantAsync(tenant, services => services.GetRequiredService<IInvoiceCommandService>().IssueAsync(invoiceId, TestContext.Current.CancellationToken));
        Assert.True(issued.Succeeded, string.Join(" ", issued.Errors));

        // Act: six requests ask for the invoice while three workers drain the queue, then the queue runs once more.
        await Task.WhenAll(
            Enumerable.Range(0, 6).Select(_ => (Task)Task.Run(() => _host.InTenantAsync(tenant, services => services.GetRequiredService<IAccountingSyncService>().ExportInvoiceAsync(invoiceId, TestContext.Current.CancellationToken))))
            .Concat(Enumerable.Range(0, 3).Select(_ => (Task)Task.Run(() => RunDueAsync(tenant)))));
        await RunDueAsync(tenant);

        // Assert: one document at the package, one completed entry.
        var created = Assert.Single(books.Documents);
        var entries = await EntriesAsync(tenant);
        var export = Assert.Single(entries);
        Assert.Equal(LeasedWorkItemStatus.Completed, export.Status);
        Assert.Equal(created.Value, export.ExternalId);

        // Arrange: the customer paid the invoice at the package, and the package says so four times over.
        books.Payments["pay-1"] = new AccountingPayment
        {
            ExternalId = "pay-1",
            Currency = "USD",
            Reference = "CHK-1001",
            Applications = { new AccountingPaymentApplication(export.ExternalId, 900m) },
        };

        // Act: four changes of the payment are checked at the same time.
        var checks = await Task.WhenAll(Enumerable.Range(0, 4).Select(index => _host.InTenantAsync(tenant, services => services.GetRequiredService<IAccountingSyncService>().ImportPaymentsAsync(
            IntegrationAccountingProvider.TechnicalName,
            new AccountingWebhookChange(AccountingSyncConstants.ChangeKinds.Payment, "pay-1", $"change-{index}"),
            TestContext.Current.CancellationToken))));
        await Task.WhenAll(checks.Where(check => check is not null).Select(check => Task.Run(() => _host.InTenantAsync(tenant, async services =>
        {
            await services.GetRequiredService<LeasedWorkRunner<AccountingSyncEntry>>().RunAsync([check.ItemId]);

            return true;
        }))));
        await RunDueAsync(tenant);

        // Assert: the payment is on the ledger once.
        var payments = await _host.InTenantAsync(tenant, async services =>
        {
            var invoice = await services.GetRequiredService<IInvoiceManager>().FindByIdAsync(invoiceId, TestContext.Current.CancellationToken);
            var transaction = await services.GetRequiredService<ITransactionManager>().FindByIdAsync(invoice.TransactionId, TestContext.Current.CancellationToken);

            return transaction.Events.Where(change => change.Type == TransactionEventType.PaymentRecorded).ToList();
        });

        var payment = Assert.Single(payments);
        Assert.Equal(900m, payment.Amount);
        Assert.Equal(AccountingSyncKeys.PaymentReference(IntegrationAccountingProvider.TechnicalName, "pay-1"), payment.Reference);
        Assert.All(await EntriesAsync(tenant), entry => Assert.Equal(LeasedWorkItemStatus.Completed, entry.Status));
    }

    [Fact]
    public async Task DocumentsIssuedBeforeTheSyncWasOn_AreAllQueued_CreditNotesAndVoidsToo()
    {
        // Arrange: 130 invoices, a voided one, one from before the first day to send, and two credit notes, all issued while
        // no package was chosen.
        var cancellationToken = TestContext.Current.CancellationToken;
        var tenant = await _host.CreateTenantAsync(AccountingSyncConstants.Features.AccountingSync);
        IntegrationAccountingProvider.For(tenant.Name);
        await _host.InTenantAsync(tenant, async services =>
        {
            var invoices = services.GetRequiredService<IInvoiceStore>();

            for (var number = 1; number <= 132; number++)
            {
                var day = number == 132 ? new DateOnly(2025, 12, 31) : new DateOnly(2026, 1, 1).AddDays(number / 2);

                await invoices.CreateAsync(new Invoice
                {
                    ItemId = $"inv-{number:000}",
                    Number = $"INV-{number:000}",
                    Status = number == 131 ? InvoiceStatus.Void : InvoiceStatus.Open,
                    Currency = "USD",
                    IssueDate = day,
                    IssuedUtc = day.ToDateTime(new TimeOnly(15, 0), DateTimeKind.Utc),
                    BillTo = new DocumentParty { Party = new PartyRef(PartyKinds.Account, "acme"), Contact = ContactInfo.From("Acme Corporation", "billing@acme.test", null) },
                    Lines = [new DocumentLine { Id = "line-1", Kind = DocumentLineKind.Service, Name = "Managed services", Quantity = 1m, UnitPrice = 100m }],
                }, cancellationToken);
            }

            var creditNotes = services.GetRequiredService<ICreditNoteStore>();

            foreach (var id in new[] { "cn-1", "cn-2" })
            {
                await creditNotes.CreateAsync(new CreditNote
                {
                    ItemId = id,
                    Number = id.ToUpperInvariant(),
                    InvoiceId = "inv-001",
                    Status = CreditNoteStatus.Issued,
                    Currency = "USD",
                    IssueDate = new DateOnly(2026, 2, 1),
                    IssuedUtc = new DateTime(2026, 2, 1, 15, 0, 0, DateTimeKind.Utc),
                }, cancellationToken);
            }
        });
        await _host.InTenantAsync(tenant, async services =>
        {
            var siteService = services.GetRequiredService<ISiteService>();
            var site = await siteService.LoadSiteSettingsAsync();
            site.Put(new AccountingSyncSettings { ProviderName = IntegrationAccountingProvider.TechnicalName, DefaultItemId = "item-services", ExportFrom = new DateOnly(2026, 1, 1) });
            await siteService.UpdateSiteSettingsAsync(site);
        });

        // Act: what the background task does, three times.
        for (var run = 0; run < 3; run++)
        {
            await _host.InTenantAsync(tenant, services => services.GetRequiredService<IAccountingSyncService>().QueueMissedDocumentsAsync(cancellationToken));
        }

        // Assert: each document in range is queued once.
        var entries = await EntriesAsync(tenant);

        Assert.Equal(131, entries.Count(entry => entry.Kind == AccountingSyncConstants.EntryKinds.Invoice));
        Assert.Equal("inv-131", Assert.Single(entries, entry => entry.Kind == AccountingSyncConstants.EntryKinds.InvoiceVoid).LocalId);
        Assert.Equal(["cn-1", "cn-2"], entries.Where(entry => entry.Kind == AccountingSyncConstants.EntryKinds.CreditNote).Select(entry => entry.LocalId).Order(StringComparer.Ordinal));
        Assert.DoesNotContain(entries, entry => entry.LocalId == "inv-132");
        Assert.Equal(entries.Count, entries.Select(entry => entry.Key).Distinct(StringComparer.Ordinal).Count());
    }

    private Task<(int Done, int Failed)> RunDueAsync(TestTenant tenant)
        => _host.InTenantAsync(tenant, services => services.GetRequiredService<LeasedWorkRunner<AccountingSyncEntry>>().RunDueAsync(TestContext.Current.CancellationToken));

    private Task<List<AccountingSyncEntry>> EntriesAsync(TestTenant tenant)
        => _host.InTenantAsync(tenant, async services => (await services.GetRequiredService<ISession>()
            .Query<AccountingSyncEntry>(collection: AccountingSyncConstants.LogCollectionName)
            .ListAsync(TestContext.Current.CancellationToken)).ToList());
}

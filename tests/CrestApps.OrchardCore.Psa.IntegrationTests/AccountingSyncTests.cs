using CrestApps.OrchardCore.AccountingSync;
using CrestApps.OrchardCore.AccountingSync.Core.Services;
using CrestApps.OrchardCore.AccountingSync.Models;
using CrestApps.OrchardCore.AccountingSync.Services;
using CrestApps.OrchardCore.Addresses.Models;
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

namespace CrestApps.OrchardCore.Psa.IntegrationTests;

/// <summary>
/// The accounting sync on a real tenant and database: an issued invoice reaches the accounting package once
/// and a payment recorded there reaches the ledger once, however many requests and workers ask at the same time.
/// </summary>
[Collection(PsaCollection.Name)]
public sealed class AccountingSyncTests
{
    private readonly PsaTestHost _host;

    public AccountingSyncTests(PsaTestHost host)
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

    private Task<(int Done, int Failed)> RunDueAsync(TestTenant tenant)
        => _host.InTenantAsync(tenant, services => services.GetRequiredService<LeasedWorkRunner<AccountingSyncEntry>>().RunDueAsync(TestContext.Current.CancellationToken));

    private Task<List<AccountingSyncEntry>> EntriesAsync(TestTenant tenant)
        => _host.InTenantAsync(tenant, async services => (await services.GetRequiredService<ISession>()
            .Query<AccountingSyncEntry>(collection: AccountingSyncConstants.LogCollectionName)
            .ListAsync(TestContext.Current.CancellationToken)).ToList());
}

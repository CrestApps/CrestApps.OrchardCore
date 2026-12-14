using System.Collections.Concurrent;
using CrestApps.OrchardCore.AccountingSync;
using CrestApps.OrchardCore.AccountingSync.Core.Services;
using CrestApps.OrchardCore.AccountingSync.Models;
using CrestApps.OrchardCore.AccountingSync.Services;
using CrestApps.OrchardCore.Addresses.Models;
using CrestApps.OrchardCore.Invoicing.Models;
using CrestApps.OrchardCore.Invoicing.Services;
using CrestApps.OrchardCore.Parties.Models;
using CrestApps.OrchardCore.Transactions.Models;
using CrestApps.OrchardCore.Transactions.Services;
using CrestApps.OrchardCore.WorkQueues;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Entities;
using OrchardCore.Environment.Shell;
using OrchardCore.Settings;
using YesSql;

namespace CrestApps.OrchardCore.Psa.IntegrationTests;

/// <summary>
/// The accounting sync on a real tenant and database (WP14-T01): an issued invoice reaches the accounting package once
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
        await Task.WhenAll(checks.Where(check => check is not null).Select(check => Task.Run(() => _host.InTenantAsync(tenant, services => services.GetRequiredService<AccountingSyncProcessor>().RunAsync(check.ItemId, TestContext.Current.CancellationToken)))));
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

    private Task<int> RunDueAsync(PsaTenant tenant)
        => _host.InTenantAsync(tenant, services => services.GetRequiredService<AccountingSyncProcessor>().RunDueAsync(cancellationToken: TestContext.Current.CancellationToken));

    private Task<List<AccountingSyncEntry>> EntriesAsync(PsaTenant tenant)
        => _host.InTenantAsync(tenant, async services => (await services.GetRequiredService<ISession>()
            .Query<AccountingSyncEntry>(collection: AccountingSyncConstants.LogCollectionName)
            .ListAsync(TestContext.Current.CancellationToken)).ToList());
}

/// <summary>
/// The accounting package of the integration tests, registered in every tenant and used only by a tenant whose settings
/// choose it. It keeps what each tenant sent and honors the idempotency key of a create, as the packages do.
/// </summary>
internal sealed class IntegrationAccountingProvider : IAccountingProvider
{
    public const string TechnicalName = "IntegrationBooks";

    private static readonly ConcurrentDictionary<string, Books> _books = new(StringComparer.Ordinal);

    private readonly Books _tenantBooks;

    public IntegrationAccountingProvider(ShellSettings shellSettings)
    {
        _tenantBooks = For(shellSettings.Name);
    }

    public string Name => TechnicalName;

    public string DisplayName => "Integration Books";

    public string WebhookSignatureHeader => null;

    public string WebhookSignatureScheme => AccountingSyncConstants.HmacSha256Base64Scheme;

    public static Books For(string tenantName)
        => _books.GetOrAdd(tenantName, _ => new Books());

    public Task<string> GetNotReadyReasonAsync(CancellationToken cancellationToken = default)
        => Task.FromResult<string>(null);

    public Task<AccountingCallResult> FindOrCreateCustomerAsync(AccountingCustomer customer, CancellationToken cancellationToken = default)
        => Task.FromResult(AccountingCallResult.Success("customer-" + customer.LocalId, customer.Name));

    public Task<AccountingCallResult> FindOrCreateItemAsync(AccountingItem item, CancellationToken cancellationToken = default)
        => Task.FromResult(AccountingCallResult.Success("item-" + item.LocalId, item.Name));

    public async Task<AccountingCallResult> CreateDocumentAsync(AccountingDocument document, CancellationToken cancellationToken = default)
    {
        // A slow package, so racing workers overlap.
        await Task.Delay(20, cancellationToken);

        var id = _tenantBooks.Documents.GetOrAdd(document.IdempotencyKey, key => "ext-" + key);

        return AccountingCallResult.Success(id, document.Number);
    }

    public Task<AccountingCallResult> CreateJournalAsync(AccountingJournal journal, CancellationToken cancellationToken = default)
        => Task.FromResult(AccountingCallResult.Success("journal-" + journal.IdempotencyKey));

    public Task<AccountingPaymentsResult> GetPaymentsAsync(AccountingWebhookChange change, CancellationToken cancellationToken = default)
        => Task.FromResult(AccountingPaymentsResult.Success(_tenantBooks.Payments.TryGetValue(change.ExternalId, out var payment) ? [payment] : []));

    public IReadOnlyList<AccountingWebhookChange> ReadWebhook(string body)
        => [];

    internal sealed class Books
    {
        public ConcurrentDictionary<string, string> Documents { get; } = new(StringComparer.Ordinal);

        public ConcurrentDictionary<string, AccountingPayment> Payments { get; } = new(StringComparer.Ordinal);
    }
}

using System.Collections.Concurrent;
using CrestApps.OrchardCore.AccountingSync;
using CrestApps.OrchardCore.AccountingSync.Models;
using CrestApps.OrchardCore.AccountingSync.Services;
using CrestApps.OrchardCore.Testing;
using OrchardCore.Environment.Shell;

namespace CrestApps.OrchardCore.ProfessionalServices.IntegrationTests;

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
        // Workers that send the same document at once overlap here, as they would in a slow package.
        await _tenantBooks.Races.GetOrAdd(document.IdempotencyKey, _ => new RaceWindow(2, TimeSpan.FromMilliseconds(20))).ArriveAsync(cancellationToken);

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
        public ConcurrentDictionary<string, RaceWindow> Races { get; } = new(StringComparer.Ordinal);

        public ConcurrentDictionary<string, string> Documents { get; } = new(StringComparer.Ordinal);

        public ConcurrentDictionary<string, AccountingPayment> Payments { get; } = new(StringComparer.Ordinal);
    }
}

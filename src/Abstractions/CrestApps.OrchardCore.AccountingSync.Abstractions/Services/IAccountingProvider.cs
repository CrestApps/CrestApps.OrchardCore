using CrestApps.OrchardCore.AccountingSync.Models;

namespace CrestApps.OrchardCore.AccountingSync.Services;

/// <summary>
/// An accounting package the site can keep in step with its billing. A package's feature registers one with
/// <c>AddAccountingProvider</c>; Settings &gt; Integrations &gt; Accounting chooses which one the site uses. The sync
/// calls it from its leased work queue, one call per record, and passes a key with every create so that a call sent twice
/// after a lost answer creates nothing more. A provider never edits a document it created: an issued invoice is only
/// ever created once, a correction goes as a credit note, and an invoice the site voids or replaces is voided.
/// </summary>
public interface IAccountingProvider
{
    /// <summary>
    /// Gets the provider's technical name, such as <c>QuickBooksOnline</c>.
    /// </summary>
    string Name { get; }

    /// <summary>
    /// Gets the name of the accounting package, as people know it.
    /// </summary>
    string DisplayName { get; }

    /// <summary>
    /// Gets the request header that carries the signature of the package's webhooks, or <see langword="null"/> when the
    /// provider takes no webhooks.
    /// </summary>
    string WebhookSignatureHeader { get; }

    /// <summary>
    /// Gets the scheme of the <c>IWebhookSignatureValidator</c> that checks the package's webhooks.
    /// </summary>
    string WebhookSignatureScheme { get; }

    /// <summary>
    /// Returns why the provider can't take calls yet, such as a missing connection or refresh token.
    /// </summary>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    /// <returns>The reason, or <see langword="null"/> when the provider is ready.</returns>
    Task<string> GetNotReadyReasonAsync(CancellationToken cancellationToken = default);

    /// <summary>
    /// Finds the customer at the package by its name, or creates it.
    /// </summary>
    /// <param name="customer">The customer.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    /// <returns>The customer's id at the package, or why it failed.</returns>
    Task<AccountingCallResult> FindOrCreateCustomerAsync(AccountingCustomer customer, CancellationToken cancellationToken = default);

    /// <summary>
    /// Finds the item at the package by its name, or creates it.
    /// </summary>
    /// <param name="item">The item.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    /// <returns>The item's id at the package, or why it failed.</returns>
    Task<AccountingCallResult> FindOrCreateItemAsync(AccountingItem item, CancellationToken cancellationToken = default);

    /// <summary>
    /// Creates an invoice or a credit note at the package, once for its <see cref="AccountingDocument.IdempotencyKey"/>.
    /// </summary>
    /// <param name="document">The document.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    /// <returns>The document's id and number at the package, or why it failed.</returns>
    Task<AccountingCallResult> CreateDocumentAsync(AccountingDocument document, CancellationToken cancellationToken = default);

    /// <summary>
    /// Voids an invoice the sync created at the package, such as one the site voided or replaced, so it no longer counts
    /// in the package's receivables and revenue. Voiding an invoice voided already succeeds. A package that can't void
    /// keeps the default, which refuses, so the sync log shows the invoice to void by hand.
    /// </summary>
    /// <param name="externalId">The invoice's id at the package.</param>
    /// <param name="idempotencyKey">The key that makes the call safe to send twice: the sync log entry's id.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    /// <returns>The invoice's id at the package, or why it was not voided.</returns>
    Task<AccountingCallResult> VoidInvoiceAsync(string externalId, string idempotencyKey, CancellationToken cancellationToken = default)
        => Task.FromResult(AccountingCallResult.Failure($"{DisplayName} invoices can't be voided by the sync: void invoice {externalId} in {DisplayName}.", canRetry: false));

    /// <summary>
    /// Creates a journal entry at the package, once for its <see cref="AccountingJournal.IdempotencyKey"/>.
    /// </summary>
    /// <param name="journal">The journal.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    /// <returns>The journal's id at the package, or why it failed.</returns>
    Task<AccountingCallResult> CreateJournalAsync(AccountingJournal journal, CancellationToken cancellationToken = default);

    /// <summary>
    /// Reads the payments a change is about: the payment itself, or the payments applied to a changed invoice.
    /// </summary>
    /// <param name="change">The change.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    /// <returns>The payments, or why they could not be read.</returns>
    Task<AccountingPaymentsResult> GetPaymentsAsync(AccountingWebhookChange change, CancellationToken cancellationToken = default);

    /// <summary>
    /// Reads the changes a webhook of the package reports. The signature was checked before.
    /// </summary>
    /// <param name="body">The webhook's body.</param>
    /// <returns>The changes the sync acts on; others are left out.</returns>
    IReadOnlyList<AccountingWebhookChange> ReadWebhook(string body);
}

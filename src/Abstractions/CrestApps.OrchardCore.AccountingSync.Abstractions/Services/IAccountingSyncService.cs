using CrestApps.OrchardCore.AccountingSync.Models;

namespace CrestApps.OrchardCore.AccountingSync.Services;

/// <summary>
/// Queues records for the accounting package and runs the sync log's entries. Every method queues at most one entry per
/// record: asking again for a record that has one returns that entry.
/// </summary>
public interface IAccountingSyncService
{
    /// <summary>
    /// Queues the export of an issued invoice, unless it has an entry for the chosen provider already, and sends it right
    /// after the request.
    /// </summary>
    /// <param name="invoiceId">The invoice's id.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    /// <returns>The entry, or <see langword="null"/> when no provider is chosen or the invoice can't be exported.</returns>
    Task<AccountingSyncEntry> ExportInvoiceAsync(string invoiceId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Queues the export of an issued credit note, unless it has an entry already, and sends it right after the request.
    /// </summary>
    /// <param name="creditNoteId">The credit note's id.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    /// <returns>The entry, or <see langword="null"/> when no provider is chosen or the credit note can't be exported.</returns>
    Task<AccountingSyncEntry> ExportCreditNoteAsync(string creditNoteId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Queues the void of an invoice the site voided (or replaced), unless it has a void entry already. The void waits
    /// for the invoice's own export; an invoice that was never sent has nothing to void.
    /// </summary>
    /// <param name="invoiceId">The invoice's id.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    /// <returns>The entry, or <see langword="null"/> when no provider is chosen or the invoice is not void.</returns>
    Task<AccountingSyncEntry> ExportInvoiceVoidAsync(string invoiceId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Queues a check of the payments the accounting package recorded for a change, unless the same change is queued
    /// already. Each payment found is recorded on its invoice once, whatever how many checks find it.
    /// </summary>
    /// <param name="providerName">The provider the change comes from.</param>
    /// <param name="change">The change.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    /// <returns>The entry.</returns>
    Task<AccountingSyncEntry> ImportPaymentsAsync(string providerName, AccountingWebhookChange change, CancellationToken cancellationToken = default);

    /// <summary>
    /// Queues the export of the prepaid usage of the periods that ended, one entry per entitlement and period, when the
    /// settings export it.
    /// </summary>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    /// <returns>How many entries were queued.</returns>
    Task<int> ExportPrepaidUsageAsync(CancellationToken cancellationToken = default);

    /// <summary>
    /// Queues the issued invoices, credit notes and voids in range that have no entry yet, such as those issued while the
    /// sync was off, before the day documents are sent from was moved back, or whose request stopped before it queued them.
    /// At most <see cref="AccountingSyncConstants.MaxMissedDocumentsPerRun"/> are queued at once, oldest first; the next call
    /// goes on with the rest.
    /// </summary>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>How many documents were queued.</returns>
    Task<int> QueueMissedDocumentsAsync(CancellationToken cancellationToken = default);

    /// <summary>
    /// Makes a failed or waiting entry due now, with its attempts counted again from zero.
    /// </summary>
    /// <param name="entryId">The entry's id.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    /// <returns>Whether the entry was put back in the queue; a completed entry is not.</returns>
    Task<bool> RetryAsync(string entryId, CancellationToken cancellationToken = default);
}

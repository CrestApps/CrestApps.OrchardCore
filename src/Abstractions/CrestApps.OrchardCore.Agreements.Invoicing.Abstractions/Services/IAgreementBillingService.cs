using CrestApps.OrchardCore.Agreements.Invoicing.Models;

namespace CrestApps.OrchardCore.Agreements.Invoicing.Services;

/// <summary>
/// Bills agreements: their recurring lines through recurring plans, and their overage, milestones, top-ups and part
/// periods on invoices of their own. Every method may be called again at any time, by several callers at once; each
/// charge is billed once. Call them after your own changes are committed: they work in units of work of their own.
/// </summary>
public interface IAgreementBillingService
{
    /// <summary>
    /// Creates the billing of an agreement that was just activated, such as one made from an accepted estimate, and bills
    /// what is due. Without it, billing starts on its own with the activation. Calling it again bills nothing more. The
    /// way of collecting it is told counts from then on, also over the agreement's <see cref="AgreementBillingTerms"/>. To
    /// have the very first invoice collected as agreed, put those on the agreement before it is activated.
    /// </summary>
    /// <param name="agreementId">The agreement, active.</param>
    /// <param name="start">How to bill it, or <see langword="null"/> for the agreement's own terms.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>What was billed of it, or why it couldn't be started.</returns>
    Task<AgreementBillingResult> StartAsync(string agreementId, AgreementBillingStart start = null, CancellationToken cancellationToken = default);

    /// <summary>
    /// Brings the billing of an agreement up to date: its plans follow its state and terms, what is due is invoiced, unused
    /// days are credited and its payment is checked.
    /// </summary>
    /// <param name="agreementId">The agreement.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>What was billed of it, or why it couldn't be brought up to date.</returns>
    Task<AgreementBillingResult> SyncAsync(string agreementId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Bills again what a void invoice of an agreement billed, as it comes to now. Nothing does so by itself, because an
    /// invoice may be voided to let the amount go. Asking again bills nothing more.
    /// </summary>
    /// <param name="agreementId">The agreement.</param>
    /// <param name="invoiceId">The void invoice, which no revision took the place of.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>What was billed of it, or why it couldn't be billed again.</returns>
    Task<AgreementBillingResult> BillAgainAsync(string agreementId, string invoiceId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Lists the agreements <see cref="SyncDueAsync"/> looks at: those that aren't settled, and the active ones whose billing
    /// hasn't started.
    /// </summary>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>The agreements' ids.</returns>
    Task<IReadOnlyList<string>> ListOpenAsync(CancellationToken cancellationToken = default);

    /// <summary>
    /// Brings every agreement that isn't settled up to date, and starts the billing of the active ones that have none.
    /// </summary>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>How many were looked at.</returns>
    Task<int> SyncDueAsync(CancellationToken cancellationToken = default);

    /// <summary>
    /// Finds what was billed of an agreement.
    /// </summary>
    /// <param name="agreementId">The agreement.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>The record, or <see langword="null"/> when its billing hasn't started.</returns>
    Task<AgreementBillingRecord> FindAsync(string agreementId, CancellationToken cancellationToken = default);
}

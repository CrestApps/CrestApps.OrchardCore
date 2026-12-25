using CrestApps.OrchardCore.AccountingSync.Models;

namespace CrestApps.OrchardCore.AccountingSync.Services;

/// <summary>
/// Hears what the accounting sync did, after it is saved: workflows react through it. Every member has a default that does
/// nothing.
/// </summary>
public interface IAccountingSyncObserver
{
    /// <summary>
    /// Called after an entry was done: a document exported, payments imported or prepaid usage released.
    /// </summary>
    /// <param name="entry">The entry.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    /// <returns>A task.</returns>
    Task CompletedAsync(AccountingSyncEntry entry, CancellationToken cancellationToken = default)
        => Task.CompletedTask;

    /// <summary>
    /// Called after a payment the accounting package recorded was recorded on one of the site's invoices.
    /// </summary>
    /// <param name="entry">The entry of the check that found it.</param>
    /// <param name="payment">The payment.</param>
    /// <param name="invoiceId">The invoice it was recorded on.</param>
    /// <param name="amount">The amount recorded.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    /// <returns>A task.</returns>
    Task PaymentImportedAsync(AccountingSyncEntry entry, AccountingPayment payment, string invoiceId, decimal amount, CancellationToken cancellationToken = default)
        => Task.CompletedTask;

    /// <summary>
    /// Called after an entry was given up: its attempts ran out or the package refused it.
    /// </summary>
    /// <param name="entry">The entry, with its error.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    /// <returns>A task.</returns>
    Task FailedAsync(AccountingSyncEntry entry, CancellationToken cancellationToken = default)
        => Task.CompletedTask;
}

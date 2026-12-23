using CrestApps.OrchardCore.Agreements.Invoicing.Models;
using CrestApps.OrchardCore.Agreements.Models;

namespace CrestApps.OrchardCore.Agreements.Invoicing.Services;

/// <summary>
/// Hears about the payment of agreements, once the change is saved, in a scope of its own. Each is told at least once: a
/// site that stops in between tells it again, so an observer does nothing the second time.
/// </summary>
public interface IAgreementBillingObserver
{
    /// <summary>
    /// The agreement is to be charged automatically, but its account has no default payment method. Its invoices are still
    /// issued, and sent to be paid by hand.
    /// </summary>
    /// <param name="agreement">The agreement.</param>
    /// <param name="billing">What was billed of it.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>A task.</returns>
    Task OnPaymentSetupMissingAsync(Agreement agreement, AgreementBillingRecord billing, CancellationToken cancellationToken = default)
        => Task.CompletedTask;

    /// <summary>
    /// The payment method that was missing was added, and can be charged. An agreement that no longer needs one, because it
    /// is collected by hand or ended with everything paid, isn't told.
    /// </summary>
    /// <param name="agreement">The agreement.</param>
    /// <param name="billing">What was billed of it.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>A task.</returns>
    Task OnPaymentSetupCompletedAsync(Agreement agreement, AgreementBillingRecord billing, CancellationToken cancellationToken = default)
        => Task.CompletedTask;

    /// <summary>
    /// The agreement fell behind: one of its invoices is overdue and none was before.
    /// </summary>
    /// <param name="agreement">The agreement.</param>
    /// <param name="billing">What was billed of it.</param>
    /// <param name="invoiceId">The invoice.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>A task.</returns>
    Task OnOverdueAsync(Agreement agreement, AgreementBillingRecord billing, string invoiceId, CancellationToken cancellationToken = default)
        => Task.CompletedTask;

    /// <summary>
    /// None of the agreement's invoices is overdue any more. <see cref="AgreementBillingRecord.OverdueEndedUnpaid"/> tells
    /// whether they were paid: an invoice that is voided, credited or written off is no longer overdue either.
    /// </summary>
    /// <param name="agreement">The agreement.</param>
    /// <param name="billing">What was billed of it.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>A task.</returns>
    Task OnPaymentsCurrentAsync(Agreement agreement, AgreementBillingRecord billing, CancellationToken cancellationToken = default)
        => Task.CompletedTask;
}

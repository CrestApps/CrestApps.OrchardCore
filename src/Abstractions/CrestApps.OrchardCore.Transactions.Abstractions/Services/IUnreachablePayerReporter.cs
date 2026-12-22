using CrestApps.OrchardCore.Transactions.Models;

namespace CrestApps.OrchardCore.Transactions.Services;

/// <summary>
/// Tells staff that a notice about a payment an account owes, or made, reached nobody because there is nobody to send it
/// to. Call it after a notice was not delivered.
/// </summary>
public interface IUnreachablePayerReporter
{
    /// <summary>
    /// Records a <see cref="PaymentIssueKinds.PayerNotTold"/> payment issue and a note on the transaction, once per
    /// transaction, when an account is its payer, the account has no billing contact, and its buyer can't be reached
    /// either. It does nothing when somebody could be told, such as when the e-mail service failed. The transaction is
    /// updated; the caller's unit of work saves it with the issue.
    /// </summary>
    /// <param name="transaction">The transaction the notice was about, as the current scope loaded it.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    /// <returns><see langword="true"/> when it was recorded now.</returns>
    Task<bool> ReportAsync(Transaction transaction, CancellationToken cancellationToken = default);
}

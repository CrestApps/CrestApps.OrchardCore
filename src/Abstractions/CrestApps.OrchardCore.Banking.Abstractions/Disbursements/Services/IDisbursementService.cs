using CrestApps.OrchardCore.Banking.Disbursements.Models;
using CrestApps.OrchardCore.SourceAccess;

namespace CrestApps.OrchardCore.Banking.Disbursements.Services;

/// <summary>
/// The rules of disbursements: idempotent recording, batches, release through a provider, the status table, returns and
/// change notices, and who is told. It checks no permission; the caller does.
/// </summary>
public interface IDisbursementService
{
    /// <summary>
    /// Gets the providers the enabled features registered.
    /// </summary>
    IReadOnlyList<IDisbursementProvider> Providers { get; }

    /// <summary>
    /// Records a disbursement, or returns the one its idempotency key already gave. The key is the attempt: asking
    /// again with it and the same payee, amount, method and destination gives the same disbursement; asking with it and
    /// anything else is refused; and once that disbursement failed, was cancelled, returned or reversed, a new attempt
    /// needs a new key, and asking with the old one says so.
    /// </summary>
    /// <param name="request">What to pay.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>The disbursement, or why it was refused.</returns>
    Task<DisbursementResult> CreateAsync(DisbursementRequest request, CancellationToken cancellationToken = default);

    /// <summary>
    /// Cancels a disbursement that was not sent yet.
    /// </summary>
    /// <param name="disbursement">The disbursement.</param>
    /// <param name="reason">Why.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns><see langword="false"/> when it can't be cancelled.</returns>
    Task<bool> CancelAsync(Disbursement disbursement, string reason, CancellationToken cancellationToken = default);

    /// <summary>
    /// Puts pending disbursements of one source account and one provider's method in a new batch.
    /// </summary>
    /// <param name="providerName">The provider.</param>
    /// <param name="disbursementIds">The disbursements.</param>
    /// <param name="effectiveDate">The date the money should arrive.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>The batch, and why some disbursements were left out.</returns>
    Task<(DisbursementBatch Batch, IReadOnlyList<string> Problems)> CreateBatchAsync(string providerName, IEnumerable<string> disbursementIds, DateOnly effectiveDate, CancellationToken cancellationToken = default);

    /// <summary>
    /// Releases a batch to its provider: the file is written and stored, the checks issued, or the payouts sent.
    /// </summary>
    /// <param name="batch">The batch.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>Why it could not be released; empty when it was.</returns>
    Task<IReadOnlyList<string>> ReleaseBatchAsync(DisbursementBatch batch, CancellationToken cancellationToken = default);

    /// <summary>
    /// Cancels an open batch; its disbursements go back to pending.
    /// </summary>
    /// <param name="batch">The batch.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns><see langword="false"/> when it was already released.</returns>
    Task<bool> CancelBatchAsync(DisbursementBatch batch, CancellationToken cancellationToken = default);

    /// <summary>
    /// Records that the submitted disbursements of a released batch settled, and saves it with what the caller changed
    /// before: records the caller read before the call must be read again to change them. Nothing settles while
    /// the provider has a reason (<see cref="IDisbursementProvider.CheckSettleAsync"/>) or something else is changing the
    /// batch or its bank file. Disbursements the provider holds back (<see cref="IDisbursementProvider.ListHeldAsync"/>)
    /// stay submitted, and the batch stays released until they are settled.
    /// </summary>
    /// <param name="batch">The batch.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>How many disbursements settled.</returns>
    Task<int> SettleBatchAsync(DisbursementBatch batch, CancellationToken cancellationToken = default);

    /// <summary>
    /// Checks whether a released batch may be recorded as paid. It may not while its provider says that the money can't
    /// have moved (<see cref="IDisbursementProvider.CheckSettleAsync"/>), or while the feature that sends it is off, since
    /// then nobody knows.
    /// </summary>
    /// <param name="batch">The batch.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>Why the batch can't be recorded as paid, or <see langword="null"/>.</returns>
    Task<string> CheckSettleAsync(DisbursementBatch batch, CancellationToken cancellationToken = default);

    /// <summary>
    /// Settles every released batch whose money had a number of days to come back, such as from a workflow on a timer once
    /// the bank's return window has passed. The days count from the latest of the day the money arrives, the release and
    /// the day the batch went to the bank. A batch for which <see cref="CheckSettleAsync"/> gives a reason is left as it is.
    /// </summary>
    /// <param name="ageInDays">How many days must have passed, 1 or more.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>How many disbursements settled.</returns>
    Task<int> SettleReleasedBatchesAsync(int ageInDays, CancellationToken cancellationToken = default);

    /// <summary>
    /// Records that a disbursement settled.
    /// </summary>
    /// <param name="disbursement">The disbursement.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns><see langword="false"/> when the move is not allowed.</returns>
    Task<bool> MarkSettledAsync(Disbursement disbursement, CancellationToken cancellationToken = default);

    /// <summary>
    /// Records that a disbursement failed or was returned.
    /// </summary>
    /// <param name="disbursement">The disbursement.</param>
    /// <param name="status"><see cref="DisbursementStatus.Returned"/>, <see cref="DisbursementStatus.Failed"/>, <see cref="DisbursementStatus.Canceled"/> or <see cref="DisbursementStatus.Reversed"/>.</param>
    /// <param name="code">The return or failure code.</param>
    /// <param name="reason">Why.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns><see langword="false"/> when the move is not allowed.</returns>
    Task<bool> MarkClosedAsync(Disbursement disbursement, DisbursementStatus status, string code, string reason, CancellationToken cancellationToken = default);

    /// <summary>
    /// Batches pending disbursements with the entry description a bank file prints for them, such as PAYROLL.
    /// </summary>
    /// <param name="providerName">The provider that sends the batch.</param>
    /// <param name="disbursementIds">The disbursements, in the order they are sent.</param>
    /// <param name="effectiveDate">The day the money should arrive: today or later.</param>
    /// <param name="entryDescription">The entry description, or <see langword="null"/> for the bank account's own.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>The batch, or <see langword="null"/>, and what was left out and why.</returns>
    Task<(DisbursementBatch Batch, IReadOnlyList<string> Problems)> CreateBatchAsync(string providerName, IEnumerable<string> disbursementIds, DateOnly effectiveDate, string entryDescription, CancellationToken cancellationToken = default);

    /// <summary>
    /// Records that the bank refused what a batch sent, or that it was never sent: no money moved. Its disbursements
    /// fail, those already taken as paid are returned, and the batch is cancelled. Paying them again needs new
    /// disbursements.
    /// </summary>
    /// <param name="batch">The batch.</param>
    /// <param name="reason">Why.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns><see langword="false"/> when the batch was not sent.</returns>
    Task<bool> RejectBatchAsync(DisbursementBatch batch, string reason, CancellationToken cancellationToken = default);

    /// <summary>
    /// Records that a person takes the file of a batch, before it is given out, so nobody uploads it twice unwarned.
    /// </summary>
    /// <param name="batch">The batch.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns><see langword="false"/> when the batch has no file to give out, or something else is changing it.</returns>
    Task<bool> RecordDownloadAsync(DisbursementBatch batch, CancellationToken cancellationToken = default);

    /// <summary>
    /// Records that a person sent the file of a released batch to the bank. Only for a provider whose files people send
    /// (<see cref="IDisbursementProvider.IsSentByHand"/>); the batch can be settled after it.
    /// </summary>
    /// <param name="batch">The batch.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns><see langword="false"/> when it can't be recorded, such as when it was before.</returns>
    Task<bool> MarkBatchSentAsync(DisbursementBatch batch, CancellationToken cancellationToken = default);

    /// <summary>
    /// Reopens a batch left <see cref="DisbursementBatchStatus.Releasing"/>, once someone checked with the provider that
    /// nothing was sent. The next release sends it again.
    /// </summary>
    /// <param name="batch">The batch.</param>
    /// <param name="reason">What was checked.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns><see langword="false"/> when the batch is not being released.</returns>
    Task<bool> ReopenReleasingBatchAsync(DisbursementBatch batch, string reason, CancellationToken cancellationToken = default);
}

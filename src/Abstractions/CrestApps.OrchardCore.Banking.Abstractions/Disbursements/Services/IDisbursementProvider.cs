using CrestApps.OrchardCore.Banking.Disbursements.Models;
using CrestApps.OrchardCore.Banking.Models;
using Microsoft.Extensions.Localization;
using OrchardCore.Security.Permissions;

namespace CrestApps.OrchardCore.Banking.Disbursements.Services;

/// <summary>
/// Sends a batch of disbursements one way: a bank file, checks, a payment provider's payouts, or by hand. Register one
/// with <see cref="DisbursementsServiceCollectionExtensions.AddDisbursementProvider{TProvider}"/>.
/// </summary>
/// <remarks>
/// <see cref="SubmitAsync"/> is called once per batch: the batch is persisted as Releasing before the call, so a
/// provider that talks to an API uses the batch id (or each disbursement's idempotency key) as its idempotency key.
/// </remarks>
public interface IDisbursementProvider
{
    /// <summary>
    /// Gets the provider's name, stored on the batches and disbursements it sends.
    /// </summary>
    string Name { get; }

    /// <summary>
    /// Gets the name shown to the person who chooses how to pay.
    /// </summary>
    LocalizedString DisplayName { get; }

    /// <summary>
    /// Gets the method of the disbursements the provider sends, from <see cref="DisbursementsConstants.Methods"/>.
    /// </summary>
    string Method { get; }

    /// <summary>
    /// Gets a value indicating whether a person records the disbursements the bank returned and the batches it refused,
    /// because no file or notice tells the provider.
    /// </summary>
    bool RecordsReturnsByHand => false;

    /// <summary>
    /// Gets a value indicating whether the provider sends money from one of the business's bank accounts to the payee's, so
    /// a disbursement needs both.
    /// </summary>
    bool SendsToBankAccounts => Method == DisbursementsConstants.Methods.Ach;

    /// <summary>
    /// Gets a value indicating whether a person sends the batch's file to the bank and records it on the batch.
    /// </summary>
    bool IsSentByHand => false;

    /// <summary>
    /// Gets the permission a person needs to download the batch's file besides managing disbursements, or
    /// <see langword="null"/> when the file holds nothing sensitive.
    /// </summary>
    Permission DownloadPermission => null;

    /// <summary>
    /// Returns whether the provider can send money from one of the business's bank accounts, by its country and currency.
    /// </summary>
    /// <param name="account">The account.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns><see langword="true"/> when it can.</returns>
    Task<bool> CanSendFromAsync(BankAccount account, CancellationToken cancellationToken = default)
        => Task.FromResult(true);

    /// <summary>
    /// Gets the first day after a day a batch can arrive, such as the next day banks are open.
    /// </summary>
    /// <param name="bankAccountId">The business's bank account the money leaves from, if any.</param>
    /// <param name="day">The day.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>The day.</returns>
    Task<DateOnly> GetNextArrivalDateAsync(string bankAccountId, DateOnly day, CancellationToken cancellationToken = default)
        => Task.FromResult(day.AddDays(1));

    /// <summary>
    /// Sends a batch.
    /// </summary>
    /// <param name="batch">The batch.</param>
    /// <param name="disbursements">The batch's disbursements.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>What the provider did.</returns>
    Task<DisbursementSubmitResult> SubmitAsync(DisbursementBatch batch, IReadOnlyList<Disbursement> disbursements, CancellationToken cancellationToken = default);

    /// <summary>
    /// Checks a batch before it is made, so a batch the provider can't send, such as one that arrives on a day banks are
    /// closed, is refused while the person can still change it.
    /// </summary>
    /// <param name="batch">The batch, not saved yet.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>Why the batch can't be made; empty when it can.</returns>
    Task<IReadOnlyList<string>> CheckBatchAsync(DisbursementBatch batch, CancellationToken cancellationToken = default)
        => Task.FromResult<IReadOnlyList<string>>([]);

    /// <summary>
    /// Checks whether a released batch may be recorded as paid. A provider that knows the money can't have moved, such as
    /// one whose bank file was not sent yet, says why, and one that sends later than the release says when it did.
    /// </summary>
    /// <param name="batch">The batch.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>What the provider knows.</returns>
    Task<DisbursementSettleCheck> CheckSettleAsync(DisbursementBatch batch, CancellationToken cancellationToken = default)
        => Task.FromResult(new DisbursementSettleCheck());

    /// <summary>
    /// Finds the submitted disbursements of a batch that must not be recorded as paid yet, though the rest of the batch
    /// may be, such as those a return that waits for a person names.
    /// </summary>
    /// <param name="batch">The batch.</param>
    /// <param name="disbursements">The batch's submitted disbursements.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>The ids of the disbursements to leave as they are.</returns>
    Task<IReadOnlyCollection<string>> ListHeldAsync(DisbursementBatch batch, IReadOnlyList<Disbursement> disbursements, CancellationToken cancellationToken = default)
        => Task.FromResult<IReadOnlyCollection<string>>([]);
}

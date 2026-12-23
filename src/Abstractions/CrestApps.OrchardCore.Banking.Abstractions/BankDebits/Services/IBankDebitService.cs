using CrestApps.OrchardCore.Banking.BankDebits.Models;

namespace CrestApps.OrchardCore.Banking.BankDebits.Services;

/// <summary>
/// Collects money from bank accounts: a debit is made once per key, checked against the account and the authorization when
/// it is made and again when it goes in a bank file, and ends in one state whatever the bank answers and when.
/// </summary>
public interface IBankDebitService
{
    /// <summary>
    /// Says why a debit can't be made, without making it or counting it.
    /// </summary>
    /// <param name="request">The debit asked for.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>A result without a debit; without errors when it can be made.</returns>
    Task<BankDebitResult> CheckAsync(BankDebitRequest request, CancellationToken cancellationToken = default);

    /// <summary>
    /// Makes a debit, or returns the one the key already has. It saves the unit of work.
    /// </summary>
    /// <param name="request">The debit.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    Task<BankDebitResult> CreateAsync(BankDebitRequest request, CancellationToken cancellationToken = default);

    /// <summary>
    /// Finds a debit.
    /// </summary>
    /// <param name="id">Its identifier.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    Task<BankDebit> FindAsync(string id, CancellationToken cancellationToken = default);

    /// <summary>
    /// Finds the debit of a key.
    /// </summary>
    /// <param name="idempotencyKey">The key it was asked for with.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    Task<BankDebit> FindByKeyAsync(string idempotencyKey, CancellationToken cancellationToken = default);

    /// <summary>
    /// Ends a debit that is in no bank file. One the bank returned before, which waits to be presented again, ends as returned
    /// with the bank's code. Any other is left as it is, because the bank may have it. It saves the unit of work.
    /// </summary>
    /// <param name="id">The debit.</param>
    /// <param name="reason">Why.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>Whether it takes nothing any more, also when it was canceled before.</returns>
    Task<bool> CancelAsync(string id, string reason, CancellationToken cancellationToken = default);

    /// <summary>
    /// Makes one bank file of the debits that wait, each checked again. It saves the unit of work.
    /// </summary>
    /// <param name="request">Who collects, when and which debits.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    Task<BankDebitFileResult> CreateFileAsync(BankDebitFileRequest request, CancellationToken cancellationToken = default);

    /// <summary>
    /// Moves the sent debits along the days, clears those whose clearing time passed without a return, and stops those
    /// whose account or authorization no longer allows them while their bank file is still here.
    /// </summary>
    /// <param name="cancellationToken">The cancellation token.</param>
    Task<BankDebitAdvanceResult> AdvanceAsync(CancellationToken cancellationToken = default);

    /// <summary>
    /// Stops the open debits of an account or of an authorization that no longer allows them. Those that wait end; a bank
    /// file that did not leave the site is rejected and its other debits wait for another one; for one the bank may have, a
    /// person is asked to call the bank.
    /// </summary>
    /// <param name="bankAccountId">The account, or <see langword="null"/>.</param>
    /// <param name="authorizationId">The authorization, or <see langword="null"/>.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>How many were stopped.</returns>
    Task<int> StopAsync(string bankAccountId, string authorizationId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Records that a person dealt with a debit that needed one.
    /// </summary>
    /// <param name="id">The debit.</param>
    /// <param name="note">What they did.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    Task<bool> ReviewAsync(string id, string note, CancellationToken cancellationToken = default);

    /// <summary>
    /// Returns whether the bank sent something back about a debit that waits for a person, so nobody knows yet whether its
    /// money stays.
    /// </summary>
    /// <param name="debit">The debit.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    Task<bool> IsHeldAsync(BankDebit debit, CancellationToken cancellationToken = default);
}

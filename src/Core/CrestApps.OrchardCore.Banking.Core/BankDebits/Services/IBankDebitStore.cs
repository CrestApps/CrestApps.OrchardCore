using CrestApps.Core.Services;
using CrestApps.OrchardCore.Banking.BankDebits.Models;
using CrestApps.OrchardCore.Records;

namespace CrestApps.OrchardCore.Banking.BankDebits.Core.Services;

/// <summary>
/// The bank debits. Saving a copy another request changed meanwhile fails.
/// </summary>
public interface IBankDebitStore : ICatalog<BankDebit>
{
    /// <summary>
    /// Reads a debit from the database, also when the unit of work read it before.
    /// </summary>
    /// <param name="id">The debit.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    Task<BankDebit> ReloadAsync(string id, CancellationToken cancellationToken = default);

    /// <summary>
    /// Finds the debit of a key.
    /// </summary>
    /// <param name="idempotencyKey">The key.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    Task<BankDebit> FindByKeyAsync(string idempotencyKey, CancellationToken cancellationToken = default);

    /// <summary>
    /// Finds the open debit of a record.
    /// </summary>
    /// <param name="source">The record.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    Task<BankDebit> FindOpenAsync(RecordRef source, CancellationToken cancellationToken = default);

    /// <summary>
    /// Lists the debits of an account or an authorization that the bank returned for a reason that stops further ones.
    /// </summary>
    /// <param name="bankAccountId">The account.</param>
    /// <param name="authorizationId">The authorization, or <see langword="null"/>.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    Task<IReadOnlyList<BankDebit>> ListStoppingAsync(string bankAccountId, string authorizationId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Lists the open debits of an account or of an authorization.
    /// </summary>
    /// <param name="bankAccountId">The account, or <see langword="null"/>.</param>
    /// <param name="authorizationId">The authorization, or <see langword="null"/>.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    Task<IReadOnlyList<string>> ListOpenIdsAsync(string bankAccountId, string authorizationId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Lists the debits with a status that are due on a day or before, the oldest first.
    /// </summary>
    /// <param name="status">The status.</param>
    /// <param name="day">The day, or <see langword="null"/> for all of them.</param>
    /// <param name="take">How many at most.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    Task<IReadOnlyList<BankDebit>> ListDueAsync(BankDebitStatus status, DateOnly? day, int take, CancellationToken cancellationToken = default);

    /// <summary>
    /// Lists the debits whose current presentment is in a bank file.
    /// </summary>
    /// <param name="fileId">The file.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    Task<IReadOnlyList<BankDebit>> ListByFileAsync(string fileId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Returns whether any debit was made on an account.
    /// </summary>
    /// <param name="bankAccountId">The account.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    Task<bool> UsesBankAccountAsync(string bankAccountId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Lists a page of debits, the newest first.
    /// </summary>
    /// <param name="query">What to show.</param>
    /// <param name="skip">How many to skip.</param>
    /// <param name="take">How many to return.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    Task<(int Count, IReadOnlyList<BankDebit> Debits)> ListPageAsync(BankDebitQuery query, int skip, int take, CancellationToken cancellationToken = default);
}

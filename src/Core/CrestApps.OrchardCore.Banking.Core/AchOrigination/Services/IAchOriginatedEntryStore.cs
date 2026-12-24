using CrestApps.Core.Services;
using CrestApps.OrchardCore.Banking.AchOrigination.Models;

namespace CrestApps.OrchardCore.Banking.AchOrigination.Core.Services;

/// <summary>
/// Stores the entries of bank files.
/// </summary>
public interface IAchOriginatedEntryStore : ICatalog<AchOriginatedEntry>
{
    /// <summary>
    /// Lists the entries with a trace number. There is one, unless two files were made outside the register.
    /// </summary>
    /// <param name="traceNumber">The trace number.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>The entries.</returns>
    Task<IReadOnlyList<AchOriginatedEntry>> ListByTraceNumberAsync(string traceNumber, CancellationToken cancellationToken = default);

    /// <summary>
    /// Lists the entries of a file, in the file's order.
    /// </summary>
    /// <param name="fileId">The file.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>The entries.</returns>
    Task<IReadOnlyList<AchOriginatedEntry>> ListByFileAsync(string fileId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Lists the ids of the files that hold entries with some trace numbers. It reads the index only, so the entries are
    /// read fresh once the files are locked.
    /// </summary>
    /// <param name="traceNumbers">The trace numbers.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>The ids, each once.</returns>
    Task<IReadOnlyList<string>> ListFileIdsAsync(IReadOnlyCollection<string> traceNumbers, CancellationToken cancellationToken = default);

    /// <summary>
    /// Lists the entries of records that are in a file that was not rejected.
    /// </summary>
    /// <param name="ownerKind">The kind of record.</param>
    /// <param name="ownerIds">The ids of the records.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>The entries.</returns>
    Task<IReadOnlyList<AchOriginatedEntry>> ListSentAsync(string ownerKind, IReadOnlyCollection<string> ownerIds, CancellationToken cancellationToken = default);

    /// <summary>
    /// Returns whether an entry was sent to a bank account.
    /// </summary>
    /// <param name="bankAccountId">The bank account.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns><see langword="true"/> when one was.</returns>
    Task<bool> UsesBankAccountAsync(string bankAccountId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Counts entries for the return rates.
    /// </summary>
    /// <param name="query">What to count.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>How many there are.</returns>
    Task<int> CountAsync(AchEntryCountQuery query, CancellationToken cancellationToken = default);
}

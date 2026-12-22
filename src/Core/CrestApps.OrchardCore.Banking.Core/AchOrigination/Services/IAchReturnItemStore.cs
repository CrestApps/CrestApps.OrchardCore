using CrestApps.Core.Services;
using CrestApps.OrchardCore.Banking.AchOrigination.Models;

namespace CrestApps.OrchardCore.Banking.AchOrigination.Core.Services;

/// <summary>
/// Stores returns and notices of change.
/// </summary>
public interface IAchReturnItemStore : ICatalog<AchReturnItem>
{
    /// <summary>
    /// Finds one as the database has it now, not as this unit of work read it before.
    /// </summary>
    /// <param name="id">The id.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>The return or notice, or <see langword="null"/>.</returns>
    Task<AchReturnItem> ReloadAsync(string id, CancellationToken cancellationToken = default);

    /// <summary>
    /// Lists those of one kind and code about an entry.
    /// </summary>
    /// <param name="kind">What the bank sent back.</param>
    /// <param name="traceNumber">The entry's trace number.</param>
    /// <param name="code">The return or change code.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>The returns or notices.</returns>
    Task<IReadOnlyList<AchReturnItem>> ListAboutAsync(AchReturnItemKind kind, string traceNumber, string code, CancellationToken cancellationToken = default);

    /// <summary>
    /// Lists what the bank sent back with any of some trace numbers.
    /// </summary>
    /// <param name="traceNumbers">The trace numbers.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>The returns and notices.</returns>
    Task<IReadOnlyList<AchReturnItem>> ListByTraceNumbersAsync(IReadOnlyCollection<string> traceNumbers, CancellationToken cancellationToken = default);

    /// <summary>
    /// Returns whether the bank sent back anything that proves it processed a file, whatever a person did with it since.
    /// </summary>
    /// <param name="fileId">The file's id.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns><see langword="true"/> when it did.</returns>
    Task<bool> HasForFileAsync(string fileId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Lists the ids of the notices of change that wait to be applied, oldest first.
    /// </summary>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>The ids.</returns>
    Task<IReadOnlyList<string>> ListPendingIdsAsync(CancellationToken cancellationToken = default);

    /// <summary>
    /// Reads a page, newest first: only those the query's access filter allows.
    /// </summary>
    /// <param name="query">What the page shows.</param>
    /// <param name="skip">How many to skip.</param>
    /// <param name="take">How many to read.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>The number that match and the page.</returns>
    Task<(int Count, IReadOnlyList<AchReturnItem> Items)> ListPageAsync(AchReturnItemQuery query, int skip, int take, CancellationToken cancellationToken = default);
}

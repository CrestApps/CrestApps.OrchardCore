namespace CrestApps.OrchardCore.AccountingSync.Services;

/// <summary>
/// Looks up the records of an accounting package, so the admin picks a customer, an item or a tax code from the
/// package instead of typing its id. An <see cref="IAccountingProvider"/> implements it when the package can be
/// searched; the settings and mapping pages fall back to typed ids when it does not.
/// </summary>
public interface IAccountingRecordSearch
{
    /// <summary>
    /// Finds records of one kind in the package.
    /// </summary>
    /// <param name="kind">The kind of record, one of <see cref="AccountingSyncConstants.MappingKinds"/>.</param>
    /// <param name="query">Words of the record's name; empty for the first records.</param>
    /// <param name="count">How many to return at most.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>The records found, or an empty list when the package can't be reached or has no such kind.</returns>
    Task<IReadOnlyList<AccountingRecordOption>> SearchAsync(string kind, string query, int count, CancellationToken cancellationToken = default);
}

/// <summary>
/// A record of the accounting package, as a choice.
/// </summary>
/// <param name="Id">The id the sync sends for the record.</param>
/// <param name="Name">The record's name in the package.</param>
public sealed record AccountingRecordOption(string Id, string Name);

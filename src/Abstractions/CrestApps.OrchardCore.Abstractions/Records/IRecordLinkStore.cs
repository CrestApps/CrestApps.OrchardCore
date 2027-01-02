namespace CrestApps.OrchardCore.Records;

/// <summary>
/// Keeps record links, with no permission check, for the site's own writes and reads: a migration copying links, a
/// recipe or deployment step, or a module that already checked the person (a ticket's links, written beside its own
/// list). People link through <see cref="IRecordLinkService"/>. The writes join the caller's unit of work.
/// </summary>
public interface IRecordLinkStore
{
    /// <summary>
    /// Finds the link between two records with a kind, made in either direction.
    /// </summary>
    /// <param name="from">The record the kind is read from.</param>
    /// <param name="to">The other record.</param>
    /// <param name="kind">The kind, read from <paramref name="from"/>.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>The link, or <see langword="null"/>.</returns>
    Task<RecordLink> FindAsync(RecordRef from, RecordRef to, string kind, CancellationToken cancellationToken = default);

    /// <summary>
    /// Lists the links made on a record and the links made to it.
    /// </summary>
    /// <param name="record">The record.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>The links, oldest first.</returns>
    Task<IReadOnlyList<RecordLink>> ListAsync(RecordRef record, CancellationToken cancellationToken = default);

    /// <summary>
    /// Lists the links of a kind made to records of a record kind, such as every <c>Problem</c> link to a ticket, or the
    /// ones to one record when <paramref name="toId"/> is given.
    /// </summary>
    /// <param name="toKind">The record kind of <see cref="RecordLink.To"/>.</param>
    /// <param name="toId">The record id of <see cref="RecordLink.To"/>, or <see langword="null"/> for every record.</param>
    /// <param name="kind">The link kind.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>The links.</returns>
    Task<IReadOnlyList<RecordLink>> ListToAsync(string toKind, string toId, string kind, CancellationToken cancellationToken = default);

    /// <summary>
    /// Stores a new link, unless the same link already exists in either direction.
    /// </summary>
    /// <param name="link">The link.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>The link stored, or the one that already existed, and whether it is new.</returns>
    Task<(RecordLink Link, bool Created)> AddAsync(RecordLink link, CancellationToken cancellationToken = default);

    /// <summary>
    /// Removes a link.
    /// </summary>
    /// <param name="link">The link.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>A task.</returns>
    Task RemoveAsync(RecordLink link, CancellationToken cancellationToken = default);

    /// <summary>
    /// Reads links a page at a time in the order they were stored, for an export.
    /// </summary>
    /// <param name="skip">How many links to skip.</param>
    /// <param name="take">How many to read.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>The links.</returns>
    Task<IReadOnlyList<RecordLink>> ListPageAsync(int skip, int take, CancellationToken cancellationToken = default);
}

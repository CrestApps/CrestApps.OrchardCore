using CrestApps.Core.Services;
using CrestApps.OrchardCore.Banking.AchOrigination.Models;

namespace CrestApps.OrchardCore.Banking.AchOrigination.Core.Services;

/// <summary>
/// Stores the register of bank files.
/// </summary>
public interface IAchOriginatedFileStore : ICatalog<AchOriginatedFile>
{
    /// <summary>
    /// Finds a file as the database has it now, not as this unit of work read it before. Read it inside the lock that
    /// guards the change.
    /// </summary>
    /// <param name="id">The file's id.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>The file, or <see langword="null"/>.</returns>
    Task<AchOriginatedFile> ReloadAsync(string id, CancellationToken cancellationToken = default);

    /// <summary>
    /// Finds the file made for a record that was not rejected.
    /// </summary>
    /// <param name="ownerKind">The kind of record the entries belong to.</param>
    /// <param name="groupId">The id of the record the file was made for.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>The file, or <see langword="null"/>.</returns>
    Task<AchOriginatedFile> FindByGroupAsync(string ownerKind, string groupId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Finds the last file made for a record that was rejected or not sent.
    /// </summary>
    /// <param name="ownerKind">The kind of record the entries belong to.</param>
    /// <param name="groupId">The id of the record the file was made for.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>The file, or <see langword="null"/>.</returns>
    Task<AchOriginatedFile> FindRejectedByGroupAsync(string ownerKind, string groupId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Lists the files of a day between an origin and a bank, rejected ones included: a modifier is never used twice.
    /// </summary>
    /// <param name="originKey">The origin and bank.</param>
    /// <param name="creationDate">The day.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>The files.</returns>
    Task<IReadOnlyList<AchOriginatedFile>> ListByDayAsync(string originKey, DateOnly creationDate, CancellationToken cancellationToken = default);

    /// <summary>
    /// Returns whether a file with the same content exists.
    /// </summary>
    /// <param name="contentHash">The hash of the content.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns><see langword="true"/> when one does.</returns>
    Task<bool> HasContentAsync(string contentHash, CancellationToken cancellationToken = default);

    /// <summary>
    /// Lists the ids of a profile's files that are not recorded as sent: those that wait and those being sent.
    /// </summary>
    /// <param name="profileId">The profile's id.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>The ids.</returns>
    Task<IReadOnlyList<string>> ListUnsentIdsAsync(string profileId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Lists the files of a kind of record that wait to be sent, oldest first.
    /// </summary>
    /// <param name="ownerKind">The kind of record the entries belong to.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>The files.</returns>
    Task<IReadOnlyList<AchOriginatedFile>> ListWaitingAsync(string ownerKind, CancellationToken cancellationToken = default);

    /// <summary>
    /// Returns whether files were made with a profile.
    /// </summary>
    /// <param name="profileId">The profile.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns><see langword="true"/> when one was.</returns>
    Task<bool> UsesProfileAsync(string profileId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Reads a page of files, newest first: only those the query's access filter allows.
    /// </summary>
    /// <param name="query">What the page shows.</param>
    /// <param name="skip">How many to skip.</param>
    /// <param name="take">How many to read.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>The number of matching files and the page.</returns>
    Task<(int Count, IReadOnlyList<AchOriginatedFile> Files)> ListPageAsync(AchOriginatedFileQuery query, int skip, int take, CancellationToken cancellationToken = default);
}

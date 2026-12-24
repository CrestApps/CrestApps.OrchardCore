using System.Security.Claims;
using System.Text.Json.Serialization;
using OrchardCore.Localization;

namespace CrestApps.OrchardCore.Records;

/// <summary>
/// Finds and describes the records of one kind, such as orders or assets. The module that keeps the records registers
/// one with <see cref="RecordsServiceCollectionExtensions.AddRecordSource{TSource}"/>, so any module can link to them,
/// pick them and show their titles without referencing that module.
/// </summary>
public interface IRecordSource
{
    /// <summary>
    /// Gets the kind of record this source finds. It is stored in every <see cref="RecordRef"/>, so it never changes.
    /// </summary>
    string Kind { get; }

    /// <summary>
    /// Gets the name of the kind shown to users, such as "Order".
    /// </summary>
    [JsonIgnore]
    LocalizationSource DisplayName { get; }

    /// <summary>
    /// Gets whether a user may search and pick records of this kind at all.
    /// </summary>
    /// <param name="user">The user.</param>
    /// <param name="cancellationToken">A token to cancel the check.</param>
    /// <returns><see langword="true"/> when the user may.</returns>
    Task<bool> CanSearchAsync(ClaimsPrincipal user, CancellationToken cancellationToken = default);

    /// <summary>
    /// Gets whether a user may see one record, so a page that links to it can name it. By default a user who may search
    /// the kind may see each of its records; a source whose records have permissions of their own checks the record.
    /// </summary>
    /// <param name="user">The user.</param>
    /// <param name="id">The record's id.</param>
    /// <param name="cancellationToken">A token to cancel the check.</param>
    /// <returns><see langword="true"/> when the user may.</returns>
    Task<bool> CanViewAsync(ClaimsPrincipal user, string id, CancellationToken cancellationToken = default)
        => CanSearchAsync(user, cancellationToken);

    /// <summary>
    /// Finds records the searching user may see.
    /// </summary>
    /// <param name="search">The text, the count and the user.</param>
    /// <param name="cancellationToken">A token to cancel the search.</param>
    /// <returns>The records found.</returns>
    Task<IReadOnlyList<RecordSummary>> SearchAsync(RecordSearch search, CancellationToken cancellationToken = default);

    /// <summary>
    /// Describes records by their ids. Ids that aren't found are left out.
    /// </summary>
    /// <param name="ids">The ids.</param>
    /// <param name="cancellationToken">A token to cancel the lookup.</param>
    /// <returns>The summaries by id.</returns>
    Task<IReadOnlyDictionary<string, RecordSummary>> GetSummariesAsync(IReadOnlyCollection<string> ids, CancellationToken cancellationToken = default);

    /// <summary>
    /// Gets whether a user may view one record, such as before linking it to another. By default a user who may search
    /// the kind may view every record of it that exists; a source whose records each have their own access, such as
    /// tickets of a desk, answers for the record.
    /// </summary>
    /// <param name="user">The user.</param>
    /// <param name="id">The record's id.</param>
    /// <param name="cancellationToken">A token to cancel the check.</param>
    /// <returns><see langword="true"/> when the record exists and the user may view it.</returns>
    async Task<bool> CanViewAsync(ClaimsPrincipal user, string id, CancellationToken cancellationToken = default)
        => user is not null
            && !string.IsNullOrEmpty(id)
            && await CanSearchAsync(user, cancellationToken)
            && (await GetSummariesAsync([id], cancellationToken)).ContainsKey(id);
}

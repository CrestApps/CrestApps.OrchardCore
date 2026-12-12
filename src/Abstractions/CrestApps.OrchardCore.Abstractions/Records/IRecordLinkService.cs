using System.Security.Claims;

namespace CrestApps.OrchardCore.Records;

/// <summary>
/// Links records of any modules to each other on behalf of a person, and lists the links of a record in both
/// directions. A person links or unlinks two records only when they may view both, as each record's
/// <see cref="IRecordSource"/> says, and only with a registered kind. Writes made by the site itself, such as a
/// migration or a recipe, go through <see cref="IRecordLinkStore"/>.
/// </summary>
public interface IRecordLinkService
{
    /// <summary>
    /// Links two records. Linking them again with the same kind, in either direction, keeps the one link.
    /// </summary>
    /// <param name="from">The record the link is made on.</param>
    /// <param name="to">The record it links to.</param>
    /// <param name="kind">How <paramref name="from"/> relates to <paramref name="to"/>, a registered kind.</param>
    /// <param name="user">The person who links them.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>The link, or why it was refused.</returns>
    Task<RecordLinkResult> LinkAsync(RecordRef from, RecordRef to, string kind, ClaimsPrincipal user, CancellationToken cancellationToken = default);

    /// <summary>
    /// Removes the link between two records with a kind, made in either direction, so neither record lists it.
    /// </summary>
    /// <param name="from">The record the kind is read from.</param>
    /// <param name="to">The other record.</param>
    /// <param name="kind">The kind, read from <paramref name="from"/>.</param>
    /// <param name="user">The person who removes it.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>The removed link, or why it was refused.</returns>
    Task<RecordLinkResult> UnlinkAsync(RecordRef from, RecordRef to, string kind, ClaimsPrincipal user, CancellationToken cancellationToken = default);

    /// <summary>
    /// Lists the links of a record in both directions, each with the kind read from this record: a link made on the
    /// other record has the inverse kind. Links to records the person may not view are left out.
    /// </summary>
    /// <param name="record">The record.</param>
    /// <param name="user">The person reading.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>The links, oldest first.</returns>
    Task<IReadOnlyList<RecordLinkView>> ListAsync(RecordRef record, ClaimsPrincipal user, CancellationToken cancellationToken = default);

    /// <summary>
    /// Returns whether two records are linked with a kind, in either direction.
    /// </summary>
    /// <param name="from">The record the kind is read from.</param>
    /// <param name="to">The other record.</param>
    /// <param name="kind">The kind, read from <paramref name="from"/>.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns><see langword="true"/> when they are.</returns>
    Task<bool> ExistsAsync(RecordRef from, RecordRef to, string kind, CancellationToken cancellationToken = default);
}

/// <summary>
/// A link as one record sees it.
/// </summary>
/// <param name="Link">The stored link.</param>
/// <param name="Record">The other record.</param>
/// <param name="Kind">The kind read from the record the list is about: the link's kind, or its inverse.</param>
public sealed record RecordLinkView(RecordLink Link, RecordRef Record, string Kind)
{
    /// <summary>
    /// Gets whether the link was made on the other record, so <see cref="Kind"/> is the inverse of the stored kind.
    /// </summary>
    public bool IsInverse => !RecordLink.Same(Link.To, Record);
}

/// <summary>
/// The result of linking or unlinking two records.
/// </summary>
public sealed class RecordLinkResult
{
    /// <summary>
    /// Gets or sets the link made, found or removed.
    /// </summary>
    public RecordLink Link { get; set; }

    /// <summary>
    /// Gets or sets whether the call changed something: a new link was stored, or a link was removed.
    /// </summary>
    public bool Changed { get; set; }

    /// <summary>
    /// Gets or sets why the call was refused; empty when it succeeded.
    /// </summary>
    public IReadOnlyList<string> Errors { get; set; } = [];

    /// <summary>
    /// Gets whether the call succeeded.
    /// </summary>
    public bool Succeeded => Errors.Count == 0;
}

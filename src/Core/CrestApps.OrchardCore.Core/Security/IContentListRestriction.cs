using System.Linq.Expressions;
using System.Security.Claims;
using OrchardCore.ContentManagement;
using OrchardCore.ContentManagement.Records;

namespace CrestApps.OrchardCore.Core.Security;

/// <summary>
/// Keeps a list of content items to what its reader may open, for a feature that restricts single items, such as Content
/// Access Control. Whoever lists content items for someone applies every registered one: the predicate in the query, so
/// that pages and counts stay right, and <see cref="IsReadableAsync"/> to the drafts it returns. A search that doesn't query
/// the content items, such as one of a search server's index, leaves out what <see cref="GetHiddenIdsAsync"/> returns.
/// </summary>
public interface IContentListRestriction
{
    /// <summary>
    /// A predicate that keeps the items the reader may open, or <see langword="null"/> when nothing has to be left out.
    /// </summary>
    /// <param name="reader">The reader.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The predicate, or <see langword="null"/>.</returns>
    Task<Expression<Func<ContentItemIndex, bool>>> GetReadablePredicateAsync(ClaimsPrincipal reader, CancellationToken cancellationToken = default);

    /// <summary>
    /// Whether the reader may open this version of an item. The predicate knows the published versions only, and a draft
    /// can be restricted further than the version that is live.
    /// </summary>
    /// <param name="contentItem">The version of the item.</param>
    /// <param name="reader">The reader.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>Whether they may.</returns>
    Task<bool> IsReadableAsync(ContentItem contentItem, ClaimsPrincipal reader, CancellationToken cancellationToken = default);

    /// <summary>
    /// The ids of every published item of some content types that the reader may not open. It throws when they can't be
    /// read, and never returns only some of them, so a search never shows what it should leave out.
    /// </summary>
    /// <param name="contentTypes">The names of the content types that are searched, or none when every type is.</param>
    /// <param name="reader">The reader.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The content item ids, in no order; empty when nothing has to be left out.</returns>
    Task<IReadOnlyCollection<string>> GetHiddenIdsAsync(IReadOnlyCollection<string> contentTypes, ClaimsPrincipal reader, CancellationToken cancellationToken = default);
}

using System.Linq.Expressions;
using System.Security.Claims;
using OrchardCore.ContentManagement;
using OrchardCore.ContentManagement.Records;

namespace CrestApps.OrchardCore.Core.Security;

/// <summary>
/// Keeps a list of content items to what its reader may open, for a feature that restricts single items, such as Content
/// Access Control. Whoever lists content items for someone applies every registered one: the predicate in the query, and
/// <see cref="IsReadableAsync"/> to the drafts <see cref="GetDraftsToCheckPredicateAsync"/> keeps, before the items are
/// counted and paged, so that both stay right.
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
    /// A predicate that keeps the drafts <see cref="IsReadableAsync"/> has to be asked about, because
    /// <see cref="GetReadablePredicateAsync"/> can let one through that the reader may not open. The narrower it is, the
    /// fewer items a list has to load for it. The default keeps every draft.
    /// </summary>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The predicate.</returns>
    Task<Expression<Func<ContentItemIndex, bool>>> GetDraftsToCheckPredicateAsync(CancellationToken cancellationToken = default)
        => Task.FromResult<Expression<Func<ContentItemIndex, bool>>>(index => !index.Published);

    /// <summary>
    /// Whether the reader may open this version of an item. The predicate knows the published versions only, and a draft
    /// can be restricted further than the version that is live.
    /// </summary>
    /// <param name="contentItem">The version of the item.</param>
    /// <param name="reader">The reader.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>Whether they may.</returns>
    Task<bool> IsReadableAsync(ContentItem contentItem, ClaimsPrincipal reader, CancellationToken cancellationToken = default);
}

using System.Linq.Expressions;
using System.Security.Claims;
using CrestApps.OrchardCore.Roles.Core.Indexes;
using OrchardCore.ContentManagement.Records;

namespace CrestApps.OrchardCore.ContentAccessControl.Services;

/// <summary>
/// Keeps the lists and searches of content items to what their reader may open, in SQL, with
/// <see cref="ContentAccessRoleIndex"/>, so a page of a list or a search is still a full page.
/// </summary>
internal interface IContentAccessQueryFilter
{
    /// <summary>
    /// The reader of the current request: its user, or a visitor when there is no request.
    /// </summary>
    /// <returns>The reader.</returns>
    ClaimsPrincipal GetReader();

    /// <summary>
    /// A predicate on <see cref="ContentItemIndex"/> that keeps the items the reader may open: every item of a type
    /// that is not restricted, a published item whose roles meet the reader's, and a version that was never published
    /// (left to the authorization handler). <see langword="null"/> when nothing has to be filtered: the reader sees
    /// everything, or no content type is restricted.
    /// </summary>
    /// <param name="reader">The reader.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The predicate, or <see langword="null"/>.</returns>
    Task<Expression<Func<ContentItemIndex, bool>>> GetReadablePredicateAsync(ClaimsPrincipal reader, CancellationToken cancellationToken = default);

    /// <summary>
    /// The ids, among the given ones, of the published items of a restricted type whose roles leave the reader out, and
    /// of those whose roles have no row in <see cref="ContentAccessRoleIndex"/> yet (they fail closed). An id of an item
    /// of a type that isn't restricted, or of a version that was never published, is not returned.
    /// </summary>
    /// <param name="contentItemIds">The content item ids.</param>
    /// <param name="reader">The reader.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The ids the reader may not open.</returns>
    Task<IReadOnlySet<string>> GetHiddenAsync(IReadOnlyCollection<string> contentItemIds, ClaimsPrincipal reader, CancellationToken cancellationToken = default);

    /// <summary>
    /// The ids of every published item of the given content types whose roles leave the reader out, and of those whose
    /// roles have no row in <see cref="ContentAccessRoleIndex"/> yet (they fail closed), read in one query. It reads
    /// nothing when none of the types is restricted or the reader sees everything.
    /// </summary>
    /// <param name="contentTypes">The names of the content types, or none for every type.</param>
    /// <param name="reader">The reader.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The ids the reader may not open.</returns>
    Task<IReadOnlyCollection<string>> GetHiddenIdsAsync(IReadOnlyCollection<string> contentTypes, ClaimsPrincipal reader, CancellationToken cancellationToken = default);
}

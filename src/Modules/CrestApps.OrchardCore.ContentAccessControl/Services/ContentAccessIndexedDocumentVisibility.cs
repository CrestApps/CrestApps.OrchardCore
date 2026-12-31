using System.Security.Claims;
using CrestApps.OrchardCore.Indexing;
using CrestApps.OrchardCore.Roles.Core.Indexes;
using OrchardCore;
using YesSql;

namespace CrestApps.OrchardCore.ContentAccessControl.Services;

/// <summary>
/// Tells the stores that copy search index documents, such as an AI knowledge base, which content items aren't for
/// everyone: a published item restricted to roles that leave out <c>Anonymous</c>. An item of a type with a restricting
/// role picker and no role picked has an <c>Anonymous</c> row in <see cref="ContentAccessRoleIndex"/> and is for
/// everyone; an item of a type without one has no row and is for everyone too, as far as Content Access Control goes. A
/// published item of a restricted type whose roles aren't indexed yet has no row either, and isn't for everyone until they
/// are, as in lists. It is queued for the search indexes again then, so it is copied if it is for everyone.
/// </summary>
internal sealed class ContentAccessIndexedDocumentVisibility : IIndexedDocumentVisibility
{
    private static readonly ClaimsPrincipal _visitor = new(new ClaimsIdentity());

    private readonly ISession _session;
    private readonly IContentAccessQueryFilter _filter;

    public ContentAccessIndexedDocumentVisibility(ISession session, IContentAccessQueryFilter filter)
    {
        _session = session;
        _filter = filter;
    }

    public async Task<bool> IsForEveryoneAsync(string documentId, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrEmpty(documentId))
        {
            return true;
        }

        var roles = (await _session.QueryIndex<ContentAccessRoleIndex>(index => index.ContentItemId == documentId).ListAsync(cancellationToken))
            .Select(row => row.RoleName)
            .ToList();

        return roles.Count == 0
            ? !(await _filter.GetHiddenAsync([documentId], _visitor, cancellationToken)).Contains(documentId)
            : IsForEveryone(roles);
    }

    /// <summary>
    /// Returns whether an item with these allowed roles is for everyone.
    /// </summary>
    /// <param name="allowedRoles">The roles of the item's rows in <see cref="ContentAccessRoleIndex"/>.</param>
    /// <returns><see langword="true"/> when there are none or one is <c>Anonymous</c>.</returns>
    internal static bool IsForEveryone(IReadOnlyCollection<string> allowedRoles)
        => allowedRoles.Count == 0
            || allowedRoles.Contains(OrchardCoreConstants.Roles.Anonymous, StringComparer.OrdinalIgnoreCase);
}

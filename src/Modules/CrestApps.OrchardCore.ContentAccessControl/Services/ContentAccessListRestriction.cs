using System.Linq.Expressions;
using System.Security.Claims;
using CrestApps.OrchardCore.Core.Security;
using CrestApps.OrchardCore.Roles.Core;
using OrchardCore.ContentManagement;
using OrchardCore.ContentManagement.Metadata;
using OrchardCore.ContentManagement.Records;

namespace CrestApps.OrchardCore.ContentAccessControl.Services;

/// <summary>
/// Keeps the content items other modules list, such as the AI tools that search them, to the roles picked on each item.
/// </summary>
internal sealed class ContentAccessListRestriction : IContentListRestriction
{
    private readonly IContentAccessQueryFilter _filter;
    private readonly IContentDefinitionManager _contentDefinitionManager;

    /// <summary>
    /// Initializes a new instance of the <see cref="ContentAccessListRestriction"/> class.
    /// </summary>
    /// <param name="filter">The filter of the module's own lists.</param>
    /// <param name="contentDefinitionManager">The content definition manager.</param>
    public ContentAccessListRestriction(IContentAccessQueryFilter filter, IContentDefinitionManager contentDefinitionManager)
    {
        _filter = filter;
        _contentDefinitionManager = contentDefinitionManager;
    }

    /// <inheritdoc/>
    public Task<Expression<Func<ContentItemIndex, bool>>> GetReadablePredicateAsync(ClaimsPrincipal reader, CancellationToken cancellationToken = default)
        => _filter.GetReadablePredicateAsync(reader, cancellationToken);

    /// <summary>
    /// The restricted types: only their items have roles of their own.
    /// </summary>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The names of the content types.</returns>
    public async Task<IReadOnlyCollection<string>> GetContentTypesToCheckAsync(CancellationToken cancellationToken = default)
        => await ContentAccessRestriction.GetRestrictedTypesAsync(_contentDefinitionManager);

    /// <inheritdoc/>
    public async Task<bool> IsReadableAsync(ContentItem contentItem, ClaimsPrincipal reader, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(contentItem);

        if (ContentAccessRoles.SeesEverything(reader))
        {
            return true;
        }

        var roles = ContentAccessRestriction.GetRoleNames(await _contentDefinitionManager.GetTypeDefinitionAsync(contentItem.ContentType), contentItem);

        return roles.Count == 0 || ContentAccessRoles.IsInAnyRole(reader, roles);
    }

    /// <inheritdoc/>
    public Task<IReadOnlyCollection<string>> GetHiddenIdsAsync(IReadOnlyCollection<string> contentTypes, ClaimsPrincipal reader, CancellationToken cancellationToken = default)
        => _filter.GetHiddenIdsAsync(contentTypes, reader, cancellationToken);
}

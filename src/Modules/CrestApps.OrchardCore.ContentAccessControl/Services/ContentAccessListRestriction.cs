using System.Linq.Expressions;
using System.Security.Claims;
using CrestApps.OrchardCore.Core.Security;
using CrestApps.OrchardCore.Roles.Core;
using OrchardCore.ContentManagement;
using OrchardCore.ContentManagement.Metadata;
using OrchardCore.ContentManagement.Records;
using YesSql.Services;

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

    /// <inheritdoc/>
    public async Task<Expression<Func<ContentItemIndex, bool>>> GetDraftsToCheckPredicateAsync(CancellationToken cancellationToken = default)
    {
        // Only an item of a restricted type has roles of its own.
        var restrictedTypes = await ContentAccessRestriction.GetRestrictedTypesAsync(_contentDefinitionManager);

        return index => !index.Published && index.ContentType.IsIn(restrictedTypes);
    }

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
}

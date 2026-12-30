using System.Linq.Expressions;
using System.Security.Claims;
using CrestApps.OrchardCore.Roles.Core;
using CrestApps.OrchardCore.Roles.Core.Indexes;
using Microsoft.AspNetCore.Http;
using OrchardCore.ContentManagement.Metadata;
using OrchardCore.ContentManagement.Records;
using YesSql;
using ISession = YesSql.ISession;
using YesSql.Services;

namespace CrestApps.OrchardCore.ContentAccessControl.Services;

/// <summary>
/// Filters queries of content items with <see cref="ContentAccessRoleIndex"/>. What it leaves out is always refused by
/// <c>RoleBasedContentItemAuthorizationHandler</c> too, so it never hides an item its reader may open.
/// </summary>
internal sealed class ContentAccessQueryFilter : IContentAccessQueryFilter
{
    // The most ids one query of the index reads, well below the parameter limits of the databases.
    internal const int MaxIdsPerQuery = 500;

    private readonly IContentDefinitionManager _contentDefinitionManager;
    private readonly IHttpContextAccessor _httpContextAccessor;
    private readonly ISession _session;

    private string[] _restrictedTypes;

    public ContentAccessQueryFilter(IContentDefinitionManager contentDefinitionManager, IHttpContextAccessor httpContextAccessor, ISession session)
    {
        _contentDefinitionManager = contentDefinitionManager;
        _httpContextAccessor = httpContextAccessor;
        _session = session;
    }

    public ClaimsPrincipal GetReader()
        => _httpContextAccessor.HttpContext?.User ?? new ClaimsPrincipal(new ClaimsIdentity());

    public async Task<Expression<Func<ContentItemIndex, bool>>> GetReadablePredicateAsync(ClaimsPrincipal reader, CancellationToken cancellationToken = default)
    {
        if (ContentAccessRoles.SeesEverything(reader))
        {
            return null;
        }

        var restrictedTypes = await GetRestrictedTypesAsync();

        if (restrictedTypes.Length == 0)
        {
            return null;
        }

        return Readable(restrictedTypes, ContentAccessRoles.GetIndexedReaderRoles(reader));
    }

    public async Task<IReadOnlySet<string>> GetHiddenAsync(IReadOnlyCollection<string> contentItemIds, ClaimsPrincipal reader, CancellationToken cancellationToken = default)
    {
        var hidden = new HashSet<string>(StringComparer.Ordinal);

        if (contentItemIds is not { Count: > 0 } || ContentAccessRoles.SeesEverything(reader))
        {
            return hidden;
        }

        var restrictedTypes = await GetRestrictedTypesAsync();

        if (restrictedTypes.Length == 0)
        {
            return hidden;
        }

        var held = ContentAccessRoles.GetIndexedReaderRoles(reader);

        foreach (var chunk in contentItemIds.Where(id => !string.IsNullOrEmpty(id)).Distinct(StringComparer.Ordinal).Chunk(MaxIdsPerQuery))
        {
            var rows = await _session.QueryIndex<ContentAccessRoleIndex>(row => row.ContentItemId.IsIn(chunk) && row.ContentType.IsIn(restrictedTypes)).ListAsync(cancellationToken);
            var indexed = new HashSet<string>(StringComparer.Ordinal);

            // Compared the way the authorization handler compares role names, whatever the database's collation.
            foreach (var item in rows.GroupBy(row => row.ContentItemId, StringComparer.Ordinal))
            {
                indexed.Add(item.Key);

                if (!item.Any(row => held.Contains(row.RoleName, StringComparer.OrdinalIgnoreCase)))
                {
                    hidden.Add(item.Key);
                }
            }

            // A published item of a restricted type whose roles aren't indexed yet (while the type is indexed again after
            // its restriction was turned on, or after that failed) fails closed, as the list filter does.
            var published = await _session.QueryIndex<ContentItemIndex>(index => index.Published && index.ContentItemId.IsIn(chunk) && index.ContentType.IsIn(restrictedTypes)).ListAsync(cancellationToken);

            foreach (var index in published)
            {
                if (!indexed.Contains(index.ContentItemId))
                {
                    hidden.Add(index.ContentItemId);
                }
            }
        }

        return hidden;
    }

    /// <summary>
    /// The predicate that keeps what a reader holding <paramref name="roles"/> may open: an item of a type that is not
    /// restricted; an item with a row for one of the roles (the rows are those of its published version); and a version
    /// with no row that is not published (a draft that was never published, which the authorization handler checks
    /// from its own roles). A published item of a restricted type with no row is left out: its roles were not indexed
    /// yet, so it fails closed.
    /// </summary>
    /// <param name="restrictedTypes">The restricted content types.</param>
    /// <param name="roles">The reader's roles, from <see cref="ContentAccessRoles.GetIndexedReaderRoles"/>.</param>
    /// <returns>The predicate.</returns>
    internal static Expression<Func<ContentItemIndex, bool>> Readable(string[] restrictedTypes, string[] roles)
        => index => index.ContentType.IsNotIn(restrictedTypes)
            || index.ContentItemId.IsIn<ContentAccessRoleIndex>(row => row.ContentItemId, row => row.RoleName.IsIn(roles))
            || (!index.Published && index.ContentItemId.IsNotInAny<ContentAccessRoleIndex>(row => row.ContentItemId));

    private async Task<string[]> GetRestrictedTypesAsync()
        => _restrictedTypes ??= [.. (await _contentDefinitionManager.ListTypeDefinitionsAsync())
            .Where(ContentAccessRestriction.IsRestricted)
            .Select(type => type.Name)];
}

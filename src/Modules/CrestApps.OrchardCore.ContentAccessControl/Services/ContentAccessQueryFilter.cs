using System.Linq.Expressions;
using System.Security.Claims;
using CrestApps.OrchardCore.Roles.Core;
using CrestApps.OrchardCore.Roles.Core.Indexes;
using Dapper;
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

    public async Task<IReadOnlyCollection<string>> GetHiddenIdsAsync(IReadOnlyCollection<string> contentTypes, ClaimsPrincipal reader, CancellationToken cancellationToken = default)
    {
        if (ContentAccessRoles.SeesEverything(reader))
        {
            return [];
        }

        var types = await GetRestrictedTypesAsync();

        if (contentTypes is { Count: > 0 })
        {
            types = [.. types.Intersect(contentTypes, StringComparer.Ordinal)];
        }

        if (types.Length == 0)
        {
            return [];
        }

        var held = ContentAccessRoles.GetIndexedReaderRoles(reader);

        // Read with the roles of each item found, so they are compared the way the authorization handler compares them,
        // whatever the database's collation: a role saved as "member" lets a "Member" in, one saved as "Mémber" doesn't.
        return (await ReadWithoutRolesAsync(types, held, cancellationToken))
            .GroupBy(row => row.ContentItemId, StringComparer.Ordinal)
            .Where(item => !item.Any(row => held.Contains(row.RoleName, StringComparer.OrdinalIgnoreCase)))
            .Select(item => item.Key)
            .ToArray();
    }

    // The published items of the types with no row that spells one of the roles exactly this way, once for each of their
    // roles, or once with no role when the item has no row.
    private async Task<IEnumerable<ItemRole>> ReadWithoutRolesAsync(string[] types, string[] roles, CancellationToken cancellationToken)
    {
        var configuration = _session.Store.Configuration;
        var dialect = configuration.SqlDialect;
        var parameters = new DynamicParameters();

        string Table<TIndex>()
            => dialect.QuoteForTableName(configuration.TablePrefix + configuration.TableNameConvention.GetIndexTable(typeof(TIndex)), configuration.Schema);

        string List(string name, string[] values)
        {
            for (var i = 0; i < values.Length; i++)
            {
                parameters.Add($"{name}{i}", values[i]);
            }

            return string.Join(", ", values.Select((_, index) => $"@{name}{index}"));
        }

        // SQL Server and MySQL compare texts without their case, and MySQL without their accents too, unless told not to.
        string Exact(string column)
            => dialect.Name switch
            {
                "SqlServer" => $"{column} COLLATE Latin1_General_BIN2",
                "MySql" => $"CAST({column} AS BINARY)",
                _ => column,
            };

        parameters.Add("published", true);

        var id = dialect.QuoteForColumnName(nameof(ContentItemIndex.ContentItemId));
        var role = dialect.QuoteForColumnName(nameof(ContentAccessRoleIndex.RoleName));
        var sql = $"SELECT i.{id} AS {dialect.QuoteForAliasName(nameof(ItemRole.ContentItemId))}, r.{role} AS {dialect.QuoteForAliasName(nameof(ItemRole.RoleName))} " +
            $"FROM {Table<ContentItemIndex>()} i LEFT JOIN {Table<ContentAccessRoleIndex>()} r ON r.{id} = i.{id} " +
            $"WHERE i.{dialect.QuoteForColumnName(nameof(ContentItemIndex.Published))} = @published " +
            $"AND i.{dialect.QuoteForColumnName(nameof(ContentItemIndex.ContentType))} IN ({List("type", types)}) " +
            $"AND NOT EXISTS (SELECT 1 FROM {Table<ContentAccessRoleIndex>()} m WHERE m.{id} = i.{id} AND {Exact($"m.{role}")} IN ({List("role", roles)}))";

        var transaction = await _session.BeginTransactionAsync(cancellationToken);

        return await transaction.Connection.QueryAsync<ItemRole>(new CommandDefinition(sql, parameters, transaction, cancellationToken: cancellationToken));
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

    private sealed class ItemRole
    {
        public string ContentItemId { get; set; }

        public string RoleName { get; set; }
    }
}

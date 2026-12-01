using System.Text.Json.Nodes;
using CrestApps.OrchardCore.ContentAccessControl.Services;
using CrestApps.OrchardCore.Roles.Core;
using Microsoft.AspNetCore.Http;
using OrchardCore.ContentManagement;
using OrchardCore.ContentManagement.Metadata;
using OrchardCore.Queries;

namespace CrestApps.OrchardCore.ContentAccessControl.Queries;

/// <summary>
/// Wraps the query manager and takes out of a query's results the restricted content items the reader is not in the
/// roles of, wherever the query runs in a request: the Liquid <c>query</c> filter, the Razor helpers, the queries API,
/// GraphQL and scripts. Everything else comes back as Orchard Core returns it: items of types that aren't restricted,
/// items with no role picked, rows that aren't content items, and every result of a query run outside a request (a
/// background task, a workflow, a deployment), which has no reader. A query's paging is in its own text (a SQL
/// <c>LIMIT</c>, a search <c>size</c>), so a page can hold fewer items than it asked for.
/// </summary>
internal sealed class RestrictedContentQueryManager : IQueryManager
{
    private readonly IQueryManager _inner;
    private readonly IContentDefinitionManager _contentDefinitionManager;
    private readonly IHttpContextAccessor _httpContextAccessor;

    public RestrictedContentQueryManager(IQueryManager inner, IContentDefinitionManager contentDefinitionManager, IHttpContextAccessor httpContextAccessor)
    {
        _inner = inner;
        _contentDefinitionManager = contentDefinitionManager;
        _httpContextAccessor = httpContextAccessor;
    }

    public async Task<IQueryResults> ExecuteQueryAsync(Query query, IDictionary<string, object> parameters)
    {
        var results = await _inner.ExecuteQueryAsync(query, parameters);

        // No request, no reader: the results are the caller's own.
        if (results?.Items is not { } items || _httpContextAccessor.HttpContext?.User is not { } reader || ContentAccessRoles.SeesEverything(reader))
        {
            return results;
        }

        var list = items as IList<object> ?? items.ToList();

        if (!list.Any(item => item is ContentItem))
        {
            results.Items = list;

            return results;
        }

        var allowed = new List<object>(list.Count);

        foreach (var item in list)
        {
            if (item is not ContentItem contentItem || await IsReadableAsync(contentItem, reader))
            {
                allowed.Add(item);
            }
        }

        results.Items = allowed;

        return results;
    }

    // The rule of every surface: kept when its type isn't restricted, no role is picked, or the reader is in one.
    private async Task<bool> IsReadableAsync(ContentItem contentItem, System.Security.Claims.ClaimsPrincipal reader)
    {
        var roles = await ContentAccessRestriction.GetRoleNamesAsync(contentItem, _contentDefinitionManager);

        return roles.Count == 0 || ContentAccessRoles.IsInAnyRole(reader, roles);
    }

    public Task<Query> NewAsync(string source, JsonNode data = null)
        => _inner.NewAsync(source, data);

    public Task UpdateAsync(Query query, JsonNode data = null)
        => _inner.UpdateAsync(query, data);

    public Task<bool> DeleteQueryAsync(params string[] name)
        => _inner.DeleteQueryAsync(name);

    public Task<Query> GetQueryAsync(string name)
        => _inner.GetQueryAsync(name);

    public Task<string> GetIdentifierAsync()
        => _inner.GetIdentifierAsync();

    public Task<IEnumerable<Query>> ListQueriesAsync(QueryContext context = null)
        => _inner.ListQueriesAsync(context);

    public Task<ListQueryResult> PageQueriesAsync(int page, int pageSize, QueryContext context = null)
        => _inner.PageQueriesAsync(page, pageSize, context);

    public Task SaveAsync(params Query[] queries)
        => _inner.SaveAsync(queries);
}

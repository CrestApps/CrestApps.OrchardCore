using System.Security.Claims;
using System.Text.Json.Nodes;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using OrchardCore.ContentManagement;
using OrchardCore.Contents;
using OrchardCore.Queries;

namespace CrestApps.OrchardCore.ContentAccessControl.Queries;

/// <summary>
/// Wraps the query manager and takes out of a query's results every content item the reader may not view, wherever the
/// query runs: the Liquid <c>query</c> filter, the Razor helper, the queries API, GraphQL and scripts. A query's paging
/// is in its own text (a SQL <c>LIMIT</c>, a search <c>size</c>), so a page can hold fewer items than it asked for; a
/// query that should page through only what its reader may open joins <c>ContentAccessRoleIndex</c> itself. Rows that
/// aren't content items (a SQL query that returns columns) are returned as they are.
/// </summary>
internal sealed class RestrictedContentQueryManager : IQueryManager
{
    private readonly IQueryManager _inner;
    private readonly IAuthorizationService _authorizationService;
    private readonly IHttpContextAccessor _httpContextAccessor;

    public RestrictedContentQueryManager(IQueryManager inner, IAuthorizationService authorizationService, IHttpContextAccessor httpContextAccessor)
    {
        _inner = inner;
        _authorizationService = authorizationService;
        _httpContextAccessor = httpContextAccessor;
    }

    public async Task<IQueryResults> ExecuteQueryAsync(Query query, IDictionary<string, object> parameters)
    {
        var results = await _inner.ExecuteQueryAsync(query, parameters);

        if (results?.Items is not { } items)
        {
            return results;
        }

        var list = items as IList<object> ?? items.ToList();

        if (!list.Any(item => item is ContentItem))
        {
            results.Items = list;

            return results;
        }

        var user = _httpContextAccessor.HttpContext?.User ?? new ClaimsPrincipal(new ClaimsIdentity());
        var allowed = new List<object>(list.Count);

        foreach (var item in list)
        {
            if (item is not ContentItem contentItem || await _authorizationService.AuthorizeAsync(user, CommonPermissions.ViewContent, contentItem))
            {
                allowed.Add(item);
            }
        }

        results.Items = allowed;

        return results;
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

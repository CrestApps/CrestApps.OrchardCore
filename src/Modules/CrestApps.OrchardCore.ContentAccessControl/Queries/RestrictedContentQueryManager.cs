using System.Text.Json.Nodes;
using CrestApps.OrchardCore.ContentAccessControl.Services;
using CrestApps.OrchardCore.Roles.Core;
using OrchardCore.ContentManagement;
using OrchardCore.ContentManagement.Metadata;
using OrchardCore.Queries;

namespace CrestApps.OrchardCore.ContentAccessControl.Queries;

/// <summary>
/// Wraps the query manager and takes out of a query's results the restricted content items the reader may not open,
/// wherever the query runs: the Liquid <c>query</c> filter, the Razor helpers, the queries API, GraphQL, scripts,
/// workflows and AI tools. A query run outside a request (a background task, a workflow, an AI tool in a background
/// session) is filtered as an anonymous visitor's, since its results may reach anyone.
/// </summary>
/// <remarks>
/// <para>
/// A content item is kept when its type isn't restricted, no role is picked on it, or the reader is in one of its
/// roles. A row that isn't a content item (a SQL query returning columns, a search query returning documents) is kept
/// unless it carries a <c>ContentItemId</c> whose item is restricted from the reader (checked against
/// <c>ContentAccessRoleIndex</c>, failing closed for a published item of a restricted type not indexed yet). A row with
/// no <c>ContentItemId</c> can't be matched to an item and comes back as it is.
/// </para>
/// <para>
/// A query's paging is in its own text (a SQL <c>LIMIT</c>, a search <c>size</c>), so a page can hold fewer items than
/// it asked for.
/// </para>
/// </remarks>
internal sealed class RestrictedContentQueryManager : IQueryManager
{
    /// <summary>
    /// The column or field of a raw row that names the content item it comes from.
    /// </summary>
    public const string ContentItemIdColumn = "ContentItemId";

    private readonly IQueryManager _inner;
    private readonly IContentDefinitionManager _contentDefinitionManager;
    private readonly IContentAccessQueryFilter _filter;

    public RestrictedContentQueryManager(IQueryManager inner, IContentDefinitionManager contentDefinitionManager, IContentAccessQueryFilter filter)
    {
        _inner = inner;
        _contentDefinitionManager = contentDefinitionManager;
        _filter = filter;
    }

    public async Task<IQueryResults> ExecuteQueryAsync(Query query, IDictionary<string, object> parameters)
    {
        var results = await _inner.ExecuteQueryAsync(query, parameters);

        // A request's user, or an anonymous visitor when there is no request.
        var reader = _filter.GetReader();

        if (results?.Items is not { } items || ContentAccessRoles.SeesEverything(reader))
        {
            return results;
        }

        var list = items as IList<object> ?? items.ToList();
        var rowIds = list.Where(item => item is not ContentItem).Select(RowContentItemId).Where(id => !string.IsNullOrEmpty(id)).ToList();
        var hiddenRows = rowIds.Count > 0 ? await _filter.GetHiddenAsync(rowIds, reader) : new HashSet<string>();
        var allowed = new List<object>(list.Count);

        foreach (var item in list)
        {
            var keep = item is ContentItem contentItem
                ? await ContentAccessReadableItems.IsReadableAsync(contentItem, reader, _contentDefinitionManager)
                : RowContentItemId(item) is not { Length: > 0 } id || !hiddenRows.Contains(id);

            if (keep)
            {
                allowed.Add(item);
            }
        }

        results.Items = allowed;

        return results;
    }

    // The content item id a raw row carries: a column of a SQL row, a field of a search document.
    internal static string RowContentItemId(object row)
    {
        switch (row)
        {
            case JsonObject json:
                foreach (var (name, value) in json)
                {
                    if (string.Equals(name, ContentItemIdColumn, StringComparison.OrdinalIgnoreCase) && value is JsonValue jsonValue && jsonValue.TryGetValue<string>(out var id))
                    {
                        return id;
                    }
                }

                return null;
            case IDictionary<string, object> dictionary:
                foreach (var (name, value) in dictionary)
                {
                    if (string.Equals(name, ContentItemIdColumn, StringComparison.OrdinalIgnoreCase))
                    {
                        return value?.ToString();
                    }
                }

                return null;
            default:
                return null;
        }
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

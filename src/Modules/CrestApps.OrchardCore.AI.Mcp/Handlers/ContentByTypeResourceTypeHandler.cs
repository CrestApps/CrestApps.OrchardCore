using System.Globalization;
using System.Text.Json;
using CrestApps.Core.AI.Mcp;
using CrestApps.Core.AI.Mcp.Models;
using CrestApps.Core.Support;
using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using ModelContextProtocol.Protocol;
using OrchardCore.ContentManagement;
using OrchardCore.ContentManagement.Records;
using OrchardCore.Contents;
using OrchardCore.Json;
using YesSql;
using ISession = YesSql.ISession;

namespace CrestApps.OrchardCore.AI.Mcp.Handlers;

/// <summary>
/// Handles content-type resources by listing the published content items of a given type that the caller may view,
/// a page at a time. A page is filtered after it is read, so it can hold fewer items than <see cref="PageSize"/>; when
/// another page follows, a second, plain-text content says at which address to read it, also on a page that shows the
/// caller none of its items. When none follow, that content says that the page has no items for the caller.
/// Supported variables:
///   {contentType} - the content type to query.
///   {page} - (optional) the 1-based page; each page holds at most <see cref="PageSize"/> items. When the path has no
///   {page} and ends with {contentType}, the page follows the type as a query, such as <c>Article?page=2</c>.
/// </summary>
public sealed class ContentByTypeResourceTypeHandler : McpResourceTypeHandlerBase
{
    public const string TypeName = "content-type";

    /// <summary>
    /// The most items a page lists.
    /// </summary>
    public const int PageSize = 50;

    // The most pages a caller may ask for, so a request can't make the database skip an unbounded number of rows.
    private const int MaxPage = 200;

    private const string ContentTypeVariable = "contentType";
    private const string PageVariable = "page";
    private const string PageQuery = "?page=";
    private const string EmptyPageText = "This page has no items you can view.";

    private readonly ISession _session;
    private readonly IAuthorizationService _authorizationService;
    private readonly IServiceProvider _services;
    private readonly DocumentJsonSerializerOptions _jsonOptions;
    private readonly ILogger _logger;

    /// <summary>
    /// Initializes a new instance of the <see cref="ContentByTypeResourceTypeHandler"/> class.
    /// </summary>
    /// <param name="session">The session.</param>
    /// <param name="authorizationService">The authorization service.</param>
    /// <param name="services">The services of the request, which know who is calling.</param>
    /// <param name="jsonOptions">The json options.</param>
    /// <param name="logger">The logger.</param>
    public ContentByTypeResourceTypeHandler(
        ISession session,
        IAuthorizationService authorizationService,
        IServiceProvider services,
        IOptions<DocumentJsonSerializerOptions> jsonOptions,
        ILogger<ContentByTypeResourceTypeHandler> logger)
    : base(TypeName)
    {
        _session = session;
        _authorizationService = authorizationService;
        _services = services;
        _jsonOptions = jsonOptions.Value;
        _logger = logger;
    }

    protected override async Task<ReadResourceResult> GetResultAsync(McpResource resource, IReadOnlyDictionary<string, string> variables, CancellationToken cancellationToken)
    {
        variables.TryGetValue(ContentTypeVariable, out var contentType);
        variables.TryGetValue(PageVariable, out var pageValue);

        var template = resource.Resource.Uri.Trim();

        if (TakesPageInQuery(template, variables))
        {
            (contentType, pageValue) = SplitPageQuery(contentType);
        }

        if (string.IsNullOrEmpty(contentType))
        {
            return CreateErrorResult(resource.Resource.Uri, "Content type is required. Include {contentType} in the URI pattern.");
        }

        var page = 1;

        if (pageValue is not null &&
            (!int.TryParse(pageValue, NumberStyles.None, CultureInfo.InvariantCulture, out page) || page < 1 || page > MaxPage))
        {
            return CreateErrorResult(resource.Resource.Uri, $"The page must be a number from 1 to {MaxPage}.");
        }

        if (_logger.IsEnabled(LogLevel.Debug))
        {
            _logger.LogDebug("Reading content by type: {ContentType}, page {Page}", contentType.SanitizeLogValue(), page);
        }

        // One row more than a page tells whether another page follows. The items the caller may not view are left out
        // after the page is read, so a page can hold fewer than PageSize items without being the last one.
        var rows = (await _session.Query<ContentItem, ContentItemIndex>()
            .Where(x => x.ContentType == contentType && x.Published)
            .OrderByDescending(x => x.PublishedUtc)
            .ThenBy(x => x.Id)
            .Skip((page - 1) * PageSize)
            .Take(PageSize + 1)
            .ListAsync(cancellationToken)).ToList();

        var caller = McpResourceCaller.Get(_services);
        var visible = new List<ContentItem>();

        foreach (var contentItem in rows.Take(PageSize))
        {
            if (await McpResourceCaller.MayReadAsync(_authorizationService, caller, contentItem))
            {
                visible.Add(contentItem);
            }
        }

        if (_logger.IsEnabled(LogLevel.Debug))
        {
            _logger.LogDebug("Found {Count} content items of type {ContentType} the caller may view", visible.Count, contentType.SanitizeLogValue());
        }

        var json = JsonSerializer.Serialize(visible, _jsonOptions.SerializerOptions);
        var contents = new List<ResourceContents>
        {
            new TextResourceContents
            {
                Uri = resource.Resource.Uri,
                MimeType = "application/json",
                Text = json,
            },
        };

        // The next page is named on a page that shows none of its items too: a later one can hold an item the caller may view.
        if (rows.Count > PageSize)
        {
            contents.Add(CreateText(resource, DescribeNextPage(template, variables, contentType, page + 1)));
        }
        else if (visible.Count == 0)
        {
            contents.Add(CreateText(resource, EmptyPageText));
        }

        return new ReadResourceResult
        {
            Contents = contents,
        };
    }

    // A path that ends with {contentType} has room for a query after the type, and one with {page} needs none.
    private static bool TakesPageInQuery(string template, IReadOnlyDictionary<string, string> variables)
    {
        return !variables.ContainsKey(PageVariable) &&
            template.EndsWith($"{{{ContentTypeVariable}}}", StringComparison.OrdinalIgnoreCase);
    }

    // The library reads the whole of Article?page=2 as the type.
    private static (string ContentType, string Page) SplitPageQuery(string contentType)
    {
        var index = contentType?.IndexOf(PageQuery, StringComparison.Ordinal) ?? -1;

        return index < 0
            ? (contentType, null)
            : (contentType.Substring(0, index), contentType.Substring(index + PageQuery.Length));
    }

    private static TextResourceContents CreateText(McpResource resource, string text)
    {
        return new TextResourceContents
        {
            Uri = resource.Resource.Uri,
            MimeType = "text/plain",
            Text = text,
        };
    }

    // Says where the next page is, in the resource's own address with the values the caller gave. An address ends the text,
    // so nothing after it is taken for a part of it.
    private static string DescribeNextPage(string template, IReadOnlyDictionary<string, string> variables, string contentType, int nextPage)
    {
        if (nextPage > MaxPage)
        {
            return $"More items of this type follow, but the list ends at page {MaxPage}.";
        }

        var page = nextPage.ToString(CultureInfo.InvariantCulture);
        var takesPageInQuery = TakesPageInQuery(template, variables);

        if (!takesPageInQuery && !variables.ContainsKey(PageVariable))
        {
            return $"More items of this type follow from page {page}, but the path of this resource has no place for a page. Add {{page}} to the path to read them.";
        }

        var values = new Dictionary<string, string>(variables, StringComparer.OrdinalIgnoreCase)
        {
            [ContentTypeVariable] = contentType,
            [PageVariable] = page,
        };
        var address = template;

        foreach (var (name, value) in values)
        {
            address = address.Replace($"{{{name}}}", Uri.EscapeDataString(value), StringComparison.OrdinalIgnoreCase);
        }

        if (takesPageInQuery)
        {
            address += PageQuery + page;
        }

        return $"More items of this type follow: read page {page} at {address}";
    }
}

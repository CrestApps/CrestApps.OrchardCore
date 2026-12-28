using System.Text.Json;
using CrestApps.Core.AI.Mcp;
using CrestApps.Core.AI.Mcp.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using ModelContextProtocol.Protocol;
using OrchardCore.ContentManagement;
using OrchardCore.ContentManagement.Records;
using OrchardCore.Json;
using YesSql;

namespace CrestApps.OrchardCore.AI.Mcp.Handlers;

/// <summary>
/// Handles content-type resources by listing the published content items of a given type that the caller may view.
/// Supported variable: {contentType} - the content type to query.
/// </summary>
public sealed class ContentByTypeResourceTypeHandler : McpResourceTypeHandlerBase
{
    public const string TypeName = "content-type";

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
        variables.TryGetValue("contentType", out var contentType);

        if (string.IsNullOrEmpty(contentType))
        {
            return CreateErrorResult(resource.Resource.Uri, "Content type is required. Include {contentType} in the URI pattern.");
        }

        if (_logger.IsEnabled(LogLevel.Debug))
        {
            _logger.LogDebug("Reading content by type: {ContentType}", contentType);
        }

        var query = _session.Query<ContentItem, ContentItemIndex>()
            .Where(x => x.ContentType == contentType && x.Published);

        var caller = McpResourceCaller.Get(_services);
        var contentItems = new List<ContentItem>();

        foreach (var contentItem in await query.ListAsync(cancellationToken))
        {
            if (await McpResourceCaller.MayReadAsync(_authorizationService, caller, contentItem))
            {
                contentItems.Add(contentItem);
            }
        }

        if (_logger.IsEnabled(LogLevel.Debug))
        {
            _logger.LogDebug("Found {Count} content items of type {ContentType} the caller may view", contentItems.Count, contentType);
        }

        var json = JsonSerializer.Serialize(contentItems, _jsonOptions.SerializerOptions);

        return new ReadResourceResult
        {
            Contents =
            [
                new TextResourceContents
                {
                    Uri = resource.Resource.Uri,
                    MimeType = "application/json",
                    Text = json,
                }

            ]
        };
    }
}

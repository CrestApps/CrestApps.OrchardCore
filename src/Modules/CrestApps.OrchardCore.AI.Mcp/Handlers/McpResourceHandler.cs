using System.ComponentModel.DataAnnotations;
using System.Text.Json.Nodes;
using CrestApps.Core.AI.Mcp.Models;
using CrestApps.Core.Handlers;
using CrestApps.Core.Models;
using CrestApps.Core.Services;
using CrestApps.OrchardCore.AI.Mcp.Core;
using CrestApps.OrchardCore.Core.Handlers;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Localization;
using ModelContextProtocol.Protocol;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.AI.Mcp.Handlers;

internal sealed class McpResourceHandler : CatalogEntryAuditHandlerBase<McpResource>
{
    private readonly ICatalog<McpResource> _resources;

    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="McpResourceHandler"/> class.
    /// </summary>
    /// <param name="resources">The resources.</param>
    /// <param name="httpContextAccessor">The http context accessor.</param>
    /// <param name="clock">The clock.</param>
    /// <param name="stringLocalizer">The string localizer.</param>
    public McpResourceHandler(
        ICatalog<McpResource> resources,
        IHttpContextAccessor httpContextAccessor,
        IClock clock,
        IStringLocalizer<McpResourceHandler> stringLocalizer)
        : base(httpContextAccessor, clock)
    {
        _resources = resources;
        S = stringLocalizer;
    }

    protected override void SetCreated(McpResource entry, DateTime createdUtc, string ownerId, string author, bool hasUser)
    {
        entry.CreatedUtc = createdUtc;

        if (hasUser)
        {
            entry.OwnerId = ownerId;
            entry.Author = author;
        }
    }

    public override Task InitializingAsync(InitializingContext<McpResource> context, CancellationToken cancellationToken = default)
        => PopulateAsync(context.Model, context.Data, true);

    public override Task UpdatingAsync(UpdatingContext<McpResource> context, CancellationToken cancellationToken = default)
    {
        StampModified(context.Model);

        return PopulateAsync(context.Model, context.Data, false);
    }

    public override async Task ValidatingAsync(ValidatingContext<McpResource> context, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrEmpty(context.Model.Source))
        {
            context.Result.Fail(new ValidationResult(S["Resource type is required."], ["Source"]));
        }

        if (string.IsNullOrEmpty(context.Model.DisplayText))
        {
            context.Result.Fail(new ValidationResult(S["Display text is required."], ["DisplayText"]));
        }

        if (string.IsNullOrEmpty(context.Model.Resource?.Uri))
        {
            context.Result.Fail(new ValidationResult(S["URI is required."], ["Resource.Uri"]));
        }

        if (string.IsNullOrEmpty(context.Model.Resource?.Name))
        {
            context.Result.Fail(new ValidationResult(S["Name is required."], ["Resource.Name"]));
        }

        // The MCP settings list the exposed resources by id, so a resource named after another one's id would be exposed
        // with it by someone who may not change those settings.
        if (await McpResourceIds.IsAnotherResourceIdAsync(_resources, context.Model, context.Model.Resource?.Name, cancellationToken))
        {
            context.Result.Fail(new ValidationResult(S["The name can't be the id of a resource."], ["Resource.Name"]));
        }

        if (await McpResourceIds.IsAnotherResourceIdAsync(_resources, context.Model, context.Model.Resource?.Uri, cancellationToken))
        {
            context.Result.Fail(new ValidationResult(S["The URI can't be the id of a resource."], ["Resource.Uri"]));
        }
    }

    private Task PopulateAsync(McpResource entry, JsonNode data, bool isNew)
    {
        if (isNew)
        {
            StampCreated(entry);
        }

        var displayText = data?[nameof(McpResource.DisplayText)]?.ToString();

        if (!string.IsNullOrWhiteSpace(displayText))
        {
            entry.DisplayText = displayText;
        }

        // Populate the Resource from data if provided.
        var resourceData = data?[nameof(McpResource.Resource)];

        if (resourceData != null)
        {
            entry.Resource ??= new Resource
            {
                Uri = string.Empty,
                Name = string.Empty,
            };

            var uri = resourceData[nameof(Resource.Uri)]?.ToString();
            if (!string.IsNullOrWhiteSpace(uri))
            {
                // Accept either a relative path segment or an already-expanded MCP URI.
                entry.Resource.Uri = IsFullUri(uri, entry.Source)
                    ? uri
                    : BuildUri(entry.Source, entry.ItemId, uri);
            }

            var name = resourceData[nameof(Resource.Name)]?.ToString();
            if (!string.IsNullOrWhiteSpace(name))
            {
                entry.Resource.Name = name;
            }

            var description = resourceData[nameof(Resource.Description)]?.ToString();
            if (!string.IsNullOrWhiteSpace(description))
            {
                entry.Resource.Description = description;
            }

            var mimeType = resourceData[nameof(Resource.MimeType)]?.ToString();
            if (!string.IsNullOrWhiteSpace(mimeType))
            {
                entry.Resource.MimeType = mimeType;
            }
        }

        // Always derive the MCP resource title from the display text.
        if (entry.Resource is not null)
        {
            entry.Resource.Title = entry.DisplayText;
        }

        // Who may list and read the resource comes with recipes and deployments; the source's own properties are
        // taken by the source's handler.
        McpPromptHandler.PopulateAccess(entry, data);

        return Task.CompletedTask;
    }

    /// <summary>
    /// Builds the full resource URI from source type, item ID, and user-provided path.
    /// Format: {source}://{itemId}/{path} or {source}://{itemId} when path is empty.
    /// </summary>
    internal static string BuildUri(string source, string itemId, string path)
        => McpResourceUris.Build(source, itemId, path);

    /// <summary>
    /// Extracts the user-provided path portion from a full resource URI.
    /// Given "file://abc123/docs/{fileName}", returns "docs/{fileName}".
    /// </summary>
    internal static string ExtractPath(string uri, string source, string itemId)
        => McpResourceUris.ExtractPath(uri, source, itemId);

    private static bool IsFullUri(string value, string source)
        => Uri.TryCreate(value, UriKind.Absolute, out var uri) &&
            string.Equals(uri.Scheme, source, StringComparison.OrdinalIgnoreCase);
}

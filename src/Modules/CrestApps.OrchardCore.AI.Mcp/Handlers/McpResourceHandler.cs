using System.ComponentModel.DataAnnotations;
using System.Text.Json;
using System.Text.Json.Nodes;
using CrestApps.Core;
using CrestApps.Core.AI.Mcp.Models;
using CrestApps.Core.Handlers;
using CrestApps.Core.Models;
using CrestApps.OrchardCore.AI.Core.Recipes;
using CrestApps.OrchardCore.AI.Mcp.Core;
using CrestApps.OrchardCore.Core.Handlers;
using CrestApps.OrchardCore.Core.Security;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Options;
using ModelContextProtocol.Protocol;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.AI.Mcp.Handlers;

internal sealed class McpResourceHandler : CatalogEntryAuditHandlerBase<McpResource>
{
    private readonly IDataProtectionProvider _dataProtectionProvider;
    private readonly McpResourceSecretOptions _secretOptions;

    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="McpResourceHandler"/> class.
    /// </summary>
    /// <param name="httpContextAccessor">The http context accessor.</param>
    /// <param name="clock">The clock.</param>
    /// <param name="dataProtectionProvider">The data protection provider.</param>
    /// <param name="secretOptions">The purposes the credentials of each resource type are protected for.</param>
    /// <param name="stringLocalizer">The string localizer.</param>
    public McpResourceHandler(
        IHttpContextAccessor httpContextAccessor,
        IClock clock,
        IDataProtectionProvider dataProtectionProvider,
        IOptions<McpResourceSecretOptions> secretOptions,
        IStringLocalizer<McpResourceHandler> stringLocalizer)
        : base(httpContextAccessor, clock)
    {
        _dataProtectionProvider = dataProtectionProvider;
        _secretOptions = secretOptions.Value;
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

    public override Task ValidatingAsync(ValidatingContext<McpResource> context, CancellationToken cancellationToken = default)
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

        return Task.CompletedTask;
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

        if (data?[nameof(McpResource.Properties)] is JsonObject properties)
        {
            PopulateProperties(entry, properties);
        }

        return Task.CompletedTask;
    }

    private void PopulateProperties(McpResource entry, JsonObject properties)
    {
        // A copy, matched ignoring case as the properties are, that the other handlers of the data never see.
        var incoming = JsonNode.Parse(properties.ToJsonString(), new JsonNodeOptions { PropertyNameCaseInsensitive = true }).AsObject();

        foreach (var (name, value) in incoming)
        {
            if (value is JsonObject metadata)
            {
                ProtectCredentials(name, metadata);
            }
        }

        // An export carries no credential, so one the data leaves out or empty stays as it is stored.
        var stored = JsonSerializer.SerializeToNode(entry.Properties, ExtensibleEntityExtensions.JsonSerializerOptions) as JsonObject;

        IngestionSourceSecrets.KeepStored(incoming, stored);

        foreach (var (name, value) in incoming)
        {
            entry.Properties[name] = value?.DeepClone();
        }
    }

    private void ProtectCredentials(string metadataName, JsonObject metadata)
    {
        _secretOptions.DataProtectionPurposes.TryGetValue(metadataName, out var purpose);

        var credentials = metadata
            .Where(member => IngestionSourceSecrets.IsSecret(member.Key) && member.Value?.GetValueKind() == JsonValueKind.String)
            .Select(member => (member.Key, Value: member.Value.GetValue<string>()))
            .ToArray();

        foreach (var (name, value) in credentials)
        {
            // Without a purpose the feature that reads the credential is off, and clear text is never stored.
            if (purpose is null || string.IsNullOrWhiteSpace(value))
            {
                metadata.Remove(name);

                continue;
            }

            metadata[name] = _dataProtectionProvider.ApplySecret(purpose, existing: null, value);
        }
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

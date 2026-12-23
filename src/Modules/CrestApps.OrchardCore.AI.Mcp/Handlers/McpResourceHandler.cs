using System.ComponentModel.DataAnnotations;
using System.Text.Json;
using System.Text.Json.Nodes;
using CrestApps.Core;
using CrestApps.Core.AI.Mcp.Models;
using CrestApps.Core.Handlers;
using CrestApps.Core.Models;
using CrestApps.Core.Services;
using CrestApps.Core.Support;
using CrestApps.OrchardCore.AI.Core.Recipes;
using CrestApps.OrchardCore.AI.Mcp.Core;
using CrestApps.OrchardCore.Core.Handlers;
using CrestApps.OrchardCore.Core.Security;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using ModelContextProtocol.Protocol;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.AI.Mcp.Handlers;

internal sealed class McpResourceHandler : CatalogEntryAuditHandlerBase<McpResource>
{
    private readonly ICatalog<McpResource> _resources;
    private readonly IDataProtectionProvider _dataProtectionProvider;
    private readonly McpResourceSecretOptions _secretOptions;
    private readonly ILogger _logger;

    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="McpResourceHandler"/> class.
    /// </summary>
    /// <param name="resources">The resources.</param>
    /// <param name="httpContextAccessor">The http context accessor.</param>
    /// <param name="clock">The clock.</param>
    /// <param name="dataProtectionProvider">The data protection provider.</param>
    /// <param name="secretOptions">The descriptions of the credentials of each resource type.</param>
    /// <param name="logger">The logger.</param>
    /// <param name="stringLocalizer">The string localizer.</param>
    public McpResourceHandler(
        ICatalog<McpResource> resources,
        IHttpContextAccessor httpContextAccessor,
        IClock clock,
        IDataProtectionProvider dataProtectionProvider,
        IOptions<McpResourceSecretOptions> secretOptions,
        ILogger<McpResourceHandler> logger,
        IStringLocalizer<McpResourceHandler> stringLocalizer)
        : base(httpContextAccessor, clock)
    {
        _resources = resources;
        _dataProtectionProvider = dataProtectionProvider;
        _secretOptions = secretOptions.Value;
        _logger = logger;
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

        if (data?[nameof(McpResource.Properties)] is JsonObject properties)
        {
            PopulateProperties(entry, properties);
        }

        // Who may list and read the resource comes with recipes and deployments too.
        McpPromptHandler.PopulateAccess(entry, data);

        return Task.CompletedTask;
    }

    private void PopulateProperties(McpResource entry, JsonObject properties)
    {
        // Copies, matched ignoring case as the properties are, that the other handlers of the data never see.
        var incoming = Copy(properties);
        // PopulateAccess takes the access rule, and only a whole one.
        incoming.Remove(nameof(McpCapabilityAccessMetadata));
        var stored = Copy(JsonSerializer.SerializeToNode(entry.Properties, ExtensibleEntityExtensions.JsonSerializerOptions) as JsonObject);

        // The names of secrets sit under the names of their credentials, and are not values to protect.
        var bringsReferences = incoming.TryGetPropertyValue(nameof(SecretReferences), out var references);

        AddSettingsLeftOut(incoming, stored);
        RemoveCredentialsOfAnotherServer(entry, incoming, stored);

        incoming.Remove(nameof(SecretReferences));

        foreach (var name in incoming.Select(member => member.Key).ToArray())
        {
            ProtectCredentials(entry, incoming, name);
        }

        if (bringsReferences)
        {
            incoming[nameof(SecretReferences)] = references?.DeepClone();
        }

        // An export carries no credential, so one the data leaves out or empty stays as it is stored.
        IngestionSourceSecrets.KeepStored(incoming, stored);

        foreach (var (name, value) in incoming)
        {
            if (IsReferences(name))
            {
                entry.MergeSecretReferences(value);

                continue;
            }

            // Removed first, because the dictionary keeps the spelling of a name it already has.
            entry.Properties.Remove(name);
            entry.Properties[name] = value?.DeepClone();
        }
    }

    // Settings without a host are not a whole connection, so the ones they leave out stay as they are stored.
    private void AddSettingsLeftOut(JsonObject incoming, JsonObject stored)
    {
        foreach (var credentials in _secretOptions.Metadata.Values)
        {
            if (incoming[credentials.MetadataName] is not JsonObject metadata ||
                stored[credentials.MetadataName] is not JsonObject storedMetadata ||
                metadata.ContainsKey(credentials.HostName))
            {
                continue;
            }

            foreach (var (name, value) in storedMetadata)
            {
                if (!metadata.ContainsKey(name) && !IsCredential(name, value))
                {
                    metadata[name] = value?.DeepClone();
                }
            }
        }
    }

    // A credential was entered for one server. An import that names another server must not have it sent there.
    private void RemoveCredentialsOfAnotherServer(McpResource entry, JsonObject incoming, JsonObject stored)
    {
        var named = SecretReferencesExtensions.GetCredentialsInSecrets(incoming).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var referenced = SecretReferencesExtensions.GetCredentialsInSecrets(stored).Where(credential => !named.Contains(credential)).ToArray();

        foreach (var (name, value) in incoming)
        {
            if (IsReferences(name))
            {
                continue;
            }

            // The name of a secret can be stored without the settings it is for, and must not go to the first server named.
            var storedMetadata = stored[name] as JsonObject ?? [];

            // Data that clears the settings leaves the server too, or the next import could name another one unnoticed.
            var metadata = value as JsonObject ?? [];
            var before = storedMetadata.DeepClone().AsObject();
            var brought = FindCredentials(metadata)
                .Where(found => !string.IsNullOrWhiteSpace(found.Holder[found.Credential].ToString()))
                .Select(found => found.Credential)
                .ToHashSet(StringComparer.OrdinalIgnoreCase);

            foreach (var (holder, credential) in FindCredentials(storedMetadata))
            {
                if (!IsSameServer(name, before, metadata, credential))
                {
                    holder.Remove(credential);
                    LogNotKept(entry, credential, brought);
                }
            }

            foreach (var credential in referenced.Where(credential => MayHold(entry, name, credential)))
            {
                if (!IsSameServer(name, before, metadata, credential))
                {
                    entry.SetSecretName(credential, null);
                    LogNotKept(entry, credential, brought);
                }
            }
        }
    }

    // The names of secrets don't say which settings they are for. Settings no enabled feature describes may hold any of them,
    // except one that belongs to the settings a feature describes for this type of resource.
    private bool MayHold(McpResource entry, string metadataName, string credential)
        => _secretOptions.Metadata.TryGetValue(metadataName, out var credentials)
            ? credentials.MemberNames.Contains(credential)
            : !_secretOptions.Metadata.Values.Any(described => described.ResourceType == entry.Source && described.MemberNames.Contains(credential));

    private bool IsSameServer(string metadataName, JsonObject stored, JsonObject incoming, string credential)
    {
        if (_secretOptions.Metadata.TryGetValue(metadataName, out var credentials))
        {
            return credentials.IsSameServer(stored, incoming, credential);
        }

        // The feature that knows which members are the address is off, so any other setting may be part of it.
        return JsonNode.DeepEquals(WithoutCredentials(stored), WithoutCredentials(incoming));
    }

    private void ProtectCredentials(McpResource entry, JsonObject properties, string name)
    {
        // Without a purpose the feature that reads the credential is off, and clear text is never stored.
        var purpose = _secretOptions.Metadata.TryGetValue(name, out var credentials) ? credentials.DataProtectionPurpose : null;

        if (credentials is not null && properties[name] is JsonObject metadata)
        {
            // A credential is text, so a list or an object in its place can't be read back, and would be stored as it is.
            foreach (var member in metadata.Where(member => IngestionSourceSecrets.IsSecret(member.Key) && member.Value is JsonObject or JsonArray).Select(member => member.Key).ToArray())
            {
                metadata.Remove(member);
                LogNotImported(entry, member, name, "it is not text");
            }
        }

        var found = IsCredential(name, properties[name])
            ? [(properties, name)]
            : FindCredentials(properties[name]);

        foreach (var (holder, credential) in found)
        {
            var value = holder[credential].ToString();

            holder.Remove(credential);

            if (string.IsNullOrWhiteSpace(value))
            {
                continue;
            }

            if (purpose is null)
            {
                LogNotImported(entry, credential, name, "no enabled feature protects it");

                continue;
            }

            holder[credential] = _dataProtectionProvider.ApplySecret(purpose, existing: null, value);

            // The secret would be used instead of the new value. One the data names is set again afterwards.
            entry.SetSecretName(credential, null);
        }
    }

    // The id of a new resource is only set after its properties, so the title says which one it is.
    private void LogNotImported(McpResource entry, string credential, string metadataName, string reason)
        => _logger.LogWarning(
            "The credential '{Credential}' in '{Metadata}' of the MCP resource '{Resource}' was not imported, because {Reason}.",
            credential.SanitizeLogValue(),
            metadataName.SanitizeLogValue(),
            entry.DisplayText.SanitizeLogValue(),
            reason);

    private void LogNotKept(McpResource entry, string credential, HashSet<string> brought)
    {
        if (brought.Contains(credential))
        {
            return;
        }

        _logger.LogWarning(
            "The stored credential '{Credential}' of the MCP resource '{ResourceId}' was removed, because an import changed the server it was entered for. Enter it again.",
            credential.SanitizeLogValue(),
            entry.ItemId.SanitizeLogValue());
    }

    private static JsonObject WithoutCredentials(JsonObject metadata)
    {
        var copy = metadata.DeepClone().AsObject();

        foreach (var (holder, credential) in FindCredentials(copy))
        {
            holder.Remove(credential);
        }

        return copy;
    }

    // Every credential in a metadata object, at any depth, with the object that holds it.
    private static List<(JsonObject Holder, string Credential)> FindCredentials(JsonNode node)
    {
        var found = new List<(JsonObject, string)>();

        switch (node)
        {
            case JsonObject json:
                foreach (var (name, value) in json)
                {
                    if (IsCredential(name, value))
                    {
                        found.Add((json, name));
                    }
                    else
                    {
                        found.AddRange(FindCredentials(value));
                    }
                }

                break;
            case JsonArray array:
                found.AddRange(array.SelectMany(FindCredentials));

                break;
        }

        return found;
    }

    // A password of digits may be written as a number. A flag such as ValidateAnyCertificate is a setting.
    private static bool IsCredential(string name, JsonNode value)
        => IngestionSourceSecrets.IsSecret(name) && value?.GetValueKind() is JsonValueKind.String or JsonValueKind.Number;

    private static bool IsReferences(string name)
        => string.Equals(name, nameof(SecretReferences), StringComparison.OrdinalIgnoreCase);

    private JsonObject Copy(JsonObject properties)
    {
        var copy = CopyIgnoringCase(properties ?? []);

        // The exports find the settings by their exact names.
        foreach (var credentials in _secretOptions.Metadata.Values)
        {
            SetExactName(copy, credentials.MetadataName);

            foreach (var name in credentials.MemberNames)
            {
                SetExactName(copy[credentials.MetadataName] as JsonObject, name);
            }
        }

        return copy;
    }

    private static void SetExactName(JsonObject json, string name)
    {
        if (json is not null && json.TryGetPropertyValue(name, out var value))
        {
            json.Remove(name);
            json[name] = value;
        }
    }

    // When a name is there in two cases, the last one counts, as it does when the settings are read.
    private static JsonObject CopyIgnoringCase(JsonObject json)
    {
        var copy = new JsonObject(new JsonNodeOptions { PropertyNameCaseInsensitive = true });

        foreach (var (name, value) in json)
        {
            copy[name] = CopyNodeIgnoringCase(value);
        }

        return copy;
    }

    private static JsonNode CopyNodeIgnoringCase(JsonNode node)
        => node switch
        {
            JsonObject json => CopyIgnoringCase(json),
            JsonArray array => new JsonArray([.. array.Select(CopyNodeIgnoringCase)]),
            _ => node?.DeepClone(),
        };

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

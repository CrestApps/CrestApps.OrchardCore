using System.ComponentModel.DataAnnotations;
using System.Text.Json;
using System.Text.Json.Nodes;
using CrestApps.Core;
using CrestApps.Core.AI.A2A.Models;
using CrestApps.Core.AI.A2A.Services;
using CrestApps.Core.AI.Models;
using CrestApps.Core.Handlers;
using CrestApps.Core.Models;
using CrestApps.Core.Support;
using CrestApps.OrchardCore.AI.Core;
using CrestApps.OrchardCore.AI.Core.Recipes;
using CrestApps.OrchardCore.AI.Core.Services;
using CrestApps.OrchardCore.Core.Handlers;
using CrestApps.OrchardCore.Core.Security;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Logging;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.AI.A2A.Handlers;

internal sealed class A2AConnectionHandler : CatalogEntryAuditHandlerBase<A2AConnection>
{
    private static readonly (string Name, Action<A2AConnectionMetadata> Clear)[] _tokenEndpointCredentials =
    [
        (nameof(A2AConnectionMetadata.OAuth2ClientSecret), metadata => metadata.OAuth2ClientSecret = null),
        (nameof(A2AConnectionMetadata.OAuth2PrivateKey), metadata => metadata.OAuth2PrivateKey = null),
        (nameof(A2AConnectionMetadata.OAuth2ClientCertificate), metadata => metadata.OAuth2ClientCertificate = null),
        (nameof(A2AConnectionMetadata.OAuth2ClientCertificatePassword), metadata => metadata.OAuth2ClientCertificatePassword = null),
    ];

    private static readonly (string Name, Action<A2AConnectionMetadata> Clear)[] _credentials =
    [
        (nameof(A2AConnectionMetadata.ApiKey), metadata => metadata.ApiKey = null),
        (nameof(A2AConnectionMetadata.BasicPassword), metadata => metadata.BasicPassword = null),
        .. _tokenEndpointCredentials,
    ];

    private readonly IA2AAgentCardCacheService _cacheService;
    private readonly ILogger _logger;

    // The connections that lost a credential because the data moved them to another server.
    private readonly HashSet<A2AConnection> _moved = [];

    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="A2AConnectionHandler"/> class.
    /// </summary>
    /// <param name="httpContextAccessor">The HTTP context accessor.</param>
    /// <param name="cacheService">The cache service.</param>
    /// <param name="clock">The clock.</param>
    /// <param name="stringLocalizer">The string localizer.</param>
    /// <param name="logger">The logger.</param>
    public A2AConnectionHandler(
        IHttpContextAccessor httpContextAccessor,
        IA2AAgentCardCacheService cacheService,
        IClock clock,
        IStringLocalizer<A2AConnectionHandler> stringLocalizer,
        ILogger<A2AConnectionHandler> logger)
        : base(httpContextAccessor, clock)
    {
        _cacheService = cacheService;
        _logger = logger;
        S = stringLocalizer;
    }

    protected override void SetCreated(A2AConnection entry, DateTime createdUtc, string ownerId, string author, bool hasUser)
    {
        entry.CreatedUtc = createdUtc;

        if (hasUser)
        {
            entry.OwnerId = ownerId;
            entry.Author = author;
        }
    }

    public override Task InitializingAsync(InitializingContext<A2AConnection> context, CancellationToken cancellationToken = default)
        => PopulateAsync(context.Model, context.Data, true);

    public override Task UpdatingAsync(UpdatingContext<A2AConnection> context, CancellationToken cancellationToken = default)
    {
        StampModified(context.Model);

        return PopulateAsync(context.Model, context.Data, false);
    }

    public override Task UpdatedAsync(UpdatedContext<A2AConnection> context, CancellationToken cancellationToken = default)
    {
        _cacheService.Invalidate(context.Model.ItemId);

        return Task.CompletedTask;
    }

    public override Task DeletedAsync(DeletedContext<A2AConnection> context, CancellationToken cancellationToken = default)
    {
        _cacheService.Invalidate(context.Model.ItemId);

        return Task.CompletedTask;
    }

    public override Task ValidatingAsync(ValidatingContext<A2AConnection> context, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrEmpty(context.Model.DisplayText))
        {
            context.Result.Fail(new ValidationResult(S["The title is required."], [nameof(A2AConnection.DisplayText)]));
        }

        if (string.IsNullOrEmpty(context.Model.Endpoint))
        {
            context.Result.Fail(new ValidationResult(S["The endpoint is required."], [nameof(A2AConnection.Endpoint)]));
        }
        else if (!Uri.TryCreate(context.Model.Endpoint, UriKind.Absolute, out var uri) ||
            (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps))
        {
            context.Result.Fail(new ValidationResult(S["The endpoint must be a valid HTTP or HTTPS URL."], [nameof(A2AConnection.Endpoint)]));
        }

        if (_moved.Contains(context.Model) && LacksItsCredential(context.Model))
        {
            context.Result.Fail(new ValidationResult(
                S["The address changed to another server, so enter this credential again. The saved one is not sent to a new server."],
                [nameof(A2AConnection.Endpoint)]));
        }

        return Task.CompletedTask;
    }

    private Task PopulateAsync(A2AConnection connection, JsonNode data, bool isNew)
    {
        if (isNew)
        {
            StampCreated(connection);
        }

        _moved.Remove(connection);

        var displayText = data[nameof(A2AConnection.DisplayText)]?.ToString();

        if (!string.IsNullOrWhiteSpace(displayText))
        {
            connection.DisplayText = displayText;
        }

        var endpoint = data[nameof(A2AConnection.Endpoint)]?.ToString();
        var bringsEndpoint = !string.IsNullOrWhiteSpace(endpoint);

        // A copy that the other handlers of the data never see, matched ignoring case as the settings are read.
        var properties = data[nameof(A2AConnection.Properties)] is JsonObject brought
            ? RemoteConnectionCredentialGuard.CopyIgnoringCase(brought)
            : null;

        // Before the endpoint changes, so a failure here leaves the credentials with the server they were entered for.
        if (!isNew)
        {
            RemoveCredentialsOfAnotherServer(connection, bringsEndpoint ? endpoint : null, properties);
        }

        if (bringsEndpoint)
        {
            connection.Endpoint = endpoint;
        }

        if (properties is not null)
        {
            ApplyProperties(connection, properties, bringsEndpoint);
        }

        return Task.CompletedTask;
    }

    // A credential was entered for one server. An import that names another server must not have it sent there.
    private void RemoveCredentialsOfAnotherServer(A2AConnection connection, string endpoint, JsonObject properties)
    {
        var settings = properties?[nameof(A2AConnectionMetadata)] as JsonObject;

        // Data with neither, such as a recipe that only sets the title, says nothing about the servers.
        if (endpoint is null && settings is null)
        {
            return;
        }

        var hasSettings = TryGetStoredSettings(connection, out var stored);
        stored ??= new A2AConnectionMetadata();

        var movesEndpoint = CredentialDestination.IsAnotherServer(connection.Endpoint, endpoint ?? connection.Endpoint);
        var moved = _credentials;

        if (!movesEndpoint)
        {
            // Settings that come with the endpoint replace the stored ones, so without a token endpoint they remove it.
            string tokenEndpoint = null;

            if (settings is not null && settings.TryGetPropertyValue(nameof(A2AConnectionMetadata.OAuth2TokenEndpoint), out var value))
            {
                tokenEndpoint = value?.ToString();
            }
            else if (endpoint is null || settings is null)
            {
                tokenEndpoint = stored.OAuth2TokenEndpoint;
            }

            if (!CredentialDestination.IsAnotherServer(stored.OAuth2TokenEndpoint, tokenEndpoint))
            {
                return;
            }

            moved = _tokenEndpointCredentials;
        }

        // A secret the data names itself is for the new server.
        var named = SecretReferencesExtensions.GetCredentialsInSecrets(properties).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var before = JsonSerializer.SerializeToNode(stored) as JsonObject;

        foreach (var (name, clear) in moved)
        {
            var removed = before[name] is not null;

            clear(stored);

            // The stored text sent back is not the credential entered again: it is the encrypted one itself. A blank one is
            // none either.
            if (settings?[name]?.ToString() is { } brought && (string.IsNullOrWhiteSpace(brought) || string.Equals(brought, before[name]?.ToString(), StringComparison.Ordinal)))
            {
                settings.Remove(name);
            }

            if (!named.Contains(name))
            {
                removed |= connection.GetStoredSecret(name, protectedValue: null).SecretName is not null;
                connection.SetSecretName(name, null);
            }

            if (removed && string.IsNullOrEmpty(settings?[name]?.ToString()) && !named.Contains(name))
            {
                _moved.Add(connection);

                _logger.LogWarning(
                    "The stored credential '{Credential}' of the A2A connection '{ConnectionId}' was removed, because an import changed the server it was entered for. Enter it again.",
                    name,
                    connection.ItemId.SanitizeLogValue());
            }
        }

        // A custom header often carries a credential too.
        if (movesEndpoint && stored.AdditionalHeaders is { Count: > 0 })
        {
            _moved.Add(connection);
            stored.AdditionalHeaders = null;
        }

        if (hasSettings)
        {
            connection.Put(stored);
        }
    }

    private static bool LacksItsCredential(A2AConnection connection)
    {
        var metadata = connection.GetOrCreate<A2AConnectionMetadata>();

        if (metadata.AuthenticationType == ClientAuthenticationType.CustomHeaders)
        {
            return metadata.AdditionalHeaders is not { Count: > 0 } headers || headers.Values.Any(string.IsNullOrWhiteSpace);
        }

        return ConnectionAuthServers.GetCredentials(metadata.AuthenticationType) is [var required, ..] &&
            connection.GetStoredSecret(required, protectedValue: null).SecretName is null &&
            string.IsNullOrEmpty((JsonSerializer.SerializeToNode(metadata) as JsonObject)?[required]?.ToString());
    }

    // Stored settings that can't be read can't be compared with the imported ones, so none of them are kept. Left in place,
    // no import could repair the connection.
    private bool TryGetStoredSettings(A2AConnection connection, out A2AConnectionMetadata stored)
    {
        try
        {
            return connection.TryGet(out stored);
        }
        catch (JsonException ex)
        {
            _logger.LogWarning(ex, "The stored settings of the A2A connection '{ConnectionId}' can't be read, so none of them are kept.", connection.ItemId.SanitizeLogValue());

            connection.Remove<A2AConnectionMetadata>();
            stored = null;

            return false;
        }
    }

    private static void ApplyProperties(A2AConnection connection, JsonObject properties, bool bringsEndpoint)
    {
        if (properties[nameof(A2AConnectionMetadata)] is JsonObject settings &&
            connection.TryGet<A2AConnectionMetadata>(out var stored))
        {
            KeepStoredSettings(settings, JsonSerializer.SerializeToNode(stored, ExtensibleEntityExtensions.JsonSerializerOptions).AsObject(), bringsEndpoint);
        }

        connection.Properties ??= new Dictionary<string, object>();

        foreach (var (name, value) in properties)
        {
            // A recipe that names one secret keeps the others, such as the one of a certificate's password.
            if (string.Equals(name, nameof(SecretReferences), StringComparison.OrdinalIgnoreCase))
            {
                connection.MergeSecretReferences(value);

                continue;
            }

            connection.Properties[name] = value?.DeepClone();
        }
    }

    // A recipe carries no stored credential, so one it leaves out or empty stays. A deployment plan leaves the custom headers
    // out too, because they can hold one, so they also stay; an empty object removes them. Data without the endpoint is not a
    // whole connection, so the other settings it leaves out stay too.
    private static void KeepStoredSettings(JsonObject settings, JsonObject stored, bool bringsEndpoint)
    {
        foreach (var (name, value) in stored)
        {
            var isCredential = string.Equals(name, nameof(A2AConnectionMetadata.AdditionalHeaders), StringComparison.OrdinalIgnoreCase)
                ? value is JsonObject
                : IngestionSourceSecrets.IsSecret(name) && value?.GetValueKind() == JsonValueKind.String;
            var leftOut = !settings.TryGetPropertyValue(name, out var brought) ||
                (isCredential && string.IsNullOrEmpty(brought?.ToString()));

            if (leftOut && (isCredential || !bringsEndpoint))
            {
                // Removed first, because the object keeps the spelling of a name it already has.
                settings.Remove(name);
                settings[name] = value?.DeepClone();
            }
        }

        // A header without a value keeps the stored one too, because its value is often a token.
        if (settings[nameof(A2AConnectionMetadata.AdditionalHeaders)] is JsonObject headers &&
            stored[nameof(A2AConnectionMetadata.AdditionalHeaders)] is JsonObject storedHeaders)
        {
            foreach (var name in headers.Where(header => string.IsNullOrWhiteSpace(header.Value?.ToString()) && storedHeaders.ContainsKey(header.Key)).Select(header => header.Key).ToArray())
            {
                headers[name] = storedHeaders[name]?.DeepClone();
            }
        }
    }
}

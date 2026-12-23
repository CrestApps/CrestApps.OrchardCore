using System.ComponentModel.DataAnnotations;
using System.Text.Json;
using System.Text.Json.Nodes;
using CrestApps.Core;
using CrestApps.Core.AI.A2A.Models;
using CrestApps.Core.AI.A2A.Services;
using CrestApps.Core.Handlers;
using CrestApps.Core.Models;
using CrestApps.Core.Support;
using CrestApps.OrchardCore.AI.Core;
using CrestApps.OrchardCore.Core.Handlers;
using CrestApps.OrchardCore.Core.Security;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Logging;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.AI.A2A.Handlers;

internal sealed class A2AConnectionHandler : CatalogEntryAuditHandlerBase<A2AConnection>
{
    private readonly IA2AAgentCardCacheService _cacheService;
    private readonly ILogger _logger;

    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="A2AConnectionHandler"/> class.
    /// </summary>
    /// <param name="httpContextAccessor">The HTTP context accessor.</param>
    /// <param name="cacheService">The cache service.</param>
    /// <param name="clock">The clock.</param>
    /// <param name="logger">The logger.</param>
    /// <param name="stringLocalizer">The string localizer.</param>
    public A2AConnectionHandler(
        IHttpContextAccessor httpContextAccessor,
        IA2AAgentCardCacheService cacheService,
        IClock clock,
        ILogger<A2AConnectionHandler> logger,
        IStringLocalizer<A2AConnectionHandler> stringLocalizer)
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

    public override async Task UpdatingAsync(UpdatingContext<A2AConnection> context, CancellationToken cancellationToken = default)
    {
        StampModified(context.Model);

        var storedEndpoint = context.Model.Endpoint;
        var stored = ReadAuthentication(context.Model);

        await PopulateAsync(context.Model, context.Data, false);

        RemoveCredentialsOfAnotherServer(context.Model, context.Data, storedEndpoint, stored);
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

        return Task.CompletedTask;
    }

    private Task PopulateAsync(A2AConnection connection, JsonNode data, bool isNew)
    {
        if (isNew)
        {
            StampCreated(connection);
        }

        var displayText = data[nameof(A2AConnection.DisplayText)]?.ToString();

        if (!string.IsNullOrWhiteSpace(displayText))
        {
            connection.DisplayText = displayText;
        }

        var endpoint = data[nameof(A2AConnection.Endpoint)]?.ToString();

        if (!string.IsNullOrWhiteSpace(endpoint))
        {
            connection.Endpoint = endpoint;
        }

        var properties = data[nameof(A2AConnection.Properties)]?.AsObject();

        if (properties is not null)
        {
            connection.Properties ??= new Dictionary<string, object>();

            foreach (var prop in properties)
            {
                // A recipe that names one secret keeps the others, such as the one of a certificate's password.
                if (string.Equals(prop.Key, nameof(SecretReferences), StringComparison.OrdinalIgnoreCase))
                {
                    connection.MergeSecretReferences(prop.Value);

                    continue;
                }

                connection.Properties[prop.Key] = prop.Value?.DeepClone();
            }
        }

        return Task.CompletedTask;
    }

    /// <summary>
    /// Removes the stored credentials, and the names of the secrets that hold them, when the data of a recipe moved the
    /// connection to another server. A credential was entered for one server, so data that names another must bring its own.
    /// </summary>
    private void RemoveCredentialsOfAnotherServer(A2AConnection connection, JsonNode data, string storedEndpoint, JsonObject stored)
    {
        const string tokenEndpoint = nameof(A2AConnectionMetadata.OAuth2TokenEndpoint);

        var current = ReadAuthentication(connection);

        // Without readable settings the servers can't be compared, so nothing that is stored is kept.
        var moved = stored is null || current is null
            ? ConnectionAuthCredentials.Names
            : ConnectionAuthCredentials.GetMoved(storedEndpoint, connection.Endpoint, stored[tokenEndpoint]?.ToString(), current[tokenEndpoint]?.ToString());

        if (moved.Count == 0)
        {
            return;
        }

        // A secret the data names itself is for the new server.
        var named = SecretReferencesExtensions.GetCredentialsInSecrets(data[nameof(A2AConnection.Properties)] as JsonObject).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var changed = false;

        foreach (var credential in moved)
        {
            var removed = false;

            // Settings the data brings replace the stored ones, so a value that is still the same is the stored one.
            if (stored?[credential] is { } value && value.ToString().Length > 0 && JsonNode.DeepEquals(value, current?[credential]))
            {
                removed = changed = current.Remove(credential);
            }

            if (!named.Contains(credential) && connection.GetStoredSecret(credential, protectedValue: null).IsSet)
            {
                connection.SetSecretName(credential, null);
                removed = true;
            }

            if (removed)
            {
                _logger.LogWarning(
                    "The stored credential '{Credential}' of the A2A connection '{ConnectionId}' was removed, because an import changed the server it was entered for. Enter it again.",
                    credential,
                    connection.ItemId.SanitizeLogValue());
            }
        }

        if (changed)
        {
            connection.Put(current.Deserialize<A2AConnectionMetadata>());
        }
    }

    private static JsonObject ReadAuthentication(A2AConnection connection)
    {
        try
        {
            return JsonSerializer.SerializeToNode(connection.GetOrCreate<A2AConnectionMetadata>()) as JsonObject;
        }
        catch (Exception ex) when (ex is JsonException or InvalidOperationException or NotSupportedException)
        {
            return null;
        }
    }
}

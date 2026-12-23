using System.Text.Json;
using System.Text.Json.Nodes;
using CrestApps.Core;
using CrestApps.Core.AI.Mcp.Models;
using CrestApps.Core.Handlers;
using CrestApps.Core.Models;
using CrestApps.Core.Support;
using CrestApps.OrchardCore.AI.Core;
using CrestApps.OrchardCore.Core.Security;
using Microsoft.Extensions.Logging;

namespace CrestApps.OrchardCore.AI.Mcp.Handlers;

/// <summary>
/// Prepares the data of a recipe for the settings handler of CrestApps.Core, which it runs before. That handler finds the
/// settings by their exact names, so names written in another case are corrected. It also keeps a stored credential the
/// data leaves out, so one that was entered for another server is removed first. A handler that throws is only logged and
/// the next one still runs, so when the servers can't be compared nothing that is stored is kept.
/// </summary>
internal sealed class McpConnectionImportHandler : CatalogEntryHandlerBase<McpConnection>
{
    private static readonly string[] _sseNames = GetNames<SseMcpConnectionMetadata>();
    private static readonly string[] _stdioNames = GetNames<StdioMcpConnectionMetadata>();

    private static readonly string[] _tokenEndpointCredentials =
    [
        nameof(SseMcpConnectionMetadata.OAuth2ClientSecret),
        nameof(SseMcpConnectionMetadata.OAuth2PrivateKey),
        nameof(SseMcpConnectionMetadata.OAuth2ClientCertificate),
        nameof(SseMcpConnectionMetadata.OAuth2ClientCertificatePassword),
    ];

    private static readonly string[] _credentials =
    [
        nameof(SseMcpConnectionMetadata.ApiKey),
        nameof(SseMcpConnectionMetadata.BasicPassword),
        .. _tokenEndpointCredentials,
    ];

    private readonly ILogger _logger;

    /// <summary>
    /// Initializes a new instance of the <see cref="McpConnectionImportHandler"/> class.
    /// </summary>
    /// <param name="logger">The logger.</param>
    public McpConnectionImportHandler(ILogger<McpConnectionImportHandler> logger)
    {
        _logger = logger;
    }

    public override Task InitializingAsync(InitializingContext<McpConnection> context, CancellationToken cancellationToken = default)
    {
        CorrectNames(context.Data);

        return Task.CompletedTask;
    }

    public override Task UpdatingAsync(UpdatingContext<McpConnection> context, CancellationToken cancellationToken = default)
    {
        CorrectNames(context.Data);

        if (context.Data is JsonObject data)
        {
            RemoveCredentialsOfAnotherServer(context.Model, data);
        }

        return Task.CompletedTask;
    }

    /// <summary>
    /// Returns whether the data of an update has a setting of a remote connection, at the top or in its settings object.
    /// </summary>
    /// <param name="data">The data of the update.</param>
    /// <param name="name">The name of the setting.</param>
    internal static bool BringsSetting(JsonObject data, string name)
        => data.ContainsKey(name) || GetSettings<SseMcpConnectionMetadata>(data)?.ContainsKey(name) == true;

    private void RemoveCredentialsOfAnotherServer(McpConnection connection, JsonObject data)
    {
        // Data without any setting, such as a recipe that only sets the title, says nothing about the server.
        if (!_sseNames.Any(name => BringsSetting(data, name)))
        {
            return;
        }

        try
        {
            var stored = connection.GetOrCreate<SseMcpConnectionMetadata>();

            RemoveCredentials(connection, stored, data, GetMovedCredentials(stored, data));
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "The stored settings of the MCP connection '{ConnectionId}' can't be compared with the imported ones, so none of them are kept.", connection.ItemId.SanitizeLogValue());

            connection.Remove<SseMcpConnectionMetadata>();
            RemoveCredentials(connection, stored: null, data, _credentials);
        }
    }

    private static string[] GetMovedCredentials(SseMcpConnectionMetadata stored, JsonObject data)
    {
        var settings = GetSettings<SseMcpConnectionMetadata>(data);
        var endpoint = data.TryGetUriValue(settings, nameof(SseMcpConnectionMetadata.Endpoint), out var newEndpoint) ? newEndpoint : stored.Endpoint;

        if (Moves(stored.Endpoint?.ToString(), endpoint?.ToString()))
        {
            return _credentials;
        }

        // Data that has the endpoint describes the whole connection, so without a token endpoint it removes the stored one.
        if (!data.TryGetTrimmedStringValue(settings, nameof(SseMcpConnectionMetadata.OAuth2TokenEndpoint), out var tokenEndpoint) &&
            !BringsSetting(data, nameof(SseMcpConnectionMetadata.Endpoint)))
        {
            tokenEndpoint = stored.OAuth2TokenEndpoint;
        }

        return Moves(stored.OAuth2TokenEndpoint, tokenEndpoint) ? _tokenEndpointCredentials : [];
    }

    // An address that was cleared by an earlier import leaves the names of the secrets behind, so a new one is a move too.
    private static bool Moves(string stored, string next)
        => string.IsNullOrWhiteSpace(stored)
            ? !string.IsNullOrWhiteSpace(next)
            : !CredentialDestination.IsSameServer(stored, next);

    private void RemoveCredentials(McpConnection connection, SseMcpConnectionMetadata stored, JsonObject data, string[] credentials)
    {
        if (credentials.Length == 0)
        {
            return;
        }

        var metadata = stored is null ? null : JsonSerializer.SerializeToNode(stored) as JsonObject;

        // A secret the data names itself is for the new server.
        var named = SecretReferencesExtensions.GetCredentialsInSecrets(data[nameof(McpConnection.Properties)] as JsonObject).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var settings = GetSettings<SseMcpConnectionMetadata>(data);

        foreach (var credential in credentials)
        {
            var removed = metadata?[credential] is not null;

            metadata?.Remove(credential);

            if (named.Contains(credential))
            {
                continue;
            }

            removed |= connection.GetStoredSecret(credential, protectedValue: null).SecretName is not null;
            connection.SetSecretName(credential, null);

            if (removed && !(data.TryGetTrimmedStringValue(settings, credential, out var brought) && brought is not null))
            {
                _logger.LogWarning(
                    "The stored credential '{Credential}' of the MCP connection '{ConnectionId}' was removed, because an import changed the server it was entered for. Enter it again.",
                    credential,
                    connection.ItemId.SanitizeLogValue());
            }
        }

        if (metadata is not null && connection.Has<SseMcpConnectionMetadata>())
        {
            connection.Put(metadata.Deserialize<SseMcpConnectionMetadata>());
        }
    }

    private static void CorrectNames(JsonNode data)
    {
        if ((data as JsonObject)?[nameof(McpConnection.Properties)] is not JsonObject properties)
        {
            return;
        }

        CorrectNames(properties, [nameof(SseMcpConnectionMetadata), nameof(StdioMcpConnectionMetadata)]);
        CorrectNames(properties[nameof(SseMcpConnectionMetadata)] as JsonObject, _sseNames);
        CorrectNames(properties[nameof(StdioMcpConnectionMetadata)] as JsonObject, _stdioNames);

        // A key of digits may be written as a number. As text, every handler sees that the data brings a credential.
        if (properties[nameof(SseMcpConnectionMetadata)] is JsonObject settings)
        {
            foreach (var credential in _credentials.Where(name => settings[name]?.GetValueKind() == JsonValueKind.Number))
            {
                settings[credential] = settings[credential].ToString();
            }
        }
    }

    private static void CorrectNames(JsonObject json, string[] names)
    {
        foreach (var written in json?.Select(member => member.Key).ToArray() ?? [])
        {
            var name = names.FirstOrDefault(name => string.Equals(name, written, StringComparison.OrdinalIgnoreCase));

            // A member that is there under its exact name too is the one that counts.
            if (name is null || name == written || json.ContainsKey(name))
            {
                continue;
            }

            var value = json[written];

            json.Remove(written);
            json[name] = value;
        }
    }

    private static JsonObject GetSettings<TMetadata>(JsonObject data)
        => (data[nameof(McpConnection.Properties)] as JsonObject)?[typeof(TMetadata).Name] as JsonObject;

    private static string[] GetNames<TMetadata>()
        => [.. typeof(TMetadata).GetProperties().Select(property => property.Name)];
}

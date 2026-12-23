using System.Text.Json;
using System.Text.Json.Nodes;
using CrestApps.Core;
using CrestApps.Core.AI.Mcp.Models;
using CrestApps.Core.Handlers;
using CrestApps.Core.Models;
using CrestApps.Core.Support;
using CrestApps.OrchardCore.AI.Core;
using CrestApps.OrchardCore.Core.Security;

namespace CrestApps.OrchardCore.AI.Mcp.Handlers;

/// <summary>
/// Prepares the data of a recipe for the settings handler of CrestApps.Core, which it runs before. That handler finds the
/// settings by their exact names, so names written in another case are corrected. It also keeps a stored credential the
/// data leaves out, so one that was entered for another server is removed first.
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
    /// Returns whether the data of an update has a setting of a remote connection. Data without any, such as a recipe that
    /// only sets the title, says nothing about the sign-in.
    /// </summary>
    /// <param name="data">The data of the update.</param>
    internal static bool HasSseSettings(JsonObject data)
    {
        var settings = GetSettings<SseMcpConnectionMetadata>(data);

        return _sseNames.Any(name => data.ContainsKey(name) || settings?.ContainsKey(name) == true);
    }

    private static void RemoveCredentialsOfAnotherServer(McpConnection connection, JsonObject data)
    {
        if (!HasSseSettings(data) || !connection.TryGet<SseMcpConnectionMetadata>(out var stored))
        {
            return;
        }

        var settings = GetSettings<SseMcpConnectionMetadata>(data);

        // Without an endpoint in the data the connection keeps its own, but it loses its token endpoint.
        var endpoint = data.TryGetUriValue(settings, nameof(SseMcpConnectionMetadata.Endpoint), out var newEndpoint) ? newEndpoint : stored.Endpoint;
        _ = data.TryGetTrimmedStringValue(settings, nameof(SseMcpConnectionMetadata.OAuth2TokenEndpoint), out var tokenEndpoint);

        string[] moved = !RemoteServerAddress.IsSameServer(stored.Endpoint?.ToString(), endpoint?.ToString())
            ? _credentials
            : !RemoteServerAddress.IsSameServer(stored.OAuth2TokenEndpoint, tokenEndpoint)
                ? _tokenEndpointCredentials
                : [];

        if (moved.Length == 0 || JsonSerializer.SerializeToNode(stored) is not JsonObject metadata)
        {
            return;
        }

        // A secret the data names itself is for the new server.
        var named = SecretReferencesExtensions.GetCredentialsInSecrets(data[nameof(McpConnection.Properties)] as JsonObject).ToHashSet(StringComparer.OrdinalIgnoreCase);

        foreach (var credential in moved)
        {
            metadata.Remove(credential);

            if (!named.Contains(credential))
            {
                connection.SetSecretName(credential, null);
            }
        }

        connection.Put(metadata.Deserialize<SseMcpConnectionMetadata>());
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

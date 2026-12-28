using System.Security.Cryptography;
using System.Text.Json;
using CrestApps.Core;

namespace CrestApps.OrchardCore.DataConnectors.Http;

/// <summary>
/// Sends the calls of other modules through the client the HTTP-based connectors use.
/// </summary>
internal sealed class DataConnectionHttpSender : IDataConnectionHttpSender
{
    private readonly DataConnectorHttpClient _client;

    public DataConnectionHttpSender(DataConnectorHttpClient client)
    {
        _client = client;
    }

    /// <inheritdoc/>
    public async Task<JsonDocument> SendForJsonAsync(DataConnectionHttpRequest request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        var connection = request.Connection.Connection;
        var settings = request.Settings ?? connection.GetOrCreate<HttpConnectionSettings>();
        var cacheKey = DataConnectorHttpClient.CacheKey(connection);

        if (request.Settings is not null)
        {
            // A token asked for with other settings, such as another scope, must not serve the connection's data sets.
            cacheKey += ":" + Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(settings.Authentication)));
        }

        using var response = await _client.SendAsync(
            settings,
            request.Connection.Secrets,
            cacheKey,
            request.Method,
            DataConnectorHttpClient.Resolve(settings, request.Path),
            request.CreateContent,
            cancellationToken);

        return await _client.ReadJsonAsync(response, cancellationToken);
    }
}

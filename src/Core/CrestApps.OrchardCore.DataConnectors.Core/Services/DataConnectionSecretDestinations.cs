using System.Text.Json;
using CrestApps.Core;
using CrestApps.OrchardCore.DataConnectors.Http;
using CrestApps.OrchardCore.DataConnectors.Models;

namespace CrestApps.OrchardCore.DataConnectors.Services;

/// <summary>
/// Keeps the stored secrets of a data connection with the places they were entered for. An editor never shows a stored
/// secret and a recipe never carries one, so whoever changes a connection's server may not know its secrets, and they must
/// not be sent to the new server.
/// </summary>
public static class DataConnectionSecretDestinations
{
    /// <summary>
    /// Gets the places a connection's secrets are sent to, as its connector names them.
    /// </summary>
    /// <param name="connectorManager">The registered connectors.</param>
    /// <param name="connection">The connection.</param>
    /// <returns>The places, as text that is only compared.</returns>
    public static IReadOnlyList<string> Get(IDataConnectorManager connectorManager, DataConnection connection)
    {
        ArgumentNullException.ThrowIfNull(connectorManager);
        ArgumentNullException.ThrowIfNull(connection);

        return connectorManager.GetConnector(connection.Connector)?.GetSecretDestinations(connection)
            // A connector that doesn't tell where its secrets go: any other setting may name the place.
            ?? [JsonSerializer.Serialize(connection.Properties ?? new Dictionary<string, object>())];
    }

    /// <summary>
    /// Removes the stored secrets of a connection that moved: one of the places they are sent to is new.
    /// </summary>
    /// <param name="secretManager">The manager of the connection's secrets.</param>
    /// <param name="connection">The changed connection.</param>
    /// <param name="before">The places before the change.</param>
    /// <param name="after">The places after the change.</param>
    /// <returns>The names of the removed secrets, empty when the connection stays where it was.</returns>
    public static IReadOnlyList<string> RemoveMoved(
        IDataConnectionSecretManager secretManager,
        DataConnection connection,
        IReadOnlyList<string> before,
        IReadOnlyList<string> after)
    {
        ArgumentNullException.ThrowIfNull(secretManager);
        ArgumentNullException.ThrowIfNull(connection);
        ArgumentNullException.ThrowIfNull(before);
        ArgumentNullException.ThrowIfNull(after);

        if (after.All(place => before.Contains(place, StringComparer.OrdinalIgnoreCase)))
        {
            return [];
        }

        var names = (connection.Secrets?.Keys ?? Enumerable.Empty<string>())
            .Where(name => secretManager.Has(connection, name))
            .ToArray();

        foreach (var name in names)
        {
            secretManager.Remove(connection, name);
        }

        return names;
    }

    /// <summary>
    /// Gets the places the secrets of an HTTP-based connection are sent to: its server, and the token endpoint or issuer it
    /// signs in at.
    /// </summary>
    /// <param name="connection">The connection.</param>
    /// <returns>The places.</returns>
    public static IReadOnlyList<string> GetHttp(DataConnection connection)
    {
        ArgumentNullException.ThrowIfNull(connection);

        var settings = connection.GetOrCreate<HttpConnectionSettings>();
        var places = new List<string> { $"api {GetServer(settings.BaseUrl)}" };

        // A place is named with what is sent there, so a password kept for the API isn't sent to a token endpoint.
        switch (settings.Authentication?.Type)
        {
            case HttpAuthenticationType.OAuth2:
                places.Add($"token {GetServer(settings.Authentication.TokenUrl)}");
                break;

            case HttpAuthenticationType.OpenIdConnect:
                places.Add($"issuer {GetServer(settings.Authentication.Authority)}");
                break;
        }

        return places;
    }

    private static string GetServer(string address)
        => Uri.TryCreate(address?.Trim(), UriKind.Absolute, out var uri) && !string.IsNullOrEmpty(uri.IdnHost)
            ? $"{uri.Scheme}://{uri.IdnHost}:{uri.Port}"
            : address?.Trim();
}
